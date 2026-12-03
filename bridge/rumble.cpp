// Controller rumble: the strength of the game's own rumble, engine and braking rumble the game
// does not have, and a log of both (GRID Autosport VR 0.2.16).
//
// The game's rumble. GRID Autosport drives an Xbox controller's two motors through XInputSetState
// (xinput1_3 ordinal 3, imported by both builds) about once per frame, from its force feedback
// system (forcefeedback/effectsetup.xml). That file scales most effects far down for a controller
// (surfaces 0.075-0.3, scrapes 0.07; crashes, small collisions and gear changes 0.65-1.0), so
// players feel little but hard hits (two players, 3 Dec 2026; xr-sim, Practice: kerbs ~8000-10000
// of 65535 on one motor, hard hits 65535 on both). -gasvrrumble=PERCENT (100-400, the launcher's
// Controls -> Driving -> Controller rumble) sets a strength g = PERCENT / 100: each motor's x (0-1)
// becomes 1 - (1 - x)^g, weak rumble about g times stronger, strong rumble easing towards full.
//
// Engine and braking. The game has no rumble for the engine while driving (only a rev effect
// standing still in neutral) or for braking (only front wheels locking, which ABS mostly
// prevents). -gasvrrumblefx=ENGINE,BRAKE,PORT,MODE (0-100 percent each, the launcher's Engine and
// Braking sliders) makes them from the game's own motion telemetry: the launcher's session copy of
// hardware_settings_config.xml has <motion ip="127.0.0.1" port=PORT extradata="3" delay="1"> (MODE
// session), or the player's own UDP telemetry already sends extradata 3 to PORT (MODE own). The game
// sends a 264-byte packet of 66 floats each frame through ws2_32 sendto (ordinal 20, both builds);
// the bridge reads the packets for PORT and, in session mode, keeps them on this PC (nothing is
// sent). Fields used (xr-sim, 3 Dec 2026, R8 LMS at Washington: idle 115.2, max 733, gears 6):
//   [0] game time (stops in the pause menu)  [7] speed m/s  [25-28] wheel speeds m/s
//   [29] throttle  [31] brake 0-1  [37] engine rate (rpm / 10)  [63] max  [64] idle
// Engine, on the light motor: ENGINE x (0.15 + 0.85 r^2), r the engine's place between idle and
// max, and at the limiter (r > 0.97 with the throttle down) an 8 Hz pulse on the heavy motor.
// Braking, on the heavy motor: BRAKE x 0.6 x brake x min(1, speed / 20 m/s); a wheel turning at
// under 60% of the car's speed while braking (a lock, or ABS working) adds a 12 Hz pulse on both.
// Each motor sends the strongest of the game's (with its strength) and these. They stop when no
// packet came for 0.2 s or the game time stood still for 0.25 s (menus, loading, pause). They go
// only to a controller in use: one the game's own rumble has reached this session, or whose
// buttons, triggers or sticks moved in the last 20 s. The game sends to controller 0 every frame
// even when the player drives with the keyboard, all zeros (a player, 4 Dec 2026: an idle
// controller hummed with the engine through a keyboard race).
//
// The log: the first send to each controller with its result (1167: no controller there), the first
// telemetry packet, then a line for each 10 s in which a controller vibrated or a send failed:
// sends, how many vibrated, each motor's peak and average while on as the game sent them (0-65535;
// left is the heavy motor), the engine and braking peaks, failures, and the flat screen.
#include <winsock2.h>
#include <windows.h>
#include <xinput.h>
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdlib>
#include <cstring>
#include <cwchar>
#include "bridge_api.h"

