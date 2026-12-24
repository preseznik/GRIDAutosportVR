#include "game_build.h"
#include "bridge_api.h"
#include "native_ovr.h"
#include "play_session.h"
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdarg>
#include <cstdio>
#include <cstring>
#include <cwchar>
#include <cstdlib>
#include <xinput.h>

namespace {
const BYTE* image;
HMODULE bridgeModule;
wchar_t directory[MAX_PATH]{};
bool headset;
bool regularPlay;
// -gasvrmode=desktop (launcher Launch with Practice / Race): the session file and the controller
// claim on the desktop. The game renders as it always does; nothing of the headset path runs.
bool desktopPlay;
bool practiceSession; // A play session started with its own -benchmarkAttract file (launcher Practice / Race).
bool hudFollowsView;
// -gasvrhudparts=MASK (launcher VR HUD): 1 entire HUD, 2 dial, 4 minimap, 8 counters, 16 position
// info, forced over the profile's own HUD options for this session. Without it the game decides.
bool hudPartsForced;
unsigned hudParts;
// The seated HUD's placement (HudPlacement): -gasvrhuddistance=CM (40-2000), -gasvrhudsize=PERCENT
// (25-150) and -gasvrhudoffset=RIGHT,UP (cm). seat.cpp replaces it from <data>\hud-placement.txt when
// that file is present, and its panel's HUD page changes it live.
std::atomic<int> hudDistanceCm{100}, hudSizePercent{100}, hudRightCm{0}, hudUpCm{0};
float screenDistance = 2.f; // -gasvrscreendistance=CM, 150-600: the seated screen's distance in metres.
unsigned eyeWidth, eyeHeight;
bool keepActive = true;
bool testPad; // -gasvrtestpad=1: harness-driven virtual gamepad (hookTestPad).
// The vehicle view manager the race-start view request used (forgotten on every loading state),
// and whether this native frame is an intro shot: its byte +0x834 is clear while the game shows
// a pre-race (or finish) camera shot instead of the player's car camera.
const BYTE* vehicleViews;
bool introShot;
// -gasvrintro3d=1 (launcher Graphics → Flat screen in VR, unticked): the pre-race intro shots,
// until the player's car camera is first live in a race scene, stay in stereo without the game's
// 2D broadcast layer. Later shots (finish cameras, results) still use the seated screen.
bool intro3d;
bool skipIntro; // -gasvrskipintro=1: the startup movies end at once (skippingBinkWait).
// Launcher Settings → Diagnostics: -gasvrdiagnostics=1 adds detail to bridge.log (a frame-rate and GPU
// line each second in VR, sampled native frames); -gasvrperformance=1 shows the in-VR FPS / GPU panel.
bool diagnosticLogging;
bool performanceDisplay;
// -gasvrclassiccolor=1 (launcher Graphics -> VR rendering -> Classic colors): the eye images keep the
// pre-0.2.1 look, the game's display-encoded colours sent as linear (lighter, lower contrast).
bool classicColor;
bool carCameraSeen;
// The game object whose byte +0x1301 is set while the in-race pause menu is open (recorded at
// pause entry, forgotten on every loading state), and whether this native frame shows it.
const BYTE* pauseState;
bool pauseMenu;
bool startInCockpit; // -gasvrcockpit=1: headset races start in the driver cockpit view (native_ovr raceStartView).
bool uiComparison;
bool compareSlate;
unsigned captures;
unsigned lastCapturedRaceFrame;
bool adapterReady;
bool captured;
unsigned captureTime = 90;
unsigned captureFrame;
float captureSeconds;
SRWLOCK logLock = SRWLOCK_INIT;
enum class Phase { Startup, Loading, Scene };
std::atomic<Phase> phase{Phase::Startup};

// A supported game build (game_build.h) running under its own file name, with the VR import:
// gasxr.dll, or for the d3d11.dll build (GASVR_PROXY) the stock d3d11.dll import and this module
// as the game folder's d3d11.dll.
bool supportedHost() {
    const GameBuild* build = AutosportGameBuild();
    if (!build) return false;
    wchar_t filename[MAX_PATH]{};
    const DWORD count = GetModuleFileNameW(nullptr, filename, MAX_PATH);
    if (!count || count >= MAX_PATH) return false;
    wchar_t* name = wcsrchr(filename, L'\\');
    if (!name || _wcsicmp(name + 1, build->executable)) return false;
#ifdef GASVR_PROXY
    wchar_t own[MAX_PATH]{};
    const DWORD ownCount = GetModuleFileNameW(bridgeModule, own, MAX_PATH);
    if (!ownCount || ownCount >= MAX_PATH) return false;
    wcscpy_s(name + 1, MAX_PATH - (name + 1 - filename), L"d3d11.dll");
    return !_wcsicmp(own, filename) && !memcmp(image + build->importName, "d3d11.dll", 10);
#else
    return !memcmp(image + build->importName, "gasxr.dll", 10);
#endif
}

// The decimal value of " -NAME=DIGITS" ending at a space, tab or the end; false if absent or malformed.
bool numberArg(const wchar_t* cmd, const wchar_t* flag, unsigned& value) {
    const wchar_t* at = wcsstr(cmd, flag);
    if (!at) return false;
    at += wcslen(flag);
    const size_t digits = wcsspn(at, L"0123456789");
    if (!digits || digits > 4 || (at[digits] && at[digits] != L' ' && at[digits] != L'\t')) return false;
    value = wcstoul(at, nullptr, 10);
    return true;
}

bool commandSession(wchar_t (&mode)[16], wchar_t (&seconds)[8]) {
    // Steam starts the renderer itself and does not inherit the test runner's environment.
    const wchar_t* cmd = GetCommandLineW();
    unsigned number;
    if (numberArg(cmd, L" -gasvrhudparts=", number) && number < 32) { hudPartsForced = true; hudParts = number; }
    {
        HudPlacement hud = AutosportHudPlacement();
        if (numberArg(cmd, L" -gasvrhuddistance=", number) && number <= 100000) hud.distance = int(number);
        if (numberArg(cmd, L" -gasvrhudsize=", number) && number <= 1000) hud.size = int(number);
        if (const wchar_t* offset = wcsstr(cmd, L" -gasvrhudoffset=")) {
            int right = 0, up = 0;
            if (swscanf_s(offset, L" -gasvrhudoffset=%d,%d", &right, &up) == 2) { hud.right = right; hud.up = up; }
        }
        AutosportSetHudPlacement(hud);
    }
    if (numberArg(cmd, L" -gasvrscreendistance=", number) && number >= 150 && number <= 600) screenDistance = number / 100.f;
    keepActive = !wcsstr(cmd, L" -gasvrkeepactive=0");
    testPad = wcsstr(cmd, L" -gasvrtestpad=1") != nullptr;
    startInCockpit = wcsstr(cmd, L" -gasvrcockpit=1") != nullptr;
    intro3d = wcsstr(cmd, L" -gasvrintro3d=1") != nullptr;
    skipIntro = wcsstr(cmd, L" -gasvrskipintro=1") != nullptr;
    diagnosticLogging = wcsstr(cmd, L" -gasvrdiagnostics=1") != nullptr;
    performanceDisplay = wcsstr(cmd, L" -gasvrperformance=1") != nullptr;
    classicColor = wcsstr(cmd, L" -gasvrclassiccolor=1") != nullptr;
    constexpr wchar_t playArg[] = L" -gasvrplay=";
    if (const wchar_t* flag = wcsstr(cmd, playArg)) {
        const wchar_t* value = flag + ARRAYSIZE(playArg) - 1;
        const size_t length = wcscspn(value, L" \t");
        const wchar_t* xr = wcsstr(cmd, L" -gasvrmode=openxr");
        const wchar_t* flat = wcsstr(cmd, L" -gasvrmode=desktop");
        const bool xrMode = xr && wcscspn(xr + 1, L" \t") == wcslen(L"-gasvrmode=openxr");
        const bool flatMode = flat && wcscspn(flat + 1, L" \t") == wcslen(L"-gasvrmode=desktop");
        if (length != 32 || xrMode == flatMode || (xr && !xrMode) || (flat && !flatMode) ||
            wcsstr(value, playArg) || wcsstr(cmd, L" -gasvrdir=")) return false;
        wchar_t token[33]{}, localData[MAX_PATH]{};
        wmemcpy(token, value, length);
        // Launcher Practice / Race: only this session's own file through the attract flow.
        if (const wchar_t* bench = wcsstr(cmd, L" -benchmark")) {
            wchar_t expected[80]{};
            swprintf_s(expected, L" -benchmarkAttract GASVR_%s.xml", token);
            const size_t size = wcslen(expected);
            if (wcsncmp(bench, expected, size) || (bench[size] && bench[size] != L' ' && bench[size] != L'\t') ||
                wcsstr(bench + size, L" -benchmark")) return false;
            practiceSession = true;
        }
        // A desktop session is Practice / Race, or Normal play with a career profile (profile_storage.cpp),
        // which the launcher starts through Steam with its session folder.
        DWORD count = GetEnvironmentVariableW(L"LOCALAPPDATA", localData, ARRAYSIZE(localData));
        if (!count || count >= ARRAYSIZE(localData) || !AutosportPlayDirectory(token, localData, directory)) return false;
        const wchar_t* follow = wcsstr(cmd, L" -gasvrhudfollow=1");
        hudFollowsView = follow && wcscspn(follow + 1, L" \t") == wcslen(L"-gasvrhudfollow=1");
        wcscpy_s(mode, flatMode ? L"desktop" : L"openxr");
        regularPlay = true;
        desktopPlay = flatMode;
        AutosportConfigureDeviceClaim(image, cmd, practiceSession);
        return true;
    }
    // -benchmarkAttract runs the same session file through the game's attract flow (Practice/Race research).
    if (!wcsstr(cmd, L"-benchmark GASVR_") && !wcsstr(cmd, L"-benchmarkAttract GASVR_")) return false;
    hudFollowsView = wcsstr(cmd, L" -gasvrhudfollow=1") != nullptr;
    uiComparison = wcsstr(cmd, L" -gasvruicheck=1") && !wcsstr(cmd, L"-gasvrmode=openxr");
    compareSlate = uiComparison && wcsstr(cmd, L" -gasvrcompareslate=1");
    const wchar_t* arg = wcsstr(cmd, L"-gasvrdir=");
    if (!arg) return false;
    arg += wcslen(L"-gasvrdir=");
    const bool quoted = *arg == L'"';
    if (quoted) ++arg;
    const size_t len = wcscspn(arg, quoted ? L"\"" : L" \t\"");
    if (len < 3 || len >= MAX_PATH - 16 || arg[1] != L':' || arg[2] != L'\\') return false;
    wmemcpy(directory, arg, len);
    directory[len] = 0;
    wcscpy_s(mode, wcsstr(cmd, L" -gasvrmode=openxr") ? L"openxr" : L"capture");
    if (const wchar_t* time = wcsstr(cmd, L" -gasvrseconds=")) {
        time += wcslen(L" -gasvrseconds=");
        const size_t digits = wcsspn(time, L"0123456789");
        if (digits > 0 && digits <= 3) wcsncpy_s(seconds, time, digits);
    }
    return true;
}
}

