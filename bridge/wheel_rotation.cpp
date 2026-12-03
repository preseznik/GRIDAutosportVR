// The cockpit steering wheel turns as far as the player's real wheel (the launcher's Controls ->
// Driving -> Cockpit steering wheel). -gasvrwheelrotation=DEGREES is the real wheel's lock-to-lock
// rotation; -gasvrwheeldriver=hide also hides the player's driver while the cockpit view is live.
// Without the argument the game's own wheel is kept. -gasvrsteeringcorrections=off (any wheel mode)
// drives the wheel's animation from the steering input alone (removeSteeringCorrections below).
//
// The game turns the cockpit wheel with a per-car animation clip named "steering" of about +-90
// degrees: the driver's update (VA D2C011, D2F05A) passes its filtered steering (-1..1, driver
// +0x4398) to VA CFB370, which sets the clip's time to (x + 1) * 0.5 * duration (anim = driver
// +0x28; clip player at anim +0x210: time +0x28, duration +0x2C). The anim object's update (VA
// D1CF80) then evaluates the clip and, for each animated part in the list at VA 11864E4 (0
// steering_wheel, 2 D_Lhand_Dummy, 3 D_Rhand_Dummy), copies the posed local matrix to the part's
// nodes through VA CF2720 (__thiscall(anim, part, const float* matrix) ret 8; node +0x30, four row
// vectors). Found with a hardware write breakpoint on the wheel node (vehicle +0xBCC) on xr-sim.
//
// The bridge takes that one call (VA D1D063) and, for the player's wheel, replaces the clip's
// rotation with (2 * time / duration - 1) * DEGREES / 2 about the clip's own axis, learnt from the
// game's matrix once the wheel is turned. The player's car is the one the camera shows (anim +4 ->
// +0x48 equals anim +0x24, the check the game makes at VA CFCFB0 before hiding the wheel in
// dash-cam). The hand grips (parts 2 and 3) are the wheel's children, so the hands turn with it:
// without -gasvrwheeldriver=hide (Follow) the wheel turns one to one with the real wheel up to the
// clip's own full-lock angle (anim +0x21C; 89.99 degrees on the R8) and holds there.
//
// Hiding the driver: the driver's model is an InCarCharacterModelNode (vtable VA 11859E8, made at
// VA CF7920). The bridge finds the player's in the driver object (taking the two VA CFB370 calls
// for it, at driver +0x18, where VA CF7D20 reads it too) and shrinks it to a point while
// AutosportCockpitView(); outside the cockpit the driver shows again.
//
// VAs above are the Steam AVX build's; GameBuild holds both builds' RVAs. The 2014 build's were
// mapped from the same structures: the part list (0, 2, 3, 25; VA 124E680) and its loop (VA 41D3F0,
// the posed-node lookup inlined, the copy VA 58B070 called at VA 41D4EA), the clip setter (VA
// C076A0: anim +0x210, (x + 1) * 0.5 * duration; callers VA 9715D2 with driver +0x4398, VA 713AA4)
// and InCarCharacterModelNode's registration (factory VA 7A7EC0, constructor VA 826480, vtable VA
// 124E530, whose first method returns the type). Every structure offset is the same.
#include <windows.h>
#include <algorithm>
#include <cmath>
#include <cstring>
#include <cwchar>
#include "game_build.h"
#include "bridge_api.h"

