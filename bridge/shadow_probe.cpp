// The game's shadow cascade fit. The game fits its two shadow cascades once a frame in RVA 284BF0
// (Steam build), called once from 28B7E4 (thiscall on the shadow system, five arguments, ret 14h).
// The fourth argument is the car camera the cascades cover: up (+0x10), minus right (+0x20), forward
// (+0x30), position (+0x40), vertical field of view in radians (+0x50) and near (+0x54); the third's
// +0xF0 is its aspect. The fit reads nothing else of the view (each cascade is a frustum slice built
// from those, centred along +0x30). Both eyes then use the same world-to-shadow transform (checked
// with shadow_constants.cpp).
// Neither follows the head: the cascades covered the car camera's own view, about 43 degrees high at
// the window's aspect, while each eye sees about 100 degrees wherever the head turns. Ground and cars
// outside that view, such as the car's own shadow seen through the side window, fell outside the
// cascades and were drawn with straight-edged shadow from the shadow map's border. In a headset frame
// the fit therefore gets, for that call only, the view the eyes render (AutosportHeadView): the camera
// turned and moved by the head pose (and seat offset) as the game's eye views are, and a symmetric field
// of view that holds both eyes' frusta. -gasvrshadowhead=0 (test only) keeps the car camera's view.
// Test only: -gasvrshadowprobe=1 logs the fit's arguments and result every 300th frame (=N every Nth);
// -gasvrshadowfov=MILLIRADIANS and -gasvrshadowaspect=PERCENT force the covered field of view.
#include "game_build.h"
#include "bridge_api.h"
#include <windows.h>
#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <cwchar>

namespace {
using FitFn = void(__fastcall*)(void* self, void*, void* a0, void* a1, void* a2, void* a3, void* camera);
FitFn stockFit;
bool probing;
bool followHead = true;
float fitFov, fitAspect;
uint64_t lastFrame, callsThisFrame, callsLastFrame;
unsigned probeEvery = 300;

void dumpFloats(char* out, size_t size, const void* p, unsigned count) {
    size_t used = 0;
    __try {
        const float* f = static_cast<const float*>(p);
        for (unsigned i = 0; i < count && used + 16 < size; ++i)
            used += snprintf(out + used, size - used, "%s%.4g", i ? " " : "", f[i]);
    } __except (EXCEPTION_EXECUTE_HANDLER) { snprintf(out + used, size - used, " <unreadable>"); }
}

// Test only: the shadow system after the fit (its cascade matrices), 64 floats a line.
void probeResult(void* self) {
    if (AutosportNativeFrame() % probeEvery != 0 || callsThisFrame > 1) return;
    static char text[2048];
    for (unsigned offset = 0; offset < 0xC00; offset += 0x100) {
        dumpFloats(text, sizeof(text), static_cast<BYTE*>(self) + offset, 64);
        AutosportLog("Shadow fit result +%03X: %s", offset, text);
    }
}

void probe(void* self, void* a0, void* a1, void* a2, void* a3, void* camera) {
    const uint64_t frame = AutosportNativeFrame();
    if (frame != lastFrame) { callsLastFrame = callsThisFrame; callsThisFrame = 0; lastFrame = frame; }
    ++callsThisFrame;
    if (frame % probeEvery != 0 || callsThisFrame > 2) return;
    float head[4]{};
    AutosportHeadOrientation(head);
    AutosportLog("Shadow fit frame=%llu call=%llu previous_frame_calls=%llu self=%p a0=%p a1=%p a2=%p a3=%p camera=%p head_q=(%.4f %.4f %.4f %.4f)",
                 frame, callsThisFrame, callsLastFrame, self, a0, a1, a2, a3, camera, head[0], head[1], head[2], head[3]);
    static char text[2048];
    const void* args[] = {a0, a1, a2, a3, camera};
    const char* names[] = {"a0", "a1", "a2", "a3", "camera"};
    for (int i = 0; i < 5; ++i) {
        dumpFloats(text, sizeof(text), args[i], 96);
        AutosportLog("Shadow fit %s: %s", names[i], text);
    }
}

float savedFovForLog, savedAspectForLog;

struct Vec3 { float x, y, z; };
Vec3 operator+(Vec3 a, Vec3 b) { return {a.x + b.x, a.y + b.y, a.z + b.z}; }
Vec3 operator*(Vec3 a, float s) { return {a.x * s, a.y * s, a.z * s}; }
Vec3 rotated(const float (&q)[4], Vec3 v) {
    // q v q*, for a unit quaternion (x, y, z, w).
    const Vec3 u{q[0], q[1], q[2]};
    const float w = q[3];
    const Vec3 t{2 * (u.y*v.z - u.z*v.y), 2 * (u.z*v.x - u.x*v.z), 2 * (u.x*v.y - u.y*v.x)};
    return v + t * w + Vec3{u.y*t.z - u.z*t.y, u.z*t.x - u.x*t.z, u.x*t.y - u.y*t.x};
}

// The car camera turned to the view the eyes render: the game's eye views are the camera moved by the
// head pose in its own axes (x right, y up, -z forward), so the fit covers what the headset shows.
bool followView(BYTE* car, BYTE* tracked) {
    float q[4], position[3], tangents[4];
    if (!AutosportHeadView(q, position, tangents)) return false;
    float* f = reinterpret_cast<float*>(car);
    const Vec3 up{f[4], f[5], f[6]}, right{-f[8], -f[9], -f[10]}, forward{f[12], f[13], f[14]};
    auto world = [&](Vec3 v) { return right * v.x + up * v.y + forward * -v.z; };
    const Vec3 headUp = world(rotated(q, {0, 1, 0})), headRight = world(rotated(q, {1, 0, 0})), headForward = world(rotated(q, {0, 0, -1}));
    const Vec3 at = Vec3{f[16], f[17], f[18]} + world({position[0], position[1], position[2]});
    const float vertical = (std::max)(tangents[0], tangents[1]), horizontal = (std::max)(tangents[2], tangents[3]);
    if (!(vertical > 0 && vertical < 20 && horizontal > 0 && horizontal < 20)) return false;
    f[4] = headUp.x; f[5] = headUp.y; f[6] = headUp.z;
    f[8] = -headRight.x; f[9] = -headRight.y; f[10] = -headRight.z;
    f[12] = headForward.x; f[13] = headForward.y; f[14] = headForward.z;
    f[16] = at.x; f[17] = at.y; f[18] = at.z;
    f[20] = 2 * std::atan(vertical);
    *reinterpret_cast<float*>(tracked + 0xF0) = horizontal / vertical;
    static LONG logged;
    if (InterlockedIncrement(&logged) == 1)
        AutosportLog("Shadow cascades follow the head: %.1f x %.1f degrees covered (the car camera's %.1f degrees high, aspect %.2f)",
                     2 * std::atan(horizontal) * 57.2958f, 2 * std::atan(vertical) * 57.2958f,
                     savedFovForLog * 57.2958f, savedAspectForLog);
    return true;
}

}