BOOL WINAPI DllMain(HINSTANCE self, DWORD reason, LPVOID) {
    if (reason == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(self);
        bridgeModule = self;
        image = reinterpret_cast<const BYTE*>(GetModuleHandleW(nullptr));
        wchar_t mode[16]{}, seconds[8]{};
        if (!supportedHost() || !commandSession(mode, seconds)) return TRUE;
        // Before the game's entry point: its Steam Cloud saves in a career profile's folder, if asked.
        if (regularPlay && !AutosportAttachProfileStorage(image, directory)) {
            AutosportLog("Career profile could not be set up; GRID Autosport is closed before it reads any save");
            TerminateProcess(GetCurrentProcess(), 0x47415350);
        }
        headset = !wcscmp(mode, L"openxr");
        if (!headset && !desktopPlay && wcscmp(mode, L"capture")) return TRUE;
        if (*seconds) {
            wchar_t* end;
            const unsigned long n = wcstoul(seconds, &end, 10);
            if (*seconds && !*end && n <= 240) captureTime = n;
        }
        adapterReady = AutosportInstallNativeOvr(desktopPlay);
        AutosportLog("Native install %s", adapterReady ? "complete" : "refused: this executable does not match its build");
        if (!adapterReady) return FALSE;
        AutosportConfigureForceFeedback(image, GetCommandLineW());
        AutosportConfigureDifficulty(image, GetCommandLineW());
        AutosportConfigureWheelRotation(image, GetCommandLineW());
    }
    return TRUE;
}

void AutosportLog(const char* format, ...) {
    if (!directory[0]) return;
    wchar_t path[MAX_PATH]{};
    if (swprintf_s(path, L"%s\\bridge.log", directory) < 0) return;
    char text[1200]{};
    va_list args;
    va_start(args, format);
    vsnprintf_s(text, sizeof(text), _TRUNCATE, format, args);
    va_end(args);
    char line[1320]{};
    const int size = snprintf(line, sizeof(line), "[%llu] %s\r\n", GetTickCount64(), text);
    AcquireSRWLockExclusive(&logLock);
    HANDLE file = CreateFileW(path, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file != INVALID_HANDLE_VALUE) {
        DWORD written;
        if (size > 0 && size < sizeof(line)) WriteFile(file, line, size, &written, nullptr);
        CloseHandle(file);
    }
    ReleaseSRWLockExclusive(&logLock);
}