namespace {
constexpr DWORD driverAnim = 0x28, animCamera = 0x4, cameraVehicle = 0x48, animVehicle = 0x24;
constexpr DWORD animPlayer = 0x210, playerTime = 0x28, playerDuration = 0x2C;
constexpr DWORD animMaxAngle = 0x21C;                 // The clip's full-lock angle (radians), read from its keys at VA CFDDE0.
constexpr DWORD nodeLocal = 0x30;                     // A node's local matrix: four rows of four floats.
constexpr float driverScale = 1e-4f;
constexpr DWORD driverScan = 0x4800, animScan = 0x400;
constexpr int wheelPart = 0;
constexpr float pi = 3.14159265f;
using SetPartMatrixFn = void (__thiscall*)(void*, int, const float*);
using ClipSetterFn = void (__thiscall*)(void*, float);

BYTE* base;
const GameBuild* build;
SetPartMatrixFn stockSet;
ClipSetterFn stockClip;
float halfRange;                                       // Radians at full lock.
bool hideDriver;
// The player's wheel: its anim object and the clip's axis, learnt per car.
const BYTE* wheelAnim;
float axis[3];
float sign;
bool axisKnown, failed;
unsigned long long frames;
// The player's driver: its object, its model node, and whether the bridge hid it.
const BYTE* playerDriver;
BYTE* driverNode;
bool driverHidden;
float driverLocal[12];                                 // The driver model's rotation rows before hiding.

bool playerCar(const BYTE* anim) {
    const BYTE* camera = *reinterpret_cast<const BYTE* const*>(anim + animCamera);
    const BYTE* vehicle = *reinterpret_cast<const BYTE* const*>(anim + animVehicle);
    return camera && vehicle && *reinterpret_cast<const BYTE* const*>(camera + cameraVehicle) == vehicle;
}

// Rows are basis vectors (row-vector convention); v = 2 sin(angle) * axis.
void skew(const float* m, float (&v)[3]) {
    v[0] = m[1 * 4 + 2] - m[2 * 4 + 1];
    v[1] = m[2 * 4 + 0] - m[0 * 4 + 2];
    v[2] = m[0 * 4 + 1] - m[1 * 4 + 0];
}

float angleAbout(const float* m) {
    float v[3];
    skew(m, v);
    const float s = 0.5f * (v[0] * axis[0] + v[1] * axis[1] + v[2] * axis[2]);
    const float c = 0.5f * (m[0] + m[5] + m[10] - 1.f);
    return std::atan2(s, c);
}

// The rotation by `angle` about `axis`, written as rows (the transpose of the column form).
void rotation(float angle, float* m) {
    const float c = std::cos(angle), s = std::sin(angle), t = 1.f - c;
    const float x = axis[0], y = axis[1], z = axis[2];
    const float col[3][3] = {{t * x * x + c, t * x * y - s * z, t * x * z + s * y},
                             {t * x * y + s * z, t * y * y + c, t * y * z - s * x},
                             {t * x * z - s * y, t * y * z + s * x, t * z * z + c}};
    for (int r = 0; r < 3; ++r)
        for (int k = 0; k < 3; ++k) m[r * 4 + k] = col[k][r];
}

void replaceWheel(const BYTE* anim, float* m) {
    if (anim != wheelAnim) { wheelAnim = anim; axisKnown = false; }
    const BYTE* player = *reinterpret_cast<const BYTE* const*>(anim + animPlayer);
    if (!player) return;
    const float time = *reinterpret_cast<const float*>(player + playerTime);
    const float duration = *reinterpret_cast<const float*>(player + playerDuration);
    if (!(duration > 0.f) || !std::isfinite(time)) return;
    float x = 2.f * time / duration - 1.f;
    x = x < -1.f ? -1.f : x > 1.f ? 1.f : x;
    if (!axisKnown) {
        // Learn the clip's axis (and which way it turns) once it is turned well away from centre.
        float v[3];
        skew(m, v);
        const float length = std::sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        if (std::fabs(x) < 0.15f || length < 0.3f) return;
        for (int i = 0; i < 3; ++i) axis[i] = v[i] / length;
        sign = x > 0.f ? 1.f : -1.f;
        axisKnown = true;
        float check[16];
        rotation(angleAbout(m), check);
        float error = 0.f;
        for (int r = 0; r < 3; ++r)
            for (int k = 0; k < 3; ++k) error = (std::max)(error, std::fabs(check[r * 4 + k] - m[r * 4 + k]));
        AutosportLog("Wheel rotation: clip axis %.3f %.3f %.3f learnt at x %.3f (clip angle %.1f deg, rebuild error %.4f)",
                     axis[0], axis[1], axis[2], x, angleAbout(m) * 180.f / pi, error);
    }
    const float game = angleAbout(m);
    float wanted = sign * x * halfRange;
    if (!hideDriver) {
        // Follow: one to one with the real wheel up to the clip's own full lock, then held there, so the
        // hands (the wheel's children) stay within the range the game animates them for.
        float limit = *reinterpret_cast<const float*>(anim + animMaxAngle);
        if (!(limit > 0.2f && limit < 3.2f)) limit = 0.5f * pi;
        wanted = wanted > limit ? limit : wanted < -limit ? -limit : wanted;
    }
    rotation(wanted, m);
    if (++frames % 1800 == 1)
        AutosportLog("Wheel rotation: x %.3f, clip %.1f deg, wheel %.1f deg", x, game * 180.f / pi, wanted * 180.f / pi);
}

// The player's driver shows outside the cockpit view only. Its model node's visible bit does not
// stop it being drawn (xr-sim, 2 Dec), so the bridge shrinks the model to a point instead: the
// node's local rotation rows scaled by 1e-4 (kept invertible), restored when the cockpit view ends.
void applyDriver() {
    if (!driverNode) return;
    float* local = reinterpret_cast<float*>(driverNode + nodeLocal);
    if (AutosportCockpitView()) {
        if (!driverHidden) {
            std::memcpy(driverLocal, local, sizeof(driverLocal));
            driverHidden = true;
            AutosportLog("Wheel rotation: driver hidden in the cockpit view");
        }
        for (int i = 0; i < 12; ++i) local[i] = driverLocal[i] * driverScale;
    } else if (driverHidden) {
        std::memcpy(local, driverLocal, sizeof(driverLocal));
        driverHidden = false;
    }
}

BYTE* findDriverNode(const BYTE* object, DWORD bytes, DWORD& at) {
    const DWORD table = DWORD(UINT_PTR(base) + build->driverModelTable);
    for (DWORD offset = 0; offset < bytes; offset += 4) {
        const DWORD value = *reinterpret_cast<const DWORD*>(object + offset);
        if (value < 0x10000 || value >= 0x80000000) continue;
        __try {
            if (*reinterpret_cast<const DWORD*>(value) == table) { at = offset; return reinterpret_cast<BYTE*>(UINT_PTR(value)); }
        } __except (EXCEPTION_EXECUTE_HANDLER) {}
    }
    return nullptr;
}

void notePlayerDriver(const BYTE* driver) {
    const BYTE* anim = *reinterpret_cast<const BYTE* const*>(driver + driverAnim);
    if (!anim || !playerCar(anim) || driver == playerDriver) return;
    playerDriver = driver;
    driverNode = nullptr;
    driverHidden = false;
    DWORD at = 0;
    if ((driverNode = findDriverNode(driver, driverScan, at)) != nullptr) {
        AutosportLog("Wheel rotation: the player's driver model found at driver +0x%lX", at);
    } else if ((driverNode = findDriverNode(anim, animScan, at)) != nullptr) {
        AutosportLog("Wheel rotation: the player's driver model found at anim +0x%lX", at);
    } else {
        AutosportLog("Wheel rotation: the player's driver model was not found; the driver stays visible");
    }
}

void __fastcall clipSetterHook(void* driver, void*, float x) {
    stockClip(driver, x);
    if (!hideDriver || failed || !driver) return;
    __try { notePlayerDriver(static_cast<const BYTE*>(driver)); }
    __except (EXCEPTION_EXECUTE_HANDLER) {
        failed = true;
        AutosportLog("Wheel rotation stopped: the driver could not be read");
    }
}

void __fastcall setPartMatrixHook(void* anim, void*, int part, const float* matrix) {
    if (part == wheelPart && !failed && matrix) {
        __try {
            const BYTE* a = static_cast<const BYTE*>(anim);
            if (playerCar(a)) {
                replaceWheel(a, const_cast<float*>(matrix));
                if (hideDriver) applyDriver();
            }
        } __except (EXCEPTION_EXECUTE_HANDLER) {
            failed = true;
            AutosportLog("Wheel rotation stopped: the wheel's animation could not be read");
        }
    }
    stockSet(anim, part, matrix);
}

bool redirect(BYTE* call, const void* replacement) {
    DWORD old;
    if (!VirtualProtect(call, 5, PAGE_EXECUTE_READWRITE, &old)) return false;
    const INT32 delta = INT32(reinterpret_cast<uintptr_t>(replacement) - reinterpret_cast<uintptr_t>(call + 5));
    std::memcpy(call + 1, &delta, 4);
    VirtualProtect(call, 5, old, &old);
    FlushInstructionCache(GetCurrentProcess(), call, 5);
    return true;
}

bool callsTo(UINT call, UINT target) {
    return base[call] == 0xE8 && call + 5 + *reinterpret_cast<const INT32*>(base + call + 1) == target;
}

bool write(BYTE* at, const BYTE* bytes, SIZE_T size) {
    DWORD old;
    if (!VirtualProtect(at, size, PAGE_EXECUTE_READWRITE, &old)) return false;
    std::memcpy(at, bytes, size);
    VirtualProtect(at, size, old, &old);
    FlushInstructionCache(GetCurrentProcess(), at, size);
    return true;
}

// Each driver's update (Steam VA D2F064) builds the target its steering filter (VA D2BD90) moves the
// wheel clip towards from the car's steering input, then, with two switches its constructor turns on
// for every race (VA D355F8: manager +0xAEE8 and +0xAEE9 = 1): it swaps in the car's own steer
// (vehicle +0x1340, given the input's sign), and adds up to half lock more, signed by a vector of the
// car's (vehicle +0x11D8) whose length ramps it in between 800 and 1000. The bridge skips both, so the
// target is the steering input itself; the filter, and so the clip's range, are the game's. The added
// correction is what shakes the wheel and hands: on xr-sim (R8, Washington, test pad weaving at 0.25
// while driving, 3 Dec) the target strayed up to 0.55 from the input and its frame-to-frame change
// was 15 times the input's; the animation strayed up to 0.16. With both skipped, 0.035 and 0.03.
// The 2014 build has the same code (VA 713AE0 and 713AEC, jne short 3).
bool removeSteeringCorrections() {
    static const BYTE swapCheck[] = {0x80, 0xB8, 0xE8, 0xAE, 0, 0, 0}, termCheck[] = {0x80, 0xB8, 0xE9, 0xAE, 0, 0, 0};
    BYTE* swap = base + build->steerCorrections[0];
    BYTE* term = base + build->steerCorrections[1];
    // cmp; jne short (past taking the input) | cmp; store the target (5 bytes); je near (past the term).
    if (std::memcmp(swap, swapCheck, 7) || swap[7] != 0x75 || std::memcmp(term, termCheck, 7) || term[12] != 0x0F || term[13] != 0x84)
        return false;
    static const BYTE takeInput[] = {0x90, 0x90}, skipTerm[] = {0x90, 0xE9}; // je rel32 -> nop; jmp rel32 (same target).
    return write(swap + 7, takeInput, 2) && write(term + 12, skipTerm, 2);
}
} // namespace