namespace {
using XInputSetStateFn = DWORD (WINAPI*)(DWORD, XINPUT_VIBRATION*);
using SendToFn = int (WINAPI*)(SOCKET, const char*, int, int, const sockaddr*, int);
XInputSetStateFn stockSetState;
using XInputGetStateFn = DWORD (WINAPI*)(DWORD, XINPUT_STATE*);
XInputGetStateFn stockGetState;

// Controllers in use: the game's own rumble reached it, or its input moved lately.
constexpr ULONGLONG InputHold = 20000;
std::atomic<bool> gameRumbled[XUSER_MAX_COUNT];
std::atomic<ULONGLONG> lastInput[XUSER_MAX_COUNT];
bool moved(const XINPUT_GAMEPAD& pad) {
    return pad.wButtons || pad.bLeftTrigger > XINPUT_GAMEPAD_TRIGGER_THRESHOLD || pad.bRightTrigger > XINPUT_GAMEPAD_TRIGGER_THRESHOLD ||
           std::abs(pad.sThumbLX) > XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE || std::abs(pad.sThumbLY) > XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE ||
           std::abs(pad.sThumbRX) > XINPUT_GAMEPAD_RIGHT_THUMB_DEADZONE || std::abs(pad.sThumbRY) > XINPUT_GAMEPAD_RIGHT_THUMB_DEADZONE;
}
DWORD WINAPI observedGetState(DWORD user, XINPUT_STATE* state) {
    const DWORD result = stockGetState(user, state);
    if (result == ERROR_SUCCESS && state && user < XUSER_MAX_COUNT && moved(state->Gamepad)) lastInput[user] = GetTickCount64();
    return result;
}
bool inUse(DWORD user, ULONGLONG now) {
    if (user >= XUSER_MAX_COUNT) return false;
    const ULONGLONG input = lastInput[user].load();
    return gameRumbled[user].load() || (input && now - input < InputHold);
}
SendToFn stockSendTo;

double strength = 1.0;                // the game's rumble, g
double engineShare, brakeShare;       // 0-1
unsigned short telemetryPort;
bool sessionTelemetry;                // the launcher's: keep the packets on this PC

constexpr int PacketFloats = 66, PacketBytes = PacketFloats * 4;
SRWLOCK telemetryLock = SRWLOCK_INIT;
float packet[PacketFloats];
ULONGLONG received, timeMoved;
std::atomic<unsigned> packets;

int WINAPI observedSendTo(SOCKET socket, const char* buffer, int length, int flags, const sockaddr* to, int toLength) {
    if (to && toLength >= int(sizeof(sockaddr_in)) && to->sa_family == AF_INET) {
        const auto* address = reinterpret_cast<const sockaddr_in*>(to);
        const auto port = static_cast<unsigned short>((address->sin_port >> 8) | (address->sin_port << 8));
        if (port == telemetryPort && buffer) {
            if (length == PacketBytes) {
                const ULONGLONG now = GetTickCount64();
                float next[PacketFloats];
                std::memcpy(next, buffer, sizeof(next));
                AcquireSRWLockExclusive(&telemetryLock);
                if (next[0] != packet[0]) timeMoved = now;
                std::memcpy(packet, next, sizeof(packet));
                received = now;
                ReleaseSRWLockExclusive(&telemetryLock);
                if (++packets == 1)
                    AutosportLog("Rumble telemetry: first packet on port %u (%s), engine max=%.0f idle=%.0f rpm, gears=%.0f",
                                 port, sessionTelemetry ? "kept on this PC" : "the player's own, passed on", next[63] * 10.0, next[64] * 10.0, next[65]);
            } else {
                static std::atomic<bool> told;
                if (!told.exchange(true))
                    AutosportLog("Rumble telemetry: %d-byte packets on port %u; engine and braking rumble need extradata=3 (264 bytes)", length, port);
            }
            if (sessionTelemetry) return length;
        }
    }
    return stockSendTo(socket, buffer, length, flags, to, toLength);
}

// Engine and braking rumble now: heavy (left) and light (right) motor, 0-1.
struct Extra { double heavy, light, engine, brake; bool locked; };
Extra extraRumble(ULONGLONG now) {
    Extra extra{};
    if (!telemetryPort || (engineShare <= 0.0 && brakeShare <= 0.0)) return extra;
    float f[PacketFloats];
    ULONGLONG at, moved;
    AcquireSRWLockShared(&telemetryLock);
    std::memcpy(f, packet, sizeof(f));
    at = received; moved = timeMoved;
    ReleaseSRWLockShared(&telemetryLock);
    if (!at || now - at > 200 || now - moved > 250) return extra;
    const double speed = std::fabs(f[7]), throttle = std::clamp(double(f[29]), 0.0, 1.0), brake = std::clamp(double(f[31]), 0.0, 1.0);
    const double idle = f[64], max = f[63], rpm = f[37];
    if (engineShare > 0.0 && max > idle + 1.0 && rpm > 0.0) {
        const double r = std::clamp((rpm - idle) / (max - idle), 0.0, 1.0);
        extra.engine = engineShare * (0.15 + 0.85 * r * r);
        extra.light = extra.engine;
        if (r > 0.97 && throttle > 0.8 && (now / 62) % 2) extra.heavy = engineShare * 0.35;
    }
    if (brakeShare > 0.0 && brake > 0.05 && speed > 1.0) {
        extra.brake = brakeShare * 0.6 * brake * std::min(1.0, speed / 20.0);
        double slowest = 1e9;
        for (int i = 25; i <= 28; ++i) slowest = std::min(slowest, std::fabs(double(f[i])));
        if (brake > 0.2 && speed > 3.0 && slowest < 0.6 * speed) {
            extra.locked = true;
            const double pulse = brakeShare * ((now / 40) % 2 ? 1.0 : 0.35);
            extra.brake = std::max(extra.brake, pulse);
            extra.light = std::max(extra.light, pulse * 0.8);
        }
        extra.heavy = std::max(extra.heavy, extra.brake);
    }
    return extra;
}

WORD boosted(WORD speed) {
    if (!speed || strength == 1.0) return speed;
    const double x = speed / 65535.0;
    return WORD(std::clamp(std::lround((1.0 - std::pow(1.0 - x, strength)) * 65535.0), 1L, 65535L));
}
WORD mixed(WORD game, double extra) {
    return std::max(game, WORD(std::clamp(std::lround(extra * 65535.0), 0L, 65535L)));
}

struct Window { unsigned sends, on, failed, locks; DWORD lastError; WORD peakLeft, peakRight; unsigned long long sumLeft, sumRight; double engine, brake; bool flat; };
Window windows[XUSER_MAX_COUNT];
bool seen[XUSER_MAX_COUNT];
ULONGLONG windowStart;
SRWLOCK logLock = SRWLOCK_INIT;

DWORD WINAPI rumbleSetState(DWORD user, XINPUT_VIBRATION* vibration) {
    if (!vibration) return stockSetState(user, vibration);
    const ULONGLONG now = GetTickCount64();
    if (user < XUSER_MAX_COUNT && (vibration->wLeftMotorSpeed || vibration->wRightMotorSpeed)) gameRumbled[user] = true;
    const Extra extra = inUse(user, now) ? extraRumble(now) : Extra{};
    XINPUT_VIBRATION sent{mixed(boosted(vibration->wLeftMotorSpeed), extra.heavy), mixed(boosted(vibration->wRightMotorSpeed), extra.light)};
    const DWORD result = stockSetState(user, &sent);
    if (user >= XUSER_MAX_COUNT) return result;
    AcquireSRWLockExclusive(&logLock);
    if (!seen[user]) {
        seen[user] = true;
        AutosportLog("Rumble: the game sends vibration to controller %lu, result=%lu%s", user, result,
                     result == ERROR_SUCCESS ? "" : result == ERROR_DEVICE_NOT_CONNECTED ? " (no controller connected there)" : "");
    }
    Window& window = windows[user];
    ++window.sends;
    if (result != ERROR_SUCCESS) { ++window.failed; window.lastError = result; }
    if (vibration->wLeftMotorSpeed || vibration->wRightMotorSpeed) {
        ++window.on;
        window.peakLeft = std::max(window.peakLeft, vibration->wLeftMotorSpeed);
        window.peakRight = std::max(window.peakRight, vibration->wRightMotorSpeed);
        window.sumLeft += vibration->wLeftMotorSpeed;
        window.sumRight += vibration->wRightMotorSpeed;
    }
    window.engine = std::max(window.engine, extra.engine);
    window.brake = std::max(window.brake, extra.brake);
    if (extra.locked) ++window.locks;
    if (AutosportFlatScreenToggled()) window.flat = true;
    if (!windowStart) windowStart = now;
    if (now - windowStart >= 10000) {
        for (DWORD i = 0; i < XUSER_MAX_COUNT; ++i) {
            const Window& w = windows[i];
            if (w.on || w.engine > 0.0 || w.brake > 0.0 || (w.failed && w.lastError != ERROR_DEVICE_NOT_CONNECTED))
                AutosportLog("Rumble controller %lu, last %.0f s: %u sends, %u vibrating, peak left=%u right=%u, average while on left=%llu right=%llu, "
                             "engine peak=%.0f%% braking peak=%.0f%% (%u locked), telemetry packets=%u, failed=%u (last %lu), strength=%.0f%%, %s%s",
                             i, (now - windowStart) / 1000.0, w.sends, w.on, w.peakLeft, w.peakRight,
                             w.on ? w.sumLeft / w.on : 0, w.on ? w.sumRight / w.on : 0, w.engine * 100.0, w.brake * 100.0, w.locks,
                             packets.load(), w.failed, w.lastError, strength * 100.0,
                             gameRumbled[i] ? "in use (the game rumbles it)" : inUse(i, now) ? "in use (input)" : "not in use",
                             w.flat ? ", flat screen" : "");
            windows[i] = {};
        }
        windowStart = now;
    }
    ReleaseSRWLockExclusive(&logLock);
    return result;
}

const wchar_t* argument(const wchar_t* commandLine, const wchar_t* name) {
    const wchar_t* at = wcsstr(commandLine, name);
    return at ? at + wcslen(name) : nullptr;
}
bool number(const wchar_t*& at, long minimum, long maximum, long& value) {
    wchar_t* end = nullptr;
    value = wcstol(at, &end, 10);
    if (end == at || value < minimum || value > maximum) return false;
    at = end;
    return true;
}
}