namespace {
// Startup and attract videos play through bink2w32.dll. Log each open and close so a
// session log shows which native frames carried a video. Behaviour is unchanged.
using BinkOpenFn = void* (__stdcall*)(const char*, unsigned);
using BinkCloseFn = void (__stdcall*)(void*);
BinkOpenFn stockBinkOpen;
BinkCloseFn stockBinkClose;
constexpr unsigned binkFileHandle = 0x00800000; // BINKFILEHANDLE: the name is a HANDLE.
// A video opened over a loaded race scene: starting a career plays rush01.bk2 through the
// frontend's video composite once the first race has loaded (the attract demo race does the
// same). The video reaches only the back buffer (the desktop window shows it; the eye texture
// keeps the race's first frame), so until it closes the seated screen shows the back buffer, as
// for the startup videos. -gasvrscenevideosource=eye keeps the eye texture (comparisons).
std::atomic<void*> sceneVideo{nullptr};

void copyVideoName(const char* name, unsigned flags, char (&out)[160]) {
    strcpy_s(out, "(handle)");
    if (!name || (flags & binkFileHandle)) return;
    __try { strncpy_s(out, name, _TRUNCATE); }
    __except (EXCEPTION_EXECUTE_HANDLER) { strcpy_s(out, "(unreadable)"); }
}
void trackStartupVideo(const char* name, unsigned flags, void* video);
void* __stdcall loggedBinkOpen(const char* name, unsigned flags) {
    char label[160];
    copyVideoName(name, flags, label);
    void* video = stockBinkOpen(name, flags);
    AutosportLog("Native video open name=%s flags=%08x handle=%p", label, flags, video);
    trackStartupVideo(name, flags, video);
    if (video && regularPlay && headset && phase.load() == Phase::Scene) {
        sceneVideo.store(video);
        AutosportLog("Video over the race scene: seated screen until it closes");
    }
    return video;
}
// Skip intro videos (-gasvrskipintro=1, the launcher's Settings option, GRID2VR's skip): the two
// startup movies a Normal launch plays, video\intel_sting.bk2 and video\sting.bk2 in the game
// folder, are moved to their last frame at their first BinkWait, so each ends at once and the
// game goes on as after a played movie. Same bink2w32.dll as GRID 2 (SHA-256 03f9c695...): pending
// async decodes are completed first (BinkGoto refuses them; their slots are +0x110 / +0x114).
using BinkWaitFn = int (__stdcall*)(void*);
using BinkGotoFn = void (__stdcall*)(void*, unsigned, int);
using BinkAsyncWaitFn = int (__stdcall*)(void*, int);
BinkWaitFn stockBinkWait;
BinkGotoFn binkGoto;
BinkAsyncWaitFn binkAsyncWait;
std::atomic<void*> startupVideos[2]{};
bool startupVideoName(const char* name) {
    char folder[MAX_PATH]{}, expected[MAX_PATH + 32]{};
    const DWORD length = GetModuleFileNameA(nullptr, folder, MAX_PATH);
    char* slash = length && length < MAX_PATH ? strrchr(folder, '\\') : nullptr;
    if (!slash) return false;
    *slash = 0;
    static const char* const files[] = {"intel_sting.bk2", "sting.bk2"};
    for (const char* file : files) {
        sprintf_s(expected, "%s\\video\\%s", folder, file);
        if (!_stricmp(name, expected)) return true;
    }
    return false;
}
bool seekToLastFrame(void* video) {
    struct Header { unsigned width, height, frames, frame; } header{};
    __try {
        header = *static_cast<const Header*>(video);
        if (!header.width || !header.height || header.width > 8192 || header.height > 8192 ||
            !header.frames || header.frames > 108000 || !header.frame || header.frame > header.frames) return false;
        binkAsyncWait(video, -1);
        const unsigned* jobs = reinterpret_cast<const unsigned*>(static_cast<const BYTE*>(video) + 0x110);
        if (jobs[0] || jobs[1]) return false;
        binkGoto(video, header.frames, 0);
        const Header after = *static_cast<const Header*>(video);
        return after.frames == header.frames && after.frame == header.frames;
    }
    __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}
int __stdcall skippingBinkWait(void* video) {
    for (auto& slot : startupVideos) {
        void* expected = video;
        if (video && slot.compare_exchange_strong(expected, nullptr)) {
            const bool skipped = seekToLastFrame(video);
            AutosportLog("Skip intro videos: handle=%p moved to its last frame=%d", video, skipped);
        }
    }
    return stockBinkWait(video);
}
void trackStartupVideo(const char* name, unsigned flags, void* video) {
    if (!skipIntro || !video || !stockBinkWait || !name || (flags & binkFileHandle)) return;
    bool startup = false;
    __try { startup = startupVideoName(name); }
    __except (EXCEPTION_EXECUTE_HANDLER) { startup = false; }
    if (!startup) return;
    for (auto& slot : startupVideos) {
        void* empty = nullptr;
        if (slot.compare_exchange_strong(empty, video)) return;
    }
}

void __stdcall loggedBinkClose(void* video) {
    AutosportLog("Native video close handle=%p", video);
    for (auto& slot : startupVideos) { void* expected = video; slot.compare_exchange_strong(expected, nullptr); }
    void* expected = video;
    if (video && sceneVideo.compare_exchange_strong(expected, nullptr)) AutosportLog("Video over the race scene closed");
    stockBinkClose(video);
}

// Replace one import of the game image, by name (or by ordinal when function is null). The
// original stays callable through *original.
bool hookImport(const char* dll, const char* function, void* replacement, void** original, WORD ordinal = 0) {
    const auto* dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(image);
    const auto* pe = reinterpret_cast<const IMAGE_NT_HEADERS32*>(image + dos->e_lfanew);
    const auto& imports = pe->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
    if (!imports.VirtualAddress) return false;
    for (auto* desc = reinterpret_cast<const IMAGE_IMPORT_DESCRIPTOR*>(image + imports.VirtualAddress);
         desc->Name; ++desc) {
        if (_stricmp(reinterpret_cast<const char*>(image + desc->Name), dll) || !desc->OriginalFirstThunk) continue;
        const auto* names = reinterpret_cast<const IMAGE_THUNK_DATA32*>(image + desc->OriginalFirstThunk);
        auto* slots = reinterpret_cast<IMAGE_THUNK_DATA32*>(const_cast<BYTE*>(image) + desc->FirstThunk);
        for (; names->u1.AddressOfData; ++names, ++slots) {
            if (IMAGE_SNAP_BY_ORDINAL32(names->u1.Ordinal)) {
                if (function || IMAGE_ORDINAL32(names->u1.Ordinal) != ordinal) continue;
            } else {
                const auto* byName = reinterpret_cast<const IMAGE_IMPORT_BY_NAME*>(image + names->u1.AddressOfData);
                if (!function || strcmp(reinterpret_cast<const char*>(byName->Name), function)) continue;
            }
            DWORD protection{};
            if (!VirtualProtect(&slots->u1.Function, sizeof(DWORD), PAGE_READWRITE, &protection)) return false;
            *original = reinterpret_cast<void*>(slots->u1.Function);
            slots->u1.Function = reinterpret_cast<DWORD>(replacement);
            DWORD previous{};
            VirtualProtect(&slots->u1.Function, sizeof(DWORD), protection, &previous);
            return *original != nullptr;
        }
    }
    return false;
}
void hookVideoLogging() {
    static bool attempted;
    if (attempted || !adapterReady || !directory[0]) return;
    attempted = true; // The renderer's D3D11 device exists, so the game's imports are bound.
    const bool open = hookImport("bink2w32.dll", "_BinkOpen@8", reinterpret_cast<void*>(&loggedBinkOpen),
                                 reinterpret_cast<void**>(&stockBinkOpen));
    const bool close = hookImport("bink2w32.dll", "_BinkClose@4", reinterpret_cast<void*>(&loggedBinkClose),
                                  reinterpret_cast<void**>(&stockBinkClose));
    AutosportLog("Native video logging open=%d close=%d", open, close);
    if (skipIntro) {
        if (HMODULE bink = GetModuleHandleW(L"bink2w32.dll")) {
            binkGoto = reinterpret_cast<BinkGotoFn>(GetProcAddress(bink, "_BinkGoto@12"));
            binkAsyncWait = reinterpret_cast<BinkAsyncWaitFn>(GetProcAddress(bink, "_BinkDoFrameAsyncWait@8"));
        }
        const bool wait = binkGoto && binkAsyncWait &&
            hookImport("bink2w32.dll", "_BinkWait@4", reinterpret_cast<void*>(&skippingBinkWait), reinterpret_cast<void**>(&stockBinkWait));
        AutosportLog("Skip intro videos armed=%d", wait);
    }
}

// The career's discipline intro video (StateDisciplineIntroVideo, after a career or a new
// discipline starts) and the DLC championship intro (StateDLCChampIntroVideo) play once the race
// scene has loaded; the headset otherwise kept showing the race's stale first frame. While either
// state is active the seated screen shows the game's own back buffer, as for the startup videos.
// Their vtables (RVA CFD178 and CFD1C0): slot 3 enters (__thiscall, one argument, ret 4), slot 12
// leaves (StateVideoBase's, no argument).
std::atomic<int> introVideo{0};
using StateEnterFn = void (__thiscall*)(void*, unsigned);
using StateLeaveFn = void (__thiscall*)(void*);
StateEnterFn stockDisciplineEnter, stockChampEnter;
StateLeaveFn stockVideoLeave;
void enteredIntroVideo(const char* name) {
    introVideo.store(1);
    AutosportLog("%s entered: seated screen from the back buffer", name);
}
void __fastcall disciplineEnter(void* state, void*, unsigned argument) {
    enteredIntroVideo("StateDisciplineIntroVideo");
    stockDisciplineEnter(state, argument);
}
void __fastcall champEnter(void* state, void*, unsigned argument) {
    enteredIntroVideo("StateDLCChampIntroVideo");
    stockChampEnter(state, argument);
}
void __fastcall introVideoLeave(void* state, void*) {
    stockVideoLeave(state);
    if (introVideo.exchange(0)) AutosportLog("Intro video state left");
}
bool patchSlot(DWORD vtableRva, unsigned slot, DWORD expectedRva, void* replacement, void** stock) {
    void** entry = reinterpret_cast<void**>(const_cast<BYTE*>(image) + vtableRva) + slot;
    if (*entry != image + expectedRva && *entry != replacement) return false;
    if (*entry == replacement) return true;
    DWORD old{};
    if (!VirtualProtect(entry, sizeof(void*), PAGE_READWRITE, &old)) return false;
    *stock = *entry;
    *entry = replacement;
    VirtualProtect(entry, sizeof(void*), old, &old);
    return true;
}
// The game's replays: StateReplay (REPLAY on the race results) and StateInstantReplay (from the pause
// menu, and the shots after a crash). While one is active the headset shows the race in stereo from
// every camera (AutosportSampleVehicleCamera, automaticFlatScreen): the replay's own cameras otherwise
// looked like the cycle of shots behind the results, so a replay started on the seated screen and
// changed to stereo only after twenty seconds in a row on a driving camera (user report, 23 Dec).
// StateInstantReplay with pause set (+0x124) only holds the picture under the crash menu.
enum class Replay { None, Results, Instant, Crash };
std::atomic<Replay> replay{Replay::None};
std::atomic<ULONGLONG> crashReplayAt{0}; // when a crash replay was entered
// The answer for the whole native frame (AutosportSampleVehicleCamera): the hooks run in mid-frame.
std::atomic<Replay> replayShown{Replay::None};
ULONGLONG replayLeft; // when an instant replay went back to the race, else 0
StateEnterFn stockReplayEnter, stockInstantReplayEnter;
StateLeaveFn stockReplayLeave, stockInstantReplayLeave;
void __fastcall replayEnter(void* state, void*, unsigned argument) {
    if (replay.exchange(Replay::Results) == Replay::None) AutosportLog("Replay entered: in stereo from every camera");
    stockReplayEnter(state, argument);
}
void __fastcall instantReplayEnter(void* state, void*, unsigned argument) {
    const BYTE* flags = static_cast<const BYTE*>(state) + 0x120; // terminal, -, silent, -, pause
    const Replay kind = flags[4] ? Replay::None : flags[0] ? Replay::Crash : Replay::Instant;
    if (kind == Replay::Crash) crashReplayAt.store(GetTickCount64());
    replay.store(kind);
    AutosportLog("Instant replay entered terminal=%u silent=%u pause=%u%s", flags[0], flags[2], flags[4],
                 kind == Replay::None ? "" : ": in stereo from every camera");
    stockInstantReplayEnter(state, argument);
}
void __fastcall replayLeave(void* state, void*) {
    stockReplayLeave(state);
    if (replay.exchange(Replay::None) != Replay::None) AutosportLog("Replay left");
}
void __fastcall instantReplayLeave(void* state, void*) {
    stockInstantReplayLeave(state);
    if (replay.exchange(Replay::None) != Replay::None) AutosportLog("Instant replay left");
}
void hookReplayStates() {
    const GameBuild& build = *AutosportGameBuild();
    // Leave first: an enter without its leave would never end.
    const bool results = patchSlot(build.replayTable, 12, build.replayLeave, reinterpret_cast<void*>(&replayLeave), reinterpret_cast<void**>(&stockReplayLeave)) &&
                         patchSlot(build.replayTable, 3, build.replayEnter, reinterpret_cast<void*>(&replayEnter), reinterpret_cast<void**>(&stockReplayEnter));
    const bool instant = patchSlot(build.instantReplayTable, 12, build.instantReplayLeave, reinterpret_cast<void*>(&instantReplayLeave), reinterpret_cast<void**>(&stockInstantReplayLeave)) &&
                         patchSlot(build.instantReplayTable, 3, build.instantReplayEnter, reinterpret_cast<void*>(&instantReplayEnter), reinterpret_cast<void**>(&stockInstantReplayEnter));
    AutosportLog("Replay states watched results=%d instant=%d", results, instant);
}
void hookIntroVideoStates() {
    static bool attempted;
    if (attempted || !regularPlay || !headset) return;
    attempted = true;
    StateLeaveFn champLeave = nullptr;
    const GameBuild& build = *AutosportGameBuild();
    const bool discipline = patchSlot(build.disciplineTable, 3, build.disciplineEnter, reinterpret_cast<void*>(&disciplineEnter), reinterpret_cast<void**>(&stockDisciplineEnter)) &&
                            patchSlot(build.disciplineTable, 12, build.videoLeave, reinterpret_cast<void*>(&introVideoLeave), reinterpret_cast<void**>(&stockVideoLeave));
    const bool champ = patchSlot(build.championshipTable, 3, build.championshipEnter, reinterpret_cast<void*>(&champEnter), reinterpret_cast<void**>(&stockChampEnter)) &&
                       patchSlot(build.championshipTable, 12, build.videoLeave, reinterpret_cast<void*>(&introVideoLeave), reinterpret_cast<void**>(&champLeave));
    AutosportLog("Intro video states watched discipline=%d champ=%d", discipline, champ);
    hookReplayStates();
}

// Test only, never passed by the launcher: with -gasvrtestpad=1 controller 0 is a virtual
// gamepad whose buttons the xr-sim harness sets by writing pad.txt (hex XINPUT_GAMEPAD
// wButtons) into the session folder. The game reads the keyboard through Raw Input and
// DirectInput, which a test cannot reach without taking the desktop's focus. Optional decimal
// fields after the buttons set the triggers (0-255) and the left stick (-32768-32767), as
// "BUTTONS LT RT LX LY", for a test that drives (capture/autodrive.py).
using XInputGetStateFn = DWORD (WINAPI*)(DWORD, XINPUT_STATE*);
using XInputGetCapabilitiesFn = DWORD (WINAPI*)(DWORD, DWORD, XINPUT_CAPABILITIES*);
XInputGetStateFn stockXInputGetState;
XInputGetCapabilitiesFn stockXInputGetCapabilities;
XINPUT_GAMEPAD testPadRead() {
    static ULONGLONG checked;
    static XINPUT_GAMEPAD pad;
    const ULONGLONG now = GetTickCount64();
    if (now - checked < 15) return pad;
    checked = now;
    wchar_t path[MAX_PATH]{};
    char text[64]{};
    DWORD read{};
    swprintf_s(path, L"%s\\pad.txt", directory);
    HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
    if (file == INVALID_HANDLE_VALUE) return pad = {};
    ReadFile(file, text, sizeof(text) - 1, &read, nullptr);
    CloseHandle(file);
    char* at = text;
    XINPUT_GAMEPAD next{};
    next.wButtons = WORD(strtoul(at, &at, 16));
    long values[4]{};
    for (long& value : values) value = strtol(at, &at, 10);
    next.bLeftTrigger = BYTE(std::clamp(values[0], 0L, 255L));
    next.bRightTrigger = BYTE(std::clamp(values[1], 0L, 255L));
    next.sThumbLX = SHORT(std::clamp(values[2], -32768L, 32767L));
    next.sThumbLY = SHORT(std::clamp(values[3], -32768L, 32767L));
    if (next.wButtons != pad.wButtons) AutosportLog("Test pad buttons=%04x", next.wButtons);
    return pad = next;
}
DWORD WINAPI testPadGetState(DWORD user, XINPUT_STATE* state) {
    if (user != 0 || !state) return stockXInputGetState(user, state);
    static DWORD packet;
    static XINPUT_GAMEPAD last{0xffff};
    const XINPUT_GAMEPAD pad = testPadRead();
    if (std::memcmp(&pad, &last, sizeof(pad))) { last = pad; ++packet; }
    *state = {};
    state->dwPacketNumber = packet;
    state->Gamepad = pad;
    return ERROR_SUCCESS;
}
// The game's XInputGetState in VR play: the test pad on controller 0 (-gasvrtestpad=1), and no
// controller input while the seat panel has it (seat.cpp: the panel's controller buttons).
DWORD WINAPI gameGetState(DWORD user, XINPUT_STATE* state) {
    const DWORD result = testPad ? testPadGetState(user, state) : stockXInputGetState(user, state);
    if (result == ERROR_SUCCESS && state && AutosportSeatWithholdsPad()) {
        state->Gamepad = {};
        state->dwPacketNumber ^= 0x40000000; // differs from the real packet, so the game takes it
    }
    return result;
}
DWORD WINAPI testPadCapabilities(DWORD user, DWORD flags, XINPUT_CAPABILITIES* caps) {
    if (user != 0 || !caps) return stockXInputGetCapabilities(user, flags, caps);
    *caps = {};
    caps->Type = XINPUT_DEVTYPE_GAMEPAD;
    caps->SubType = XINPUT_DEVSUBTYPE_GAMEPAD;
    caps->Gamepad.wButtons = 0xf3ff;
    return ERROR_SUCCESS;
}
// The game ignores input while its window is not the foreground one, and a test never takes the
// desktop's focus. With the test pad only, these report the game's own window as foreground.
using WindowQueryFn = HWND (WINAPI*)();
WindowQueryFn stockForeground, stockActive, stockFocus;
HWND ownWindow() {
    static HWND found;
    if (found && IsWindow(found)) return found;
    EnumWindows([](HWND window, LPARAM) -> BOOL {
        DWORD pid{};
        GetWindowThreadProcessId(window, &pid);
        if (pid != GetCurrentProcessId() || !IsWindowVisible(window) || GetWindow(window, GW_OWNER)) return TRUE;
        found = window;
        return FALSE;
    }, 0);
    return found;
}
HWND WINAPI testForeground() { HWND own = ownWindow(); return own ? own : stockForeground(); }
HWND WINAPI testActive() { HWND own = ownWindow(); return own ? own : stockActive(); }
HWND WINAPI testFocus() { HWND own = ownWindow(); return own ? own : stockFocus(); }

void hookTestPad() {
    static bool attempted;
    if (attempted || !(testPad || (regularPlay && headset)) || !adapterReady || !directory[0]) return;
    attempted = true;
    if (!testPad) {
        const bool state = hookImport("xinput1_3.dll", nullptr, reinterpret_cast<void*>(&gameGetState),
                                      reinterpret_cast<void**>(&stockXInputGetState), 2);
        AutosportLog("Controller filter for the seat panel state=%d", state);
        return;
    }
    const bool windows = hookImport("user32.dll", "GetForegroundWindow", reinterpret_cast<void*>(&testForeground), reinterpret_cast<void**>(&stockForeground)) &&
                         hookImport("user32.dll", "GetActiveWindow", reinterpret_cast<void*>(&testActive), reinterpret_cast<void**>(&stockActive)) &&
                         hookImport("user32.dll", "GetFocus", reinterpret_cast<void*>(&testFocus), reinterpret_cast<void**>(&stockFocus));
    AutosportLog("Test pad foreground report=%d", windows);
    const bool state = hookImport("xinput1_3.dll", nullptr, reinterpret_cast<void*>(&gameGetState),
                                  reinterpret_cast<void**>(&stockXInputGetState), 2);
    const bool caps = hookImport("xinput1_3.dll", nullptr, reinterpret_cast<void*>(&testPadCapabilities),
                                 reinterpret_cast<void**>(&stockXInputGetCapabilities), 4);
    AutosportLog("Test pad on controller 0 state=%d capabilities=%d", state, caps);
}
}