void AutosportConfigureWheelRotation(const BYTE* image, const wchar_t* commandLine) {
    static bool attempted;
    if (attempted || !image || !commandLine) return;
    attempted = true;
    build = AutosportGameBuild();
    base = const_cast<BYTE*>(image);
    if (wcsstr(commandLine, L" -gasvrsteeringcorrections=off")) {
        if (build && removeSteeringCorrections())
            AutosportLog("Steering corrections (%s): removed; the driver's wheel follows the steering input", build->name);
        else
            AutosportLog("Steering corrections: this executable's code does not match; the game's are kept");
    }
    const wchar_t* option = wcsstr(commandLine, L" -gasvrwheelrotation=");
    if (!option) return;
    wchar_t* end;
    const long degrees = wcstol(option + 21, &end, 10);
    if (degrees < 90 || degrees > 2520) { AutosportLog("Wheel rotation: -gasvrwheelrotation must be 90 to 2520 degrees"); return; }
    halfRange = float(degrees) * 0.5f * pi / 180.f;
    hideDriver = wcsstr(commandLine, L" -gasvrwheeldriver=hide") != nullptr;
    bool ok = build && callsTo(build->wheelMatrixCall, build->wheelMatrix);
    if (ok)
        for (UINT call : build->wheelClipCalls) ok = ok && callsTo(call, build->wheelClip);
    if (!ok) { AutosportLog("Wheel rotation: this executable's code does not match; the game's own wheel is kept"); return; }
    stockSet = reinterpret_cast<SetPartMatrixFn>(base + build->wheelMatrix);
    stockClip = reinterpret_cast<ClipSetterFn>(base + build->wheelClip);
    ok = redirect(base + build->wheelMatrixCall, reinterpret_cast<const void*>(&setPartMatrixHook));
    if (hideDriver)
        for (UINT call : build->wheelClipCalls) ok = ok && redirect(base + call, reinterpret_cast<const void*>(&clipSetterHook));
    AutosportLog("Wheel rotation (%s): %ld degrees lock to lock, driver %s%s", build->name, degrees, hideDriver ? "hidden in the cockpit" : "shown, the wheel held at the game's full lock",
                 ok ? "" : " (not every call could be taken)");
}