void __fastcall AutosportShadowFit(void* self, void* edx, void* a0, void* a1, void* a2, void* a3, void* camera) {
    if (probing) probe(self, a0, a1, a2, a3, camera);
    BYTE* car = static_cast<BYTE*>(a3);
    BYTE* tracked = static_cast<BYTE*>(a2);
    // The car camera's fields the fit reads (+0x10 to +0x57) and the aspect, restored after the call.
    BYTE savedCamera[0x48];
    float savedAspect{};
    bool saved = false;
    __try {
        if (car && tracked) {
            std::memcpy(savedCamera, car + 0x10, sizeof(savedCamera));
            savedAspect = *reinterpret_cast<float*>(tracked + 0xF0);
            saved = true;
            savedFovForLog = *reinterpret_cast<float*>(car + 0x50);
            savedAspectForLog = savedAspect;
            if (followHead) followView(car, tracked);
            if (fitFov > 0) *reinterpret_cast<float*>(car + 0x50) = fitFov;
            if (fitAspect > 0) *reinterpret_cast<float*>(tracked + 0xF0) = fitAspect;
        }
    } __except (EXCEPTION_EXECUTE_HANDLER) {}
    stockFit(self, edx, a0, a1, a2, a3, camera);
    if (probing) probeResult(self);
    if (saved) {
        __try {
            std::memcpy(car + 0x10, savedCamera, sizeof(savedCamera));
            *reinterpret_cast<float*>(tracked + 0xF0) = savedAspect;
        } __except (EXCEPTION_EXECUTE_HANDLER) {}
    }
}

void AutosportConfigureShadowProbe(const BYTE* image) {
    const wchar_t* cmd = GetCommandLineW();
    if (const wchar_t* arg = wcsstr(cmd, L" -gasvrshadowprobe=")) {
        const unsigned every = wcstoul(arg + wcslen(L" -gasvrshadowprobe="), nullptr, 10);
        probing = every != 0;
        if (every > 1) probeEvery = every;
    }
    stockFit = reinterpret_cast<FitFn>(const_cast<BYTE*>(image) + AutosportGameBuild()->shadowFit);
    if (const wchar_t* arg = wcsstr(cmd, L" -gasvrshadowfov=")) fitFov = wcstoul(arg + wcslen(L" -gasvrshadowfov="), nullptr, 10) / 1000.f;
    if (const wchar_t* arg = wcsstr(cmd, L" -gasvrshadowaspect=")) fitAspect = wcstoul(arg + wcslen(L" -gasvrshadowaspect="), nullptr, 10) / 100.f;
    followHead = !wcsstr(cmd, L" -gasvrshadowhead=0");
    if (!followHead) AutosportLog("Shadow cascades keep the car camera's view (-gasvrshadowhead=0)");
}