extern "C" HRESULT WINAPI AutosportCreateDevice(IDXGIAdapter* adapter, D3D_DRIVER_TYPE type, HMODULE software,
        UINT flags, const D3D_FEATURE_LEVEL* levels, UINT count, UINT sdk, ID3D11Device** device,
        D3D_FEATURE_LEVEL* achieved, ID3D11DeviceContext** context) {
    hookVideoLogging();
    hookIntroVideoStates();
    static bool seat;
    if (!seat && regularPlay && headset && adapterReady && directory[0]) { seat = true; AutosportSeatConfigure(directory); }
    hookTestPad();
    static bool rumble;
    if (!rumble && (regularPlay || testPad) && directory[0]) { rumble = true; AutosportConfigureRumble(GetCommandLineW()); }
    const HRESULT hr = AutosportSystemCreateDevice(adapter, type, software, flags, levels, count, sdk, device, achieved, context);
    if (SUCCEEDED(hr) && device && *device && headset) { AutosportConfigureTextureFiltering(*device); AutosportConfigureShadowBias(*device); AutosportConfigureShadowConstants(*device); AutosportConfigureDepthPrecision(*device); AutosportConfigureCockpitLight(*device); }
    if (SUCCEEDED(hr) && device && *device && regularPlay && headset) {
        wchar_t game[MAX_PATH]{};
        const DWORD length = GetModuleFileNameW(nullptr, game, MAX_PATH);
        if (wchar_t* slash = length && length < MAX_PATH ? wcsrchr(game, L'\\') : nullptr) {
            *slash = 0;
            AutosportConfigureCockpitTextures(*device, directory, game);
            AutosportConfigureCockpitLightProbe(*device, directory);
        }
    }
    if (SUCCEEDED(hr) && device && *device && regularPlay) AutosportConfigureCubeProbe(*device, directory);
    AutosportLog("D3D11 creation hr=%08lx nativeAdapter=%d device=%p captureRaceSecond=%u practiceSession=%d desktop=%d hudParts=%d:%u hudDistance=%.2f hudSize=%d%% hudOffset=%d,%d cm screenDistance=%.2f diagnostics=%d performanceDisplay=%d classicColor=%d",
                 hr, adapterReady, SUCCEEDED(hr) && device ? (void*)*device : nullptr, captureTime, practiceSession, desktopPlay,
                 hudPartsForced, hudParts, AutosportHudDistance(), hudSizePercent.load(), hudRightCm.load(), hudUpCm.load(), screenDistance, diagnosticLogging, performanceDisplay, classicColor);
    return hr;
}