void AutosportConfigureRumble(const wchar_t* commandLine) {
    static bool attempted;
    if (attempted || !commandLine) return;
    attempted = true;
    // " -gasvrrumble=PERCENT", 100-400; anything else keeps the game's own rumble.
    if (const wchar_t* at = argument(commandLine, L" -gasvrrumble=")) {
        long percent{};
        if (number(at, 100, 400, percent) && (!*at || *at == L' ')) strength = percent / 100.0;
        else AutosportLog("Rumble: -gasvrrumble is not 100-400; the game's own rumble is kept");
    }
    // " -gasvrrumblefx=ENGINE,BRAKE,PORT,session|own".
    if (const wchar_t* at = argument(commandLine, L" -gasvrrumblefx=")) {
        long engine{}, brake{}, port{};
        const bool parsed = number(at, 0, 100, engine) && *at++ == L',' && number(at, 0, 100, brake) && *at++ == L',' &&
                            number(at, 1, 65535, port) && *at++ == L',' &&
                            (!wcsncmp(at, L"session", 7) || !wcsncmp(at, L"own", 3));
        if (parsed && (engine || brake)) {
            sessionTelemetry = !wcsncmp(at, L"session", 7);
            const bool hooked = AutosportHookGameImportOrdinal("ws2_32.dll", 20, reinterpret_cast<void*>(&observedSendTo),
                                                               reinterpret_cast<void**>(&stockSendTo));
            if (hooked) { engineShare = engine / 100.0; brakeShare = brake / 100.0; telemetryPort = static_cast<unsigned short>(port); }
            AutosportLog("Rumble: engine=%ld%% braking=%ld%% from the game's motion telemetry on port %ld (%s), sendto watched=%d",
                         engine, brake, port, sessionTelemetry ? "the session's, kept on this PC" : "the player's own", hooked);
        } else if (!parsed) AutosportLog("Rumble: -gasvrrumblefx is not ENGINE,BRAKE,PORT,session|own; no engine or braking rumble");
    }
    if (engineShare > 0.0 || brakeShare > 0.0)
        AutosportLog("Rumble: controller input watched=%d (engine and braking rumble only for a controller in use)",
                     AutosportHookGameImportOrdinal("xinput1_3.dll", 2, reinterpret_cast<void*>(&observedGetState), reinterpret_cast<void**>(&stockGetState)));
    AutosportLog("Rumble: XInputSetState watched=%d strength=%.0f%%",
                 AutosportHookGameImportOrdinal("xinput1_3.dll", 3, reinterpret_cast<void*>(&rumbleSetState), reinterpret_cast<void**>(&stockSetState)),
                 strength * 100.0);
}