#ifndef GASVR_PROXY
HRESULT AutosportSystemCreateDevice(IDXGIAdapter* adapter, D3D_DRIVER_TYPE type, HMODULE software, UINT flags, const D3D_FEATURE_LEVEL* levels,
        UINT count, UINT sdk, ID3D11Device** device, D3D_FEATURE_LEVEL* achieved, ID3D11DeviceContext** context) {
    return D3D11CreateDevice(adapter, type, software, flags, levels, count, sdk, device, achieved, context);
}
#endif

bool AutosportUseHeadset() { return headset; }
bool AutosportRegularPlay() { return regularPlay; }
bool AutosportStartInCockpit() { return startInCockpit; }
bool AutosportPracticeSession() { return practiceSession; }
// A launcher shortcut: " -gasvr<name>key=VK" with " -gasvr<name>mods=MASK" (1 Ctrl, 2 Alt, 4 Shift).
bool parseShortcut(const wchar_t* keyArg, const wchar_t* modsArg, unsigned& key, unsigned& modifiers) {
    const wchar_t* cmd = GetCommandLineW();
    wchar_t keyFormat[40]{}, modsFormat[40]{};
    if (swprintf_s(keyFormat, L"%s%%u", keyArg) < 0 || swprintf_s(modsFormat, L"%s%%u", modsArg) < 0) return false;
    const wchar_t* arg = wcsstr(cmd, keyArg);
    unsigned value{}, mods{};
    if (!arg || swscanf_s(arg, keyFormat, &value) != 1 || value < 8 || value > 254) return false;
    if (const wchar_t* modArg = wcsstr(cmd, modsArg)) {
        if (swscanf_s(modArg, modsFormat, &mods) != 1 || mods > 7) return false;
    }
    key = value; modifiers = mods;
    return true;
}
// -gasvrrecenterkey=VK -gasvrrecentermods=MASK: the launcher's recenter shortcut.
// -gasvrkeephorizon=0 also aligns pitch and roll to the head when recentering.
bool AutosportRecenterShortcut(unsigned& key, unsigned& modifiers) {
    static unsigned parsedKey, parsedModifiers;
    static const bool valid = parseShortcut(L" -gasvrrecenterkey=", L" -gasvrrecentermods=", parsedKey, parsedModifiers);
    key = parsedKey; modifiers = parsedModifiers;
    return valid;
}
bool AutosportFlatScreenShortcut(unsigned& key, unsigned& modifiers) {
    static unsigned parsedKey, parsedModifiers;
    static const bool valid = [] {
        const bool bound = parseShortcut(L" -gasvrflatkey=", L" -gasvrflatmods=", parsedKey, parsedModifiers);
        if (bound) AutosportLog("Flat screen key=%u modifiers=%u", parsedKey, parsedModifiers);
        return bound;
    }();
    key = parsedKey; modifiers = parsedModifiers;
    return valid;
}
// The launcher's controller / wheel buttons (launcher/Core/DeviceRecenter.cs) drop NAME.request into this
// play session's folder; each is checked every 100 ms and consumed here.
bool takeDeviceRequest(const wchar_t* name, ULONGLONG& checkedAt) {
    if (!regularPlay || !*directory) return false;
    const ULONGLONG now = GetTickCount64();
    if (now - checkedAt < 100) return false;
    checkedAt = now;
    wchar_t path[MAX_PATH]{};
    if (swprintf_s(path, L"%s\\%s.request", directory, name) < 0) return false;
    if (GetFileAttributesW(path) == INVALID_FILE_ATTRIBUTES) return false;
    DeleteFileW(path);
    return true;
}
bool AutosportTakeDeviceRecenter() {
    static ULONGLONG checkedAt;
    return takeDeviceRequest(L"recenter", checkedAt);
}
bool AutosportTakeDeviceFlatScreen() {
    static ULONGLONG checkedAt;
    return takeDeviceRequest(L"flat", checkedAt);
}
// Flat screen toggle: only the render thread changes it, between frames (native_ovr), so a frame is
// either stereo or on the seated screen throughout. Every session starts in stereo.
bool flatToggled;
void AutosportToggleFlatScreen(const char* source) {
    flatToggled = !flatToggled;
    AutosportLog("Flat screen %s by the %s at native frame=%llu", flatToggled ? "on: the race on the seated screen" : "off: the race in stereo",
                 source, AutosportNativeFrame());
}
bool AutosportFlatScreenToggled() { return flatToggled && regularPlay && headset; }
bool AutosportKeepHorizonLevel() {
    static const bool keep = wcsstr(GetCommandLineW(), L" -gasvrkeephorizon=0") == nullptr;
    return keep;
}
// -gasvreyesize=WIDTHxHEIGHT: the per-eye size reported to the game (density 1). Absent: the
// legacy 960x1080 per eye from the fixed 1920x1080 HMD descriptor.
bool AutosportEyeSizeRequest(unsigned& width, unsigned& height) {
    static const bool parsed = [] {
        const wchar_t* arg = wcsstr(GetCommandLineW(), L" -gasvreyesize=");
        unsigned w{}, h{};
        if (arg && swscanf_s(arg, L" -gasvreyesize=%ux%u", &w, &h) == 2 && w >= 64 && h >= 64 && w <= 8192 && h <= 8192) {
            eyeWidth = w; eyeHeight = h;
            return true;
        }
        return false;
    }();
    if (!parsed) return false;
    width = eyeWidth; height = eyeHeight;
    return true;
}
// -gasvrfov=X,Y: percent of each stereo eye's width and height kept, 10-100 (GRID2VR's crop). The
// launcher passes it only with -gasvreyesize, which it shrinks by the same percentages so pixels stay
// square. Applied only together with an eye size, and never to the seated screen.
bool AutosportFieldOfView(float& x, float& y) {
    static float fovX = 1.f, fovY = 1.f;
    static const bool cropped = [] {
        unsigned eyeW{}, eyeH{};
        const wchar_t* arg = wcsstr(GetCommandLineW(), L" -gasvrfov=");
        unsigned px{}, py{};
        if (!arg || swscanf_s(arg, L" -gasvrfov=%u,%u", &px, &py) != 2 || px < 10 || px > 100 || py < 10 || py > 100 ||
            (px == 100 && py == 100)) return false;
        if (!AutosportEyeSizeRequest(eyeW, eyeH)) {
            AutosportLog("VR field of view %u%% x %u%% ignored: no -gasvreyesize", px, py);
            return false;
        }
        fovX = px / 100.f; fovY = py / 100.f;
        AutosportLog("VR field of view cropped to %u%% wide, %u%% high (eye %ux%u)", px, py, eyeW, eyeH);
        return true;
    }();
    x = fovX; y = fovY;
    return cropped;
}
bool AutosportHudFollowsView() { return uiComparison ? captures == 1 : hudFollowsView; }
bool AutosportHudParts(unsigned& mask) { mask = hudParts; return hudPartsForced; }
bool AutosportPadState(unsigned long user, unsigned long& state) {
    if (user > 3) return false;
    XINPUT_GAMEPAD pad{};
    if (testPad && user == 0) pad = testPadRead();
    else {
        // A missing controller is slow to ask about: retried every 2 s.
        static ULONGLONG retryAt[4];
        static XInputGetStateFn direct;
        const ULONGLONG now = GetTickCount64();
        if (now < retryAt[user]) return false;
        XInputGetStateFn get = stockXInputGetState;
        if (!get) {
            if (!direct) if (HMODULE xinput = LoadLibraryW(L"xinput1_3.dll"))
                direct = reinterpret_cast<XInputGetStateFn>(GetProcAddress(xinput, MAKEINTRESOURCEA(2)));
            get = direct;
        }
        XINPUT_STATE current{};
        if (!get || get(user, &current) != ERROR_SUCCESS) { retryAt[user] = now + 2000; return false; }
        pad = current.Gamepad;
    }
    state = pad.wButtons | (pad.bLeftTrigger > 128 ? 0x10000u : 0u) | (pad.bRightTrigger > 128 ? 0x20000u : 0u);
    return true;
}
float AutosportHudDistance() { return hudDistanceCm.load() / 100.f; }
HudPlacement AutosportHudPlacement() { return {hudDistanceCm.load(), hudSizePercent.load(), hudRightCm.load(), hudUpCm.load()}; }
bool AutosportSetHudPlacement(const HudPlacement& placement) {
    if (!placement.Valid()) return false;
    hudDistanceCm = placement.distance; hudSizePercent = placement.size; hudRightCm = placement.right; hudUpCm = placement.up;
    return true;
}
bool AutosportDiagnosticLogging() { return diagnosticLogging; }
bool AutosportPerformanceDisplay() { return performanceDisplay; }
bool AutosportClassicColor() { return classicColor; }
float AutosportScreenDistance() { return screenDistance; }
// Every bridge session (headset play and the capture benchmark) keeps the game running when its
// window is inactive; the game otherwise drops to ~18 fps and pauses its startup videos.
bool AutosportKeepActive() { return keepActive; }
bool AutosportUiComparison() { return uiComparison; }
bool AutosportCompareSlate() { return compareSlate; }
const char* AutosportTransitionSample() {
    if (!uiComparison) return nullptr;
    static int lastPhase = -1;
    static ULONGLONG since;
    static unsigned slot;
    const int current = static_cast<int>(phase.load());
    const auto now = GetTickCount64();
    if (current != lastPhase) {
        since = now;
        slot = 0;
        lastPhase = current;
    }
    constexpr unsigned offsets[] = {120, 1400, 4000};
    if (slot >= ARRAYSIZE(offsets) || now - since < offsets[slot]) return nullptr;
    ++slot;
    constexpr const char* names[] = {"startup", "loading", "scene"};
    return names[current];
}
// Normal play before the first StateLoading: the startup videos. -gasvrstartupsource=eye keeps
// the HMD eye texture as the seated screen's source there (the pre-2026-11-10 behaviour).
bool AutosportStartupFromBackBuffer() {
    static const bool eye = wcsstr(GetCommandLineW(), L" -gasvrstartupsource=eye") != nullptr;
    static const bool sceneBack = wcsstr(GetCommandLineW(), L" -gasvrscenevideosource=eye") == nullptr;
    return regularPlay && headset && !eye &&
           (phase.load() == Phase::Startup || introVideo.load() || (sceneBack && sceneVideo.load()));
}
bool AutosportSceneVideo() { return sceneVideo.load() != nullptr; }
bool AutosportIntroVideo() { return introVideo.load() != 0; }
void AutosportSetVehicleViews(const void* manager) { vehicleViews = static_cast<const BYTE*>(manager); }
// The player's camera-button views for this race (native_ovr raceStartView), one bit per view
// index; 0 when none was found, and then every car view counts as driving.
std::atomic<unsigned> drivingViews{0};
bool drivingView = true;
bool driven, raceOver; // AutosportSampleVehicleCamera: the player has driven this race; it has ended
// A race start also sets up the race HUD (native_ovr hudEnabled) in the same native frame. The
// frontend's 3D car scenes (Normal play's menus after a race) request a start view too, without
// a HUD, and are not races.
uint64_t raceStartFrame, hudSetUpFrame;
void AutosportSetDrivingViews(unsigned mask) {
    drivingViews.store(mask);
    driven = raceOver = false;
    raceStartFrame = AutosportNativeFrame();
}
void AutosportRaceHudSetUp() { hudSetUpFrame = AutosportNativeFrame(); }
bool raceWithHud() {
    if (!raceStartFrame || !hudSetUpFrame) return false;
    const uint64_t gap = raceStartFrame > hudSetUpFrame ? raceStartFrame - hudSetUpFrame : hudSetUpFrame - raceStartFrame;
    return gap <= 2;
}
// Once per native frame. Headset play shows intro shots on the seated screen: the game draws
// them as a 2D broadcast layout (a dark info panel down the left side, black wipes), which
// does not work as a stereo world. Capture benchmarks keep their stereo shots.
void AutosportSampleVehicleCamera() {
    bool intro = false;
    int viewIndex = -2;
    if (regularPlay && headset && phase.load() == Phase::Scene && vehicleViews) {
        __try { intro = vehicleViews[0x834] == 0; viewIndex = *reinterpret_cast<const int*>(vehicleViews + 0x81C); }
        __except (EXCEPTION_EXECUTE_HANDLER) { vehicleViews = nullptr; }
    }
    // A view change passes through index -1 (no view) for a moment; it keeps the last answer.
    const unsigned driving = drivingViews.load();
    if (viewIndex >= 0) drivingView = !driving || (viewIndex < 32 && (driving >> viewIndex & 1));
    else if (viewIndex != -1) drivingView = false;
    static uint64_t checkedStart;
    if (raceStartFrame && raceStartFrame != checkedStart && AutosportNativeFrame() >= raceStartFrame + 5) {
        checkedStart = raceStartFrame;
        static unsigned logged;
        if (++logged <= 50) AutosportLog("Race start view at frame=%llu: %s", raceStartFrame,
            raceWithHud() ? "a race (its HUD was set up)" : "no race HUD, a frontend scene: menus are kept");
    }
    static int lastViewIndex = -3;
    if (viewIndex != lastViewIndex && viewIndex != -1) {
        static unsigned logged;
        if (++logged <= 200 && viewIndex >= 0) AutosportLog("Race scene view %d%s", viewIndex, drivingView ? "" : ": not a driving camera");
        lastViewIndex = viewIndex;
    }
    // The pre-race intro ends once the car camera has been live for five seconds in a row: the
    // game cuts to it briefly at scene start and between intro shots (Practice / Race).
    static ULONGLONG carLiveSince;
    if (regularPlay && headset && phase.load() == Phase::Scene && vehicleViews && !intro) {
        const ULONGLONG now = GetTickCount64();
        if (!carLiveSince) carLiveSince = now;
        if (!carCameraSeen && now - carLiveSince >= 5000) {
            carCameraSeen = true;
            AutosportLog("Race scene: car camera live for 5 s; the pre-race intro is over");
        }
    } else {
        carLiveSince = 0;
    }
    // The race is over once, after five seconds of driving on the player's own cameras, the game
    // cuts to an intro-style shot or to one of its replay cameras: Return to paddock area and the
    // finish show the results and the paddock menu over a cycle of such shots, which also uses
    // driving cameras (the bonnet, view 4). The cycle's shots last seconds; twenty seconds in a
    // row on a driving camera is driving again (after an instant replay, say). A new race start
    // or StateLoading clears it.
    static ULONGLONG drivingSince;
    // A replay's cameras say nothing about the race. The results follow their replay and the crash
    // menu the crash shots. After an instant replay things are as before it: the crash menu, or the
    // race, with a few seconds for its own camera to return.
    // On its way from the crash shots to the crash menu the game passes through a crash replay for about
    // 50 ms: that one stays on the seated screen instead of flashing up in stereo.
    const Replay entered = replay.load();
    const Replay shown = entered == Replay::Crash && GetTickCount64() - crashReplayAt.load() < 200 ? Replay::None : entered;
    const Replay lastReplay = replayShown.exchange(shown);
    if (shown != lastReplay) {
        if (shown == Replay::None) {
            if (lastReplay != Replay::Instant) raceOver = true;
            replayLeft = raceOver ? 0 : GetTickCount64();
        }
        drivingSince = 0;
    }
    const bool settling = replayLeft && GetTickCount64() - replayLeft < 5000;
    const bool onDrivingCamera = vehicleViews && !intro && viewIndex >= 0 && drivingView;
    if (shown != Replay::None) {
        // Not driving: neither starts nor ends the race.
    } else if (onDrivingCamera || (vehicleViews && viewIndex == -1 && !intro && drivingView)) {
        const ULONGLONG now = GetTickCount64();
        if (!drivingSince) drivingSince = now;
        if (!driven && now - drivingSince >= 5000) driven = true;
        if (raceOver && now - drivingSince >= 20000) {
            raceOver = false;
            AutosportLog("Race scene: driving again");
        }
    } else {
        drivingSince = 0;
        if (driven && vehicleViews && (intro || viewIndex >= 0) && !raceOver && !settling) {
            raceOver = true;
            AutosportLog("Race scene: the race is over (view %d%s); results and menus on the seated screen", viewIndex, intro ? ", intro shot" : "");
        }
    }
    if (intro != introShot) {
        introShot = intro;
        static unsigned changes;
        if (++changes <= 200) AutosportLog("Race scene camera: %s", !intro ? "car camera in stereo" : shown != Replay::None ? "replay shot in stereo"
            : AutosportPreRaceIntro3D() ? "pre-race intro shot in stereo, 2D overlay hidden" : "intro shot on the seated screen");
    }
    // The pause menu is laid out for the whole flat frame: in stereo it is head-locked and runs
    // past the bottom of the field of view. Show it on the seated screen, with the centred field
    // of view loading screens use, until the game clears its pause flag.
    bool paused = false;
    if (regularPlay && headset && phase.load() == Phase::Scene && pauseState) {
        __try { paused = pauseState[0x1301] != 0; }
        __except (EXCEPTION_EXECUTE_HANDLER) { pauseState = nullptr; }
    }
    if (paused != pauseMenu) {
        pauseMenu = paused;
        static unsigned changes;
        if (++changes <= 200) AutosportLog("Race pause menu %s", paused ? "open: seated screen" : "closed");
    }
}
bool AutosportPreRaceIntro3D() { return intro3d && introShot && !carCameraSeen && !sceneVideo.load() && !AutosportReplayShown(); }
void AutosportSetPauseState(const void* state) { pauseState = static_cast<const BYTE*>(state); }
bool AutosportPauseMenuShown() { return pauseMenu; }
bool AutosportReplayShown() { return replayShown.load() != Replay::None && regularPlay && headset; }
bool AutosportLoadingScreen() { return phase.load() == Phase::Loading; }
// A race scene of a race with a HUD (not the frontend's 3D car scenes): its 2D menus and overlays draw
// with the race's frontend camera (native_ovr updateUiCamera).
bool AutosportRaceMenus() { return regularPlay && headset && phase.load() == Phase::Scene && vehicleViews && raceWithHud(); }
const BYTE* AutosportGameImage() { return image; }
bool AutosportHookGameImport(const char* dll, const char* function, void* replacement, void** original) {
    return hookImport(dll, function, replacement, original);
}
bool AutosportHookGameImportOrdinal(const char* dll, WORD ordinal, void* replacement, void** original) {
    return hookImport(dll, nullptr, replacement, original, ordinal);
}
// The vehicle view manager's head-cam index for this race (raceStartView), and whether it is the
// live view: the manager's current view (+0x81C) in a race scene, not an intro shot, the pause
// menu or anything else on the seated screen.
std::atomic<int> headCamIndex{-1};
void AutosportSetHeadCam(int index) { headCamIndex.store(index); }
bool automaticFlatScreen();
// The flat screen toggle keeps the cockpit view: its seat position, the cockpit light and the seat panel.
bool AutosportCockpitView() {
    const int index = headCamIndex.load();
    if (!regularPlay || !headset || index < 0 || phase.load() != Phase::Scene || !vehicleViews || introShot || pauseMenu ||
        automaticFlatScreen()) return false;
    __try { return *reinterpret_cast<const int*>(vehicleViews + 0x81C) == index; }
    __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}
bool AutosportRaceScene() { return phase.load() == Phase::Scene; }
// Normal play reaches the main menus through StateLoading too, so a scene alone is not a race:
// the vehicle view manager is set only when a race scene starts (raceStartView) and cleared at
// the next StateLoading. Leaving a race (Return to paddock area, the finish) stays in the same
// scene: the results and the paddock menu are drawn over the game's own shots of the car, so
// the current view must also be one of the player's driving cameras, and the race not over.
// Back in the menus after a race, the frontend's 3D car scene requests a start view as well;
// only a start with a race HUD is a race.
bool AutosportCarCameraLive() {
    return regularPlay && headset && phase.load() == Phase::Scene && vehicleViews && !introShot && !pauseMenu && drivingView &&
           (!raceOver || AutosportReplayShown()) && raceWithHud();
}
// Once the race is over the results, the standings and the paddock menu stay on the seated
// screen until the next race start or StateLoading: the game shows them over a cycle of its own
// shots of the car, and its replay cameras among them (views such as 13 and 19, not the player's
// driving cameras) are not intro shots (+0x834 is set), so in 0.2.5 each of those flipped the
// view to stereo and drew the menus head-locked and twice their size (user report, 26 Nov).
// The flat screen toggle adds the rest of the race (AutosportFlatScreen). A replay is stereo throughout.
bool automaticFlatScreen() {
    const Phase current = phase.load();
    if (introVideo.load() || sceneVideo.load()) return true;
    if (current != Phase::Startup)
        return current == Phase::Loading ||
               (current == Phase::Scene && (pauseMenu || (!AutosportReplayShown() &&
                   ((introShot && !AutosportPreRaceIntro3D()) || (raceOver && regularPlay && headset)))));
    if (regularPlay) return true;
    // A benchmark can resume directly into a live race without another loading event.
    const BYTE* state = image + AutosportGameBuild()->benchmarkState;
    return !(*reinterpret_cast<const unsigned*>(state + 0x84) == 1 && state[0x94] == 1 &&
             state[0x8a] == 0 && *reinterpret_cast<const unsigned*>(state + 0x45e8) > 0);
}
bool AutosportFlatScreen() { return AutosportFlatScreenToggled() || automaticFlatScreen(); }

// These two call sites dispatch the paired enter/leave messages from StateLoading.
// Preserve the original event handling. Both calls use __thiscall and pop one argument.
using LoadingDispatch = void (__thiscall*)(void*, const void*);
void __fastcall AutosportLoadingEntered(void* dispatcher, void*, const void* event) {
    phase.store(Phase::Loading);
    if (introVideo.exchange(0)) AutosportLog("Intro video state forgotten at StateLoading");
    if (sceneVideo.exchange(nullptr)) AutosportLog("Video over the race scene forgotten at StateLoading");
    if (replay.exchange(Replay::None) != Replay::None) AutosportLog("Replay forgotten at StateLoading");
    replayShown.store(Replay::None);
    replayLeft = 0;
    vehicleViews = nullptr;
    drivingViews.store(0);
    drivingView = true;
    driven = raceOver = false;
    raceStartFrame = 0;
    introShot = false;
    carCameraSeen = false;
    pauseState = nullptr;
    pauseMenu = false;
    AutosportLog("StateLoading entered");
    reinterpret_cast<LoadingDispatch>(image + AutosportGameBuild()->loadingDispatch)(dispatcher, event);
}
void __fastcall AutosportLoadingExited(void* dispatcher, void*, const void* event) {
    reinterpret_cast<LoadingDispatch>(image + AutosportGameBuild()->loadingDispatch)(dispatcher, event);
    phase.store(Phase::Scene);
    AutosportLog("StateLoading exited");
}
const wchar_t* AutosportRunDirectory() { return directory; }
bool AutosportCaptureRequested() {
    if (regularPlay || captured || !adapterReady) return false;
    const BYTE* state = image + AutosportGameBuild()->benchmarkState;
    if (*reinterpret_cast<const unsigned*>(state + 0x84) != 1 || state[0x94] != 1 || state[0x8a] != 0) return false;
    captureFrame = *reinterpret_cast<const unsigned*>(state + 0x45e8);
    captureSeconds = *reinterpret_cast<const float*>(state + 0x45ec);
    return captureFrame > lastCapturedRaceFrame + (captures ? 3u : 0u) && std::isfinite(captureSeconds) &&
           captureSeconds >= captureTime && captureSeconds < captureTime + 8;
}
void AutosportCaptureCompleted() {
    AutosportLog("Captured active benchmark raceFrame=%u raceSeconds=%.6f hudFollow=%d", captureFrame, captureSeconds, AutosportHudFollowsView());
    lastCapturedRaceFrame = captureFrame;
    ++captures;
    captured = !uiComparison || captures == 2;
}
