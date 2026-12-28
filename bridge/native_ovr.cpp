#include "native_ovr.h"
#include "loading_overlay.h"
#include "game_build.h"
#include "bridge_api.h"
#include "xr_bridge.h"
#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstddef>
#include <cstring>

namespace {
static_assert(sizeof(void*) == 4, "GRID Autosport uses the 32-bit Oculus ABI");
struct Pair { int x, y; };
struct Viewport { Pair position, size; };
struct Vec { float x, y, z; };
struct Rotation { float x, y, z, w; };
struct Pose { Rotation q; Vec position; };
struct Fov { float up, down, left, right; };
struct Matrix { float m[4][4]; }; // LibOVR matrices use rows and multiply column vectors.
struct EyeDesc {
    int eye;
    Fov fov;
    Viewport viewport;
    float pixelScale[2];
    Vec viewAdjust;
};
struct Hmd {
    void* sdkPrivate;
    int type;
    const char* product;
    const char* maker;
    unsigned char deviceInfo[0x3c];
    Fov defaultFov[2], maxFov[2];
    int order[2];
    Pair resolution, desktop;
    const char* displayName;
    int displayId;
};
struct Config {
    int api;
    Pair window;
    int samples;
    ID3D11Device* device;
    ID3D11DeviceContext* context;
    ID3D11RenderTargetView* rtv;
    IDXGISwapChain* chain;
};
struct EyeTexture {
    int api;
    Pair size;
    Viewport viewport;
    ID3D11Texture2D* texture;
    ID3D11ShaderResourceView* srv;
    UINT spare[6];
};
struct Timing {
    float delta;
    UINT pad;
    double start, timewarp, next, middle, scan[2];
};
static_assert(sizeof(Pose) == 28 && sizeof(EyeDesc) == 56 && sizeof(Timing) == 56);
static_assert(offsetof(Hmd, defaultFov) == 0x4c && offsetof(Hmd, order) == 0x8c &&
              offsetof(Hmd, resolution) == 0x94 && offsetof(Config, device) == 0x10);
static_assert(sizeof(EyeTexture) == 60 && offsetof(EyeTexture, texture) == 0x1c);

Hmd hmd{};
Config config{};
std::atomic<HWND> gameWindow{};
std::atomic<bool> benchmarkClosePosted{};
EyeDesc* descriptors = nullptr; // Owned by the game's current renderer.
Pose poses[2]{};
uint64_t frame = 0;
unsigned requestedEyes = 0;
bool frameOpen = false, recenter = true;
uint64_t viewsFrame = 0; // The native frame whose headset views (poses, field of view) were last applied.
Rotation originYaw{0, 0, 0, 1}; // Seat reference: heading only, or the whole head pose without Keep horizon level.
std::atomic<bool> recenterKeyPending{}, flatKeyPending{};
Vec originPosition{};
double previousBegin = 0;
using NativeEyeDesc = EyeDesc* (__thiscall*)(void*, int);
using NativeOrtho = Matrix* (__cdecl*)(Matrix*, Matrix, float, float, float, float);
using NativeCameraUpdate = void (__thiscall*)(void*);
NativeEyeDesc stockEyeDesc = nullptr;
NativeOrtho stockOrtho = nullptr;
NativeCameraUpdate stockCameraUpdate = nullptr;
const void* osdLayoutReturn = nullptr;
const BYTE* gameImage = nullptr;
thread_local int projectionEye = -1;
struct HudMatrices {
    Matrix original, seated;
    uint64_t frame;
    bool ready;
};
thread_local HudMatrices hudMatrices{};
// The eye whose HUD matrices the game set up last on this thread, and in which frame: its 2D passes
// follow at once (updateUiCamera's stereo menus).
thread_local int uiEye = -1;
thread_local uint64_t uiEyeFrame = 0;

Vec sub(Vec a, Vec b) { return {a.x - b.x, a.y - b.y, a.z - b.z}; }
Rotation conjugate(Rotation q) { return {-q.x, -q.y, -q.z, q.w}; }
Rotation multiply(Rotation a, Rotation b) {
    return {a.w*b.x + a.x*b.w + a.y*b.z - a.z*b.y, a.w*b.y - a.x*b.z + a.y*b.w + a.z*b.x,
            a.w*b.z + a.x*b.y - a.y*b.x + a.z*b.w, a.w*b.w - a.x*b.x - a.y*b.y - a.z*b.z};
}
Vec rotate(Rotation q, Vec p) {
    Rotation result = multiply(multiply(q, {p.x, p.y, p.z, 0}), conjugate(q));
    return {result.x, result.y, result.z};
}

// The caller builds both perspective and HUD matrices from this descriptor. Preserve the
// stock lookup verbatim and remember the eye for the subsequent, HUD-only SDK call.
EyeDesc* __fastcall selectProjectionEye(void* renderer, void*, int eye) {
    EyeDesc* desc = stockEyeDesc(renderer, eye);
    projectionEye = unsigned(eye) < 2 && descriptors && desc == descriptors + eye ? eye : -1;
    return desc;
}

bool seatedHud(Matrix& hud, const Matrix& projection, int eye) {
    const float sx = projection.m[0][0], sy = projection.m[1][1];
    const float cx = projection.m[0][2], cy = projection.m[1][2];
    const float densityX = (descriptors[0].pixelScale[0] + descriptors[1].pixelScale[0]) * .5f;
    const float densityY = (descriptors[0].pixelScale[1] + descriptors[1].pixelScale[1]) * .5f;
    if (!(sx > 0 && sy > 0 && densityX > 0 && densityY > 0) || projection.m[3][2] != -1.f ||
        projection.m[3][0] != 0 || projection.m[3][1] != 0 || projection.m[3][3] != 0) return false;
    const Pose& pose = poses[eye];
    const Rotation inverseEye = conjugate(pose.q);
    const Vec adjust = descriptors[eye].viewAdjust; // Eye-to-head offset in eye axes.
    // Metres; 1 m is GRID2VR's default. Every point scales with it, so the HUD keeps its angular size;
    // size scales that angular size, and the offset moves the whole HUD right / up in metres.
    const HudPlacement place = AutosportHudPlacement();
    const float distance = place.distance * .01f, size = place.size * .01f, right = place.right * .01f, up = place.up * .01f;
    for (int c = 0; c < 4; ++c) {
        const float w = hud.m[3][c];
        // Convert the authored perspective HUD's clip coordinates to a common seat plane.
        // The SDK perspective contains the lens-center term. Unlike the SDK ortho
        // helper, it has no explicit legacy 200-unit HUD disparity term.
        float x = (hud.m[0][c]+cx*w)/sx;
        float y = (hud.m[1][c]+cy*w)/sy;
        Vec point{distance*size*x*descriptors[eye].pixelScale[0]/densityX + right*w,
                  distance*size*y*descriptors[eye].pixelScale[1]/densityY + up*w, -distance*w};
        Vec local = rotate(inverseEye, {point.x-pose.position.x*w, point.y-pose.position.y*w,
                                        point.z-pose.position.z*w});
        local = {local.x+adjust.x*w, local.y+adjust.y*w, local.z+adjust.z*w};
        hud.m[0][c] = (sx*local.x+cx*local.z)/distance;
        hud.m[1][c] = (sy*local.y+cy*local.z)/distance;
        hud.m[3][c] = -local.z/distance;
        // In the game's perspective Zclip = A*W + B. Apply its same near/far
        // mapping to the relocated W so an ordinary head turn does not clip the artwork.
        hud.m[2][c] += (projection.m[2][2]/projection.m[3][2]) * (hud.m[3][c] - w);
    }
    return true;
}

Matrix* __cdecl hudOrtho(Matrix* output, Matrix projection, float scaleX, float scaleY,
                         float distance, float viewAdjustX) {
    Matrix* hud = stockOrtho(output, projection, scaleX, scaleY, distance, viewAdjustX);
    int eye = projectionEye;
    projectionEye = -1;
    uiEye = eye;
    uiEyeFrame = frame;
    hudMatrices.ready = false;
    if (frameOpen && descriptors && unsigned(eye) < 2 && (AutosportUseHeadset() || AutosportUiComparison()) &&
        !AutosportHudFollowsView() && !AutosportFlatScreen()) {
        Matrix seated = projection;
        if (seatedHud(seated, projection, eye)) {
            // Native code transposes both SDK matrices at 0x680400. Neither global is modified.
            for (int r=0; r<4; ++r) for (int c=0; c<4; ++c) {
                hudMatrices.original.m[r][c] = projection.m[c][r];
                hudMatrices.seated.m[r][c] = seated.m[c][r];
            }
            hudMatrices.frame = frame;
            hudMatrices.ready = true;
        }
    }
    return hud;
}

// The game's 2D menus, loading cards and overlays use an orthographic camera whose scale follows the
// game window while their layouts keep fixed units: x 800/width and y 400/height in a race scene, half
// that on the loading cards. So they shrank with a 4K window and ran past the seated screen's edges
// with a 1080p one (user report, 23 Dec: Vehicle Tuning without its left edge and last rows, the
// results' Replay button below the picture). These give each a fixed clip y per layout unit instead,
// and a clip x of the same size on the screen (y divided by the screen's aspect).
//
// Race scenes (pause, paddock, tuning, results, replay controls): 4/15 lifted by 0.15 of the half
// height, chosen on the pause screens so the tallest and widest fit (Difficulty with its XP panel,
// Rules), at 3840x2160 and at 800x600, where the panels sit lower. Loading cards: 1/3, their scale with
// the 800x600 window they were first checked at.
struct MenuLayout { float y, lift; const char* name; };
bool menuLayout(MenuLayout& layout) {
    if (AutosportPauseMenuShown()) layout = {4.f / 15.f, .15f, "pause menu"};
    else if (AutosportRaceMenus()) layout = {4.f / 15.f, .15f, "race scene"};
    else if (AutosportLoadingScreen()) layout = {1.f / 3.f, 0.f, "loading"};
    else return false;
    return true;
}

// A replay's controls sit on a dark panel that goes on far below them, and the same pass also draws the
// loading screen's lower panel with its grey bar. Both fill the lower half of the view in stereo, so the
// picture ends just below the controls. In layout units below the middle (xr-sim, 24 Dec, 1280x720 to
// 3840x2160): panel from 2.7, controls down to 3.3, loading panel from 4.2. In a window less wide than 16:9
// every menu sits lower, by 0.48 with 800x600. The camera's scale is x 800 / width and y 400 / height.
// 2D menus do not use their depth, so the near plane makes the cut: zero depth at that height. The
// factor only keeps the rest of the layout well inside the far plane.
void cutReplayMenu(Matrix& m, float scaleX, float scaleY) {
    const float shape = scaleX / scaleY * .5f - 9.f / 16.f; // the window's height / width, over 16:9's
    const float bottom = 3.53f + (shape > 0 ? 2.56f * shape : 0.f);
    for (int r = 0; r < 4; ++r) m.m[r][2] = .01f * (m.m[r][1] / scaleY + bottom * m.m[r][3]);
}

// A replay in stereo keeps the game's 2D overlay (its controls), which the game draws at the same
// place in each eye's image: stuck to the head, with the layout scale above. Puts it on the seated
// screen's rectangle in front of the seat instead, seen by each eye from where it is. The game has moved
// it to the eye's lens centre; that goes first, or the two eyes would see it at different places.
constexpr float menuScreenAspect = 16.f / 9.f;
bool seatedMenu(Matrix& m, const MenuLayout& layout, int eye) {
    const EyeDesc& desc = descriptors[eye];
    const float width = desc.fov.left + desc.fov.right, height = desc.fov.up + desc.fov.down;
    if (!(m.m[0][0] > 0 && m.m[1][1] > 0 && m.m[3][3] > 0 && width > 0 && height > 0)) return false;
    const float scaleX = m.m[0][0], scaleY = m.m[1][1];
    const float toY = layout.y / scaleY, toX = layout.y / menuScreenAspect / scaleX;
    const float distance = AutosportScreenDistance(), halfWidth = AutosportScreenWidth * .5f, halfHeight = halfWidth / menuScreenAspect;
    const float offsetX = (desc.fov.left - desc.fov.right) / width, offsetY = (desc.fov.down - desc.fov.up) / height;
    for (int r = 0; r < 4; ++r) { m.m[r][0] -= offsetX * m.m[r][3]; m.m[r][1] -= offsetY * m.m[r][3]; }
    cutReplayMenu(m, scaleX, scaleY);
    const Pose& pose = poses[eye];
    const Rotation inverseEye = conjugate(pose.q);
    for (int r = 0; r < 4; ++r) { // The camera keeps the transpose of the SDK's matrices: a row per input.
        const float w = m.m[r][3];
        const Vec point{halfWidth * toX * m.m[r][0], halfHeight * (toY * m.m[r][1] + layout.lift * w), -distance * w};
        Vec local = rotate(inverseEye, {point.x - pose.position.x*w, point.y - pose.position.y*w, point.z - pose.position.z*w});
        local = {local.x + desc.viewAdjust.x*w, local.y + desc.viewAdjust.y*w, local.z + desc.viewAdjust.z*w};
        const float clipW = -local.z / distance;
        m.m[r][0] = 2.f / width * local.x / distance + offsetX * clipW;
        m.m[r][1] = 2.f / height * local.y / distance + offsetY * clipW;
        m.m[r][3] = clipW;
    }
    return true;
}

void __fastcall updateUiCamera(void* camera, const void* drawCaller, const BYTE* renderer) {
    // 0x1C6478 binds osd/osd_layout to FE manager+0x164. At 0x1B7ACC its root
    // and camera are passed to the unique 0x1B7AEB draw. Other FE draws share
    // this callback and must keep their own projection, even in the same race frame.
    if (AutosportUiComparison() && !AutosportFlatScreen()) {
        static const void* observedCallers[12]{};
        static unsigned count;
        bool seen=false;
        for (unsigned i=0; i<count; ++i) if (observedCallers[i]==drawCaller) seen=true;
        if (!seen && count < 12) {
            observedCallers[count++] = drawCaller;
            AutosportLog("Native FE scene draw callerRVA=%X frame=%llu", unsigned(static_cast<const BYTE*>(drawCaller)-gameImage-5), frame);
        }
    }
    // The loading panel in a race (AutosportDrawFrontendOverlay), in stereo and on the flat screen: every
    // point to the right of the picture. Only in the stereo pass, where the native draw restores the matrix.
    if (AutosportFrontendOutOfView() && *reinterpret_cast<const DWORD*>(renderer + 0x52e8) && renderer[0x52f1]) {
        auto& m = *reinterpret_cast<Matrix*>(static_cast<BYTE*>(camera) + 0x110);
        for (int r = 0; r < 4; ++r) m.m[r][0] = 3.f * m.m[r][3];
        stockCameraUpdate(camera);
        return;
    }
    if (drawCaller == osdLayoutReturn && !AutosportFlatScreen() && !AutosportHudFollowsView()) {
        auto* bytes = static_cast<BYTE*>(camera);
        // The native draw saves/restores the projection only in this stereo pass.
        const bool stereo = *reinterpret_cast<const DWORD*>(renderer + 0x52e8) && renderer[0x52f1];
        const bool current = hudMatrices.ready && frameOpen && frame == hudMatrices.frame;
        const bool matches = current && !std::memcmp(bytes + 0x110, &hudMatrices.original, sizeof(Matrix));
        if (AutosportUiComparison()) {
            static unsigned observed;
            const unsigned state = (stereo ? 1u : 0u) | (bytes[0xe0] ? 2u : 0u) |
                                   (current ? 4u : 0u) | (matches ? 8u : 0u);
            if (!(observed & (1u << state))) {
                observed |= 1u << state;
                const Matrix& m = *reinterpret_cast<const Matrix*>(bytes + 0x110);
                AutosportLog("osd_layout camera frame=%llu stereo=%u perspective=%u current=%u matches=%u xy=(%.6g,%.6g) zw=(%.6g,%.6g)",
                    frame, unsigned(stereo), unsigned(bytes[0xe0]), unsigned(current), unsigned(matches),
                    m.m[0][0], m.m[1][1], m.m[2][3], m.m[3][3]);
            }
        }
        // d_osd.pssg names this root camera osd_perspective_camCamera, isPerspective=1.
        if (stereo && bytes[0xe0] == 1 && matches) {
            // The original draw saved this camera field at 0x720BB9 and restores it at
            // 0x720D34 after submitting this batch. Never alter the renderer-global matrix.
            std::memcpy(bytes + 0x110, &hudMatrices.seated, sizeof(Matrix));
            static LONG notified;
            if (InterlockedCompareExchange(&notified, 1, 0) == 0)
                AutosportLog("Seated HUD applied to osd/osd_layout draw RVA 1B7AEB");
        }
    }
    // Menus, loading screens, the intro shots' broadcast layout and the in-race pause menu on the
    // seated screen. The game lays its 2D frontend out for the eye texture's pixel aspect (about
    // 0.94:1 on a Quest 3), so a layout made for 16:9 loses its sides; the screen itself shows
    // the frame at the flat field of view's aspect (applyViews: at least 16:9). Squeeze this
    // draw's clip x by the ratio of the two, so the whole 16:9 layout lands in the eye image and
    // the screen stretches it back to its own proportions. Only in the stereo pass, where the
    // native draw restores this field after the batch (0x720BB9 / 0x720D34), so the change never
    // accumulates.
    // Where the layout's own scale is known (menuLayout), it gets that instead.
    if (drawCaller != osdLayoutReturn && AutosportFlatScreen() && descriptors) {
        auto* bytes = static_cast<BYTE*>(camera);
        const bool stereo = *reinterpret_cast<const DWORD*>(renderer + 0x52e8) && renderer[0x52f1];
        const EyeDesc& eye = descriptors[0];
        const float pixels = eye.viewport.size.y > 0 ? float(eye.viewport.size.x) / float(eye.viewport.size.y) : 0.f;
        const float tangents = eye.fov.up + eye.fov.down > 0 ? (eye.fov.left + eye.fov.right) / (eye.fov.up + eye.fov.down) : 0.f;
        const float squeeze = tangents > 0 ? pixels / tangents : 0.f;
        const float fit = squeeze > .2f && squeeze < .999f ? squeeze : 1.f;
        MenuLayout known{0, 0, "window"};
        const bool wanted = menuLayout(known);
        if (stereo && (wanted || fit < 1.f)) {
            auto& m = *reinterpret_cast<Matrix*>(bytes + 0x110);
            const bool layout = wanted && m.m[0][0] > 0 && m.m[1][1] > 0 && tangents > 0;
            const float toX = layout ? known.y / tangents / m.m[0][0] : fit;
            const float toY = layout ? known.y / m.m[1][1] : 1.f;
            // Each caller once for every kind of screen.
            static struct { const void* caller; const char* kind; } logged[32];
            static unsigned count;
            const char* kind = layout ? known.name : "window";
            bool seen = false;
            for (unsigned i = 0; i < count; ++i) if (logged[i].caller == drawCaller && logged[i].kind == kind) seen = true;
            if (!seen && count < 32) {
                logged[count++] = {drawCaller, kind};
                AutosportLog("Seated-screen FE draw callerRVA=%X (%s) perspective=%u camera xy=(%.4g,%.4g) layout %.3f:1, eye %.3f:1, screen %.3f:1: clip x scaled by %.3g, y by %.3g and lifted by %.3g",
                             unsigned(static_cast<const BYTE*>(drawCaller)-gameImage-5), kind, unsigned(bytes[0xe0]),
                             m.m[0][0], m.m[1][1], m.m[0][0] != 0 ? m.m[1][1] / m.m[0][0] : 0.f, pixels, tangents, toX, toY, layout ? known.lift : 0.f);
            }
            if (layout && AutosportReplayShown()) cutReplayMenu(m, m.m[0][0], m.m[1][1]);
            for (int r = 0; r < 4; ++r) {
                m.m[r][0] *= toX;
                m.m[r][1] = m.m[r][1] * toY + (layout ? known.lift * m.m[r][3] : 0.f);
            }
        }
    } else if (drawCaller != osdLayoutReturn && AutosportReplayShown() && descriptors && frameOpen && unsigned(uiEye) < 2 && uiEyeFrame == frame) {
        auto* bytes = static_cast<BYTE*>(camera);
        const bool stereo = *reinterpret_cast<const DWORD*>(renderer + 0x52e8) && renderer[0x52f1];
        MenuLayout known{};
        if (stereo && !bytes[0xe0] && menuLayout(known)) {
            auto& m = *reinterpret_cast<Matrix*>(bytes + 0x110);
            const float x = m.m[0][0], y = m.m[1][1];
            const bool placed = seatedMenu(m, known, uiEye);
            static struct { const void* caller; int eye; } logged[16];
            static unsigned count;
            bool seen = false;
            for (unsigned i = 0; i < count; ++i) if (logged[i].caller == drawCaller && logged[i].eye == uiEye) seen = true;
            if (!seen && count < 16) {
                logged[count++] = {drawCaller, uiEye};
                AutosportLog("Stereo replay FE draw callerRVA=%X eye=%d camera xy=(%.4g,%.4g): %s", unsigned(static_cast<const BYTE*>(drawCaller)-gameImage-5),
                             uiEye, x, y, placed ? "placed in front of the seat" : "left as it is");
            }
        }
    }
    stockCameraUpdate(camera);
}

// The AVX UI draw saves EBX and uses it as the pre-alignment stack base at
// 0x720B80. ECX is the camera for the original __thiscall update. EDX is dead
// here and supplies the draw caller. EDI is the renderer used by the save/restore gate.
__declspec(naked) void uiCameraCall() {
    __asm {
        push edi
        mov edx, dword ptr [ebx+4]
        call updateUiCamera
        ret
    }
}
double clockSeconds() {
    LARGE_INTEGER ticks, frequency;
    QueryPerformanceFrequency(&frequency);
    QueryPerformanceCounter(&ticks);
    return static_cast<double>(ticks.QuadPart) / frequency.QuadPart;
}

// The main window procedure (RVA 4E0E50) sets the game window's inactive flag (+0x1D9) on
// WM_ACTIVATEAPP and clears it on WM_ACTIVATE; the startup videos stop advancing while it is
// set, and the rest of the game drops to ~18 fps. A headset player rarely has the game window
// focused, and test runs share the desktop, so bridge sessions withhold the deactivations
// (-gasvrkeepactive=0 opts out). Every activation change is logged.
WNDPROC stockWndProc = nullptr;
LRESULT CALLBACK gameWndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam) {
    const bool keep = AutosportKeepActive();
    switch (message) {
    case WM_ACTIVATEAPP:
        AutosportLog("Window WM_ACTIVATEAPP active=%u frame=%llu%s", unsigned(wParam != 0), frame,
                     !wParam && keep ? " (withheld)" : "");
        if (!wParam && keep) return 0;
        break;
    case WM_ACTIVATE:
        AutosportLog("Window WM_ACTIVATE state=%u minimized=%u frame=%llu%s", unsigned(LOWORD(wParam)),
                     unsigned(HIWORD(wParam) != 0), frame, LOWORD(wParam) == WA_INACTIVE && keep ? " (withheld)" : "");
        if (LOWORD(wParam) == WA_INACTIVE && keep) return 0;
        break;
    case WM_KILLFOCUS:
        if (keep) return 0; // Keyboard focus moves regardless; the game is not told.
        break;
    case WM_CHAR:
        // The seat panel's Tab / Enter / Esc / Backspace characters.
        if (AutosportUseHeadset() && (wParam == 9 || wParam == 13 || wParam == 27 || wParam == 8) && AutosportSeatBlocksKey(
                wParam == 9 ? VK_TAB : wParam == 13 ? VK_RETURN : wParam == 27 ? VK_ESCAPE : VK_BACK)) return 0;
        break;
    case WM_KEYDOWN: case WM_SYSKEYDOWN: case WM_KEYUP: case WM_SYSKEYUP: {
        if (AutosportUseHeadset() && AutosportSeatKey(UINT(wParam), message == WM_KEYDOWN || message == WM_SYSKEYDOWN, (lParam & (1L << 30)) != 0))
            return 0;
        // The launcher's recenter and flat screen shortcuts, matched with exactly their modifiers. They
        // are consumed so the game and Windows do not also act on them (F10 would open the system menu).
        if (!AutosportUseHeadset()) break;
        struct Shortcut { bool (*read)(unsigned&, unsigned&); std::atomic<bool>* pending; const char* name; };
        for (const Shortcut& shortcut : {Shortcut{AutosportRecenterShortcut, &recenterKeyPending, "Recenter"},
                                         Shortcut{AutosportFlatScreenShortcut, &flatKeyPending, "Flat screen"}}) {
            unsigned key{}, modifiers{};
            if (!shortcut.read(key, modifiers) || wParam != key) continue;
            // Physical modifier state: the window thread's GetKeyState snapshot goes stale when the
            // game loses focus mid-keystroke (e.g. Alt+Tab leaves Alt "held"). Alt also sets bit 29.
            auto down = [](int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; };
            const unsigned held = (down(VK_CONTROL) ? 1u : 0u) | (down(VK_MENU) || (lParam & (1L << 29)) ? 2u : 0u) | (down(VK_SHIFT) ? 4u : 0u);
            const bool pressed = message == WM_KEYDOWN || message == WM_SYSKEYDOWN;
            if (held != modifiers) {
                if (pressed) AutosportLog("%s key ignored: modifiers held=%u expected=%u frame=%llu", shortcut.name, held, modifiers, frame);
                continue;
            }
            if (pressed && !(lParam & (1L << 30))) {
                *shortcut.pending = true;
                AutosportLog("%s shortcut pressed key=%u modifiers=%u frame=%llu", shortcut.name, key, modifiers, frame);
            }
            return 0;
        }
        break;
    }
    case WM_SIZE:
        if (wParam == SIZE_MINIMIZED || wParam == SIZE_RESTORED)
            AutosportLog("Window WM_SIZE %s frame=%llu", wParam == SIZE_MINIMIZED ? "minimized" : "restored", frame);
        break;
    }
    return CallWindowProcW(stockWndProc, window, message, wParam, lParam);
}
void watchGameWindow(HWND window) {
    if (stockWndProc || !window || !IsWindowUnicode(window)) return;
    DWORD pid{};
    if (!GetWindowThreadProcessId(window, &pid) || pid != GetCurrentProcessId()) return;
    stockWndProc = reinterpret_cast<WNDPROC>(SetWindowLongW(window, GWL_WNDPROC, reinterpret_cast<LONG>(&gameWndProc)));
    const HWND foreground = GetForegroundWindow();
    AutosportLog("Window procedure watched=%d keepActive=%d foreground=%d active=%d",
                 stockWndProc != nullptr, AutosportKeepActive(), foreground == window, GetActiveWindow() == window);
}

// Shortly after the title scene appears (native frame ~2300 on xr-sim), the game stops calling
// the HMD frame path and draws the menus with its own swap-chain Present, uncapped (~1200/s).
// While that lasts, each game Present is shown on the seated screen (showMenuPresent), which
// also paces the menu to the headset. presentMirror's own Present is excluded.
using PresentFn = HRESULT (STDMETHODCALLTYPE*)(IDXGISwapChain*, UINT, UINT);
PresentFn stockPresent = nullptr;
thread_local bool mirrorPresenting = false;
uint64_t hmdBegins = 0; // Native BeginFrame calls; unchanged between two Presents = HMD path idle.
bool showMenuPresent(IDXGISwapChain* chain);
HRESULT STDMETHODCALLTYPE watchedPresent(IDXGISwapChain* chain, UINT sync, UINT flags) {
    if (!mirrorPresenting) {
        static ULONGLONG since;
        static unsigned count, transitions;
        static uint64_t startBegins = UINT64_MAX;
        const ULONGLONG now = GetTickCount64();
        if (startBegins != hmdBegins) {
            // Capped, in case a mode interleaves HMD frames and presents every frame.
            if (++transitions <= 40) {
                if (startBegins != UINT64_MAX && count)
                    AutosportLog("Game Presents ended: %u in %llums", count, now - since);
                AutosportLog("Game Present without the HMD path from native frame=%llu sync=%u", frame, sync);
            }
            startBegins = hmdBegins; since = now; count = 0;
        }
        if (++count % 10000 == 0)
            AutosportLog("Game Presents continuing: %u in %llums nativeFrame=%llu", count, now - since, frame);
        showMenuPresent(chain);
    }
    const HRESULT hr = stockPresent(chain, sync, flags);
    if (chain == config.chain) AutosportKeepCockpitLight(config.context);
    return hr;
}
void watchPresent(IDXGISwapChain* chain) {
    if (stockPresent || !chain) return;
    void** table = *reinterpret_cast<void***>(chain);
    DWORD protection{};
    if (!VirtualProtect(&table[8], sizeof(void*), PAGE_EXECUTE_READWRITE, &protection)) return;
    stockPresent = reinterpret_cast<PresentFn>(table[8]);
    table[8] = reinterpret_cast<void*>(&watchedPresent);
    DWORD previous{};
    VirtualProtect(&table[8], sizeof(void*), protection, &previous);
    AutosportLog("Swap chain Present watched");
}

char __cdecl initialize() { return 1; }
Hmd* __cdecl createHmd(int index) {
    if (index != 0) return nullptr;
    hmd = {};
    hmd.type = 6; // DK2 descriptor layout consumed by this game.
    hmd.product = "GRID Autosport VR";
    hmd.maker = "GRID Autosport VR";
    hmd.displayName = "";
    hmd.resolution = {1920, 1080};
    for (int eye = 0; eye != 2; ++eye) {
        hmd.order[eye] = eye;
        hmd.maxFov[eye] = hmd.defaultFov[eye] = {1, 1, 1, 1};
        poses[eye] = {{0, 0, 0, 1}, {}};
    }
    recenter = true;
    AutosportLog("native Oculus device created (AVX)");
    return &hmd;
}

// The flat screen key or button pressed since the last frame switches between stereo and the seated
// screen before this frame's presentation is fixed.
void takeFlatScreenToggle() {
    if (flatKeyPending.exchange(false)) AutosportToggleFlatScreen("key");
    if (AutosportTakeDeviceFlatScreen()) AutosportToggleFlatScreen("controller / wheel button");
}

void closeFrame() {
    if (frameOpen) AutosportCancelViews(frame);
    frameOpen = false;
    requestedEyes = 0;
}
void __cdecl destroyHmd(Hmd* target) {
    if (target != &hmd) return;
    closeFrame();
    AutosportCloseBridge();
    config = {};
    descriptors = nullptr;
    viewsFrame = 0;
    previousBegin = 0;
}
void __cdecl shutdownLegacySdk() {}
char __cdecl attachWindow(Hmd* target, HWND, const void*, const void*) {
    return target == &hmd;
}
char __cdecl dismissHealthWarning(Hmd*) { return 0; }
void __cdecl setCaps(Hmd*, unsigned) {}
char __cdecl configureTracking(Hmd* target, unsigned, unsigned) { return target == &hmd; }
void __cdecl recenterTracking(Hmd*) {
    recenter = true;
    AutosportRecenterSeatedScreen();
    AutosportLog("Native recenter requested frame=%llu", frame);
}

// This SDK returns an 8-byte size in EDX:EAX. The game scales it relative to its display mode.
uint64_t __cdecl textureSize(Hmd* target, int eye, Fov, float density) {
    if (target != &hmd || unsigned(eye) > 1 || !(density > 0 && density <= 4)) return 0;
    UINT width = UINT((hmd.resolution.x / 2) * density);
    UINT height = UINT(hmd.resolution.y * density);
    unsigned requestedWidth{}, requestedHeight{};
    if (AutosportEyeSizeRequest(requestedWidth, requestedHeight)) { width = UINT(requestedWidth * density); height = UINT(requestedHeight * density); }
    AutosportLog("Native texture size request eye=%d density=%.3f -> %ux%u", eye, density, width, height);
    return uint64_t(width) | (uint64_t(height) << 32);
}
void setOptics(int eye, Fov fov, Vec adjustment) {
    hmd.defaultFov[eye] = fov;
    if (!descriptors) return;
    auto& desc = descriptors[eye];
    desc.fov = fov;
    desc.viewAdjust = adjustment;
    desc.pixelScale[0] = desc.viewport.size.x / (fov.left + fov.right);
    desc.pixelScale[1] = desc.viewport.size.y / (fov.up + fov.down);
}
char __cdecl configureRenderer(Hmd* target, const Config* next, unsigned, const Fov* fov, EyeDesc* output) {
    if (target != &hmd || !next || !output || !fov || next->api != 5 || !next->device ||
        !next->context || next->window.x < 2 || next->window.y < 1) return 0;
    closeFrame();
    config = *next;
    DXGI_SWAP_CHAIN_DESC swap{};
    if (config.chain && SUCCEEDED(config.chain->GetDesc(&swap))) {
        gameWindow.store(swap.OutputWindow);
        watchGameWindow(swap.OutputWindow);
        watchPresent(config.chain);
    }
    descriptors = output;
    int middle = config.window.x / 2;
    for (int eye = 0; eye != 2; ++eye) {
        output[eye] = {};
        output[eye].eye = eye;
        output[eye].viewport = {{eye ? middle : 0, 0}, {eye ? config.window.x-middle : middle, config.window.y}};
        // This build's SDK calls the field ViewAdjust. It translates the view matrix,
        // so a left eye located at negative head-space X has positive adjustment.
        setOptics(eye, fov[eye], {eye == 0 ? .032f : -.032f, 0, 0});
    }
    AutosportLog("native renderer configured: %dx%d device=%p context=%p", config.window.x,
                 config.window.y, (void*)config.device, (void*)config.context);
    return 1;
}

// flat: the frame is shown on the seated screen (startup, loading), not as a stereo projection.
// The headset's lenses are off-centre (e.g. 54 degrees inward, 40 outward), which pushes the game's
// centred loading cards past the eye image's edge. A flat screen needs no lens match, so give the
// game a centred field of view with the same total width and height.
void applyViews(const BridgeView (&views)[2], bool flat) {
    Vec center{};
    for (auto& v : views) {
        center.x += .5f*v.position[0];
        center.y += .5f*v.position[1];
        center.z += .5f*v.position[2];
    }
    if (recenter) {
        // Average the two eye forward vectors so canted displays center symmetrically.
        float x = 0, z = 0;
        for (auto& v : views) {
            auto q = v.orientation;
            auto forward = rotate({q[0], q[1], q[2], q[3]}, {0, 0, -1});
            x -= forward.x;
            z -= forward.z;
        }
        float yaw = -.5f * std::atan2(x, z);
        originYaw = {0, std::sin(yaw), 0, std::cos(yaw)};
        if (!AutosportKeepHorizonLevel()) {
            // Align pitch and roll too: the reference becomes the inverse of the head pose.
            const auto& a = views[0].orientation; const auto& b = views[1].orientation;
            const float sign = a[0]*b[0] + a[1]*b[1] + a[2]*b[2] + a[3]*b[3] < 0 ? -1.f : 1.f;
            Rotation head{a[0] + sign*b[0], a[1] + sign*b[1], a[2] + sign*b[2], a[3] + sign*b[3]};
            const float length = std::sqrt(head.x*head.x + head.y*head.y + head.z*head.z + head.w*head.w);
            if (length > 1e-6f) originYaw = conjugate({head.x/length, head.y/length, head.z/length, head.w/length});
        }
        originPosition = center;
        recenter = false;
    }
    // The seated screen shows its scenes as a monitor does: the head stays at the recentered seat,
    // facing forward, with both eyes at its centre, so looking around does not move the picture. Until
    // 0.2.18 only the flat screen toggle did; behind the menus, the results and the intro shots the
    // picture crept with every small head movement, and its edges shimmered (user report, 23 Dec).
    const bool still = flat;
    for (int eye = 0; eye != 2; ++eye) {
        auto& v = views[eye];
        Rotation q{v.orientation[0], v.orientation[1], v.orientation[2], v.orientation[3]};
        Vec pos{v.position[0], v.position[1], v.position[2]};
        poses[eye] = still ? Pose{{0, 0, 0, 1}, {}} : Pose{multiply(originYaw, q), rotate(originYaw, sub(center, originPosition))};
        Fov fov{std::tan(v.fov[2]), -std::tan(v.fov[3]), -std::tan(v.fov[0]), std::tan(v.fov[1])};
        if (flat) {
            // Centred, and at least 16:9: the game lays its menus, loading cards and intro
            // broadcast layout out for a widescreen frame, and a headset's own field of view
            // (about 0.94:1 on a Quest 3) cut their sides off. The seated screen shows the image
            // at this field of view's aspect, so the pixels need not be square.
            constexpr float widescreen = 16.f / 9.f;
            const float vertical = .5f * (fov.up + fov.down);
            const float horizontal = (std::max)(.5f * (fov.left + fov.right), vertical * widescreen);
            fov = {vertical, vertical, horizontal, horizontal};
        } else if (float keepX, keepY; AutosportFieldOfView(keepX, keepY)) {
            // VR field of view: the stereo eye keeps the middle of its view about the optical axis
            // (tangents scaled, as GRID2VR). The submitted layer carries the same crop (xr_bridge).
            fov.left *= keepX; fov.right *= keepX; fov.up *= keepY; fov.down *= keepY;
        }
        setOptics(eye, fov, still ? Vec{} : rotate(conjugate(q), sub(center, pos)));
    }
}

// Nontrivial legacy structure returns carry an explicit output pointer before the HMD.
Timing* __cdecl beginFrame(Timing* timing, Hmd* target, unsigned) {
    *timing = {};
    if (target != &hmd || !descriptors) return timing;
    closeFrame();
    ++hmdBegins;
    ++frame; // GRID passes frameIndex=0 on every call. This serial identifies one native begin/end pair.
    takeFlatScreenToggle();
    AutosportTakePanelPause();
    AutosportSampleVehicleCamera(); // Fixes this frame's presentation (stereo or seated screen).
    AutosportBeginLoadingOverlayFrame(frame, !AutosportFlatScreen());
    BridgeView views[2]{};
    frameOpen = AutosportBeginViews(config.device, config.context, AutosportUseHeadset(), frame, views);
    if (frameOpen) {
        if (AutosportTakeRecenterRequest()) recenter = true;
        if (recenterKeyPending.exchange(false)) {
            recenter = true;
            AutosportRecenterSeatedScreen();
            AutosportLog("Recentered by the shortcut at frame=%llu keepHorizonLevel=%d", frame, AutosportKeepHorizonLevel());
        }
        if (AutosportTakeDeviceRecenter()) {
            recenter = true;
            AutosportRecenterSeatedScreen();
            AutosportLog("Recentered by the controller / wheel button at frame=%llu keepHorizonLevel=%d", frame, AutosportKeepHorizonLevel());
        }
        applyViews(views, AutosportFlatScreen());
        viewsFrame = frame;
        if (frame == 1) AutosportLog("Native BeginFrame: %s", AutosportBridgeStatus());
    }
    else if (frame == 1 || frame % 300 == 0) AutosportLog("begin frame %llu: %s", frame, AutosportBridgeStatus());
    double now = clockSeconds();
    double dt = now - previousBegin;
    if (!(dt >= .001 && dt <= .1)) dt = 1.0 / 75.0;
    const double predictedPeriod = AutosportDisplayPeriodSeconds();
    if (frameOpen && predictedPeriod > 0) dt = predictedPeriod;
    previousBegin = now;
    timing->delta = static_cast<float>(dt);
    timing->start = now;
    timing->next = now + dt;
    timing->timewarp = timing->middle = timing->scan[0] = timing->scan[1] = now + dt * .5;
    return timing;
}
Pose* __cdecl eyePose(Pose* output, Hmd* target, int eye) {
    *output = {{0, 0, 0, 1}, {}};
    if (target == &hmd && unsigned(eye) < 2) {
        *output = poses[eye];
        // Seat adjustment (seat.cpp): metres right / up / forward in the recentered seated space
        // (x right, y up, -z forward), while the cockpit view is live.
        float seat[3];
        if (AutosportSeatOffset(seat)) {
            output->position.x += seat[0]; output->position.y += seat[1]; output->position.z -= seat[2];
        }
        if (frameOpen) requestedEyes |= (1u << eye);
    }
    return output;
}

DXGI_FORMAT colorFamily(DXGI_FORMAT format) {
    switch (format) {
    case DXGI_FORMAT_R8G8B8A8_TYPELESS:
    case DXGI_FORMAT_R8G8B8A8_UNORM_SRGB: return DXGI_FORMAT_R8G8B8A8_UNORM;
    case DXGI_FORMAT_B8G8R8A8_TYPELESS:
    case DXGI_FORMAT_B8G8R8A8_UNORM_SRGB: return DXGI_FORMAT_B8G8R8A8_UNORM;
    default: return format;
    }
}

void presentMirror(ID3D11Texture2D* packed) {
    if (!config.chain) return;
    ID3D11Texture2D* back = nullptr;
    if (packed && SUCCEEDED(config.chain->GetBuffer(0, IID_PPV_ARGS(&back)))) {
        if (back != packed) {
            D3D11_TEXTURE2D_DESC src{}, dst{};
            packed->GetDesc(&src);
            back->GetDesc(&dst);
            if (src.Width == dst.Width && src.Height == dst.Height &&
                colorFamily(src.Format) == colorFamily(dst.Format)) {
                if (src.SampleDesc.Count == dst.SampleDesc.Count && src.SampleDesc.Quality == dst.SampleDesc.Quality)
                    config.context->CopySubresourceRegion(back, 0, 0, 0, 0, packed, 0, nullptr);
                else if (src.SampleDesc.Count > 1 && dst.SampleDesc.Count == 1)
                    config.context->ResolveSubresource(back, 0, packed, 0, colorFamily(dst.Format));
            } else {
                // The eye image is a different size from the window (always, in headset play):
                // draw the left eye scaled and centre-cropped instead of leaving the window black.
                static bool logged;
                const bool drawn = AutosportDrawMirror(back);
                if (!logged) { logged = true; AutosportLog("Desktop mirror %ux%u from the eye image %ux%u: %s", dst.Width, dst.Height, src.Width, src.Height, drawn ? "scaled" : "not drawn"); }
            }
        }
        back->Release();
    }
    // The native Oculus submit bypasses the ordinary game swap-chain Present.
    mirrorPresenting = true;
    config.chain->Present(0, 0);
    mirrorPresenting = false;
}

// A game Present while the HMD path is idle carries a finished flat frame (the menus). End
// the HMD frame the game abandoned, then show the back buffer on the seated screen. The
// bridge's xrWaitFrame paces these presents to the headset.
bool showMenuPresent(IDXGISwapChain* chain) {
    static uint64_t seenBegins = UINT64_MAX;
    static bool showing;
    if (!AutosportUseHeadset() || !descriptors || chain != config.chain) return false;
    const bool hmdIdle = seenBegins == hmdBegins;
    if (hmdIdle) takeFlatScreenToggle();
    seenBegins = hmdBegins;
    if (!hmdIdle) {
        if (showing) AutosportLog("Menu presents on the seated screen ended at native frame=%llu", frame);
        showing = false;
        return false;
    }
    if (frameOpen) closeFrame();
    ID3D11Texture2D* back = nullptr;
    if (FAILED(chain->GetBuffer(0, IID_PPV_ARGS(&back))) || !back) return false;
    D3D11_TEXTURE2D_DESC desc{};
    back->GetDesc(&desc);
    BridgeView views[2]{};
    BridgeEndResult result{};
    ++frame;
    if (AutosportBeginViews(config.device, config.context, true, frame, views)) {
        const RECT full{0, 0, LONG(desc.Width), LONG(desc.Height)};
        const RECT rects[2]{full, full};
        result = AutosportEndViews(back, 0, rects, frame, nullptr, BridgePresentation::FlatScreen);
    }
    back->Release();
    static unsigned reported;
    if (!showing || (!result.submitted && reported < 20)) {
        if (!result.submitted) ++reported;
        AutosportLog("Menu present native frame=%llu back=%ux%u format=%u submitted=%u status=%s", frame,
                     desc.Width, desc.Height, unsigned(desc.Format), unsigned(result.submitted), AutosportBridgeStatus());
    }
    showing = true;
    return result.submitted;
}
bool startupFromBack = false;
void __cdecl endFrame(Hmd* target, const Pose*, const EyeTexture* eyes) {
    if (target != &hmd) return;
    if (frameOpen && eyes && eyes[0].api == 5 && eyes[1].api == 5 && eyes[0].texture &&
        eyes[0].texture == eyes[1].texture) {
        RECT rects[2]{};
        for (int i = 0; i < 2; ++i) {
            const auto& v = eyes[i].viewport;
            rects[i] = {v.position.x, v.position.y, v.position.x + v.size.x, v.position.y + v.size.y};
        }
        const char* overlay = AutosportLoadingOverlaySample(frame);
        bool capture = !overlay && requestedEyes == 3 && AutosportCaptureRequested();
        const char* transition = (overlay || capture) ? nullptr : AutosportTransitionSample();
        const auto mode = AutosportFlatScreen() ? BridgePresentation::FlatScreen : BridgePresentation::Stereo;
        startupFromBack = AutosportStartupFromBackBuffer();
        static int lastMode = -1;
        if (lastMode != static_cast<int>(mode)) {
            lastMode = static_cast<int>(mode);
            AutosportLog("Native frame %llu presentation=%s HUD follows view=%d", frame,
                         mode == BridgePresentation::FlatScreen ? "seated-screen" : "race-stereo", AutosportHudFollowsView());
        }
        // The startup videos never reach the eye texture (a flat dark fill). Show the game's
        // back buffer on the seated screen until the first loading state instead.
        ID3D11Texture2D* back = nullptr;
        if (startupFromBack && mode == BridgePresentation::FlatScreen && config.chain &&
            FAILED(config.chain->GetBuffer(0, IID_PPV_ARGS(&back)))) back = nullptr;
        BridgeEndResult result{};
        if (back && back != eyes[0].texture) {
            D3D11_TEXTURE2D_DESC desc{};
            back->GetDesc(&desc);
            const RECT full{0, 0, LONG(desc.Width), LONG(desc.Height)};
            const RECT whole[2]{full, full};
            result = AutosportEndViews(back, 0, whole, frame, nullptr, mode);
            static bool noted;
            if (!noted) {
                noted = true;
                AutosportLog("Startup seated screen from the back buffer %ux%u format=%u frame=%llu submitted=%u",
                             desc.Width, desc.Height, unsigned(desc.Format), frame, unsigned(result.submitted));
            }
            static unsigned introFrames;
            if ((AutosportIntroVideo() || AutosportSceneVideo()) && introFrames++ % 180 == 0 && introFrames < 180 * 60)
                AutosportLog("Video on the seated screen from the back buffer %ux%u native frame=%llu submitted=%u",
                             desc.Width, desc.Height, frame, unsigned(result.submitted));
        } else {
            result = AutosportEndViews(eyes[0].texture, 0, rects, frame,
                                       (capture || transition || overlay) ? AutosportRunDirectory() : nullptr, mode);
        }
        if (back) back->Release();
        AutosportFinishLoadingOverlayFrame(frame, result.captured);
        {
            // One line per eye-target size: the size the game actually renders each eye at.
            static UINT loggedWidth, loggedHeight;
            D3D11_TEXTURE2D_DESC packedDesc{};
            eyes[0].texture->GetDesc(&packedDesc);
            if (packedDesc.Width != loggedWidth || packedDesc.Height != loggedHeight) {
                loggedWidth = packedDesc.Width; loggedHeight = packedDesc.Height;
                AutosportLog("Native eye target %ux%u samples=%u left=%ld,%ld,%ld,%ld right=%ld,%ld,%ld,%ld frame=%llu", packedDesc.Width, packedDesc.Height,
                             packedDesc.SampleDesc.Count, rects[0].left, rects[0].top, rects[0].right, rects[0].bottom,
                             rects[1].left, rects[1].top, rects[1].right, rects[1].bottom, frame);
            }
        }
        // Diagnostic logging samples every 300th frame (about 3 s), else every 1800th.
        if (frame == 1 || frame % (AutosportDiagnosticLogging() ? 300 : 1800) == 0 || result.captured)
            AutosportLog("Frame %llu pose-mask=%u packed=%p submitted=%u status=%s", frame, requestedEyes,
                         static_cast<void*>(eyes[0].texture), result.submitted, AutosportBridgeStatus());
        if (result.captured) {
            AutosportLog("native EndFrame %llu: packed=%p pose-request-mask=%u left=%ld,%ld,%ld,%ld right=%ld,%ld,%ld,%ld",
                         frame, (void*)eyes[0].texture, requestedEyes, rects[0].left, rects[0].top,
                         rects[0].right, rects[0].bottom, rects[1].left, rects[1].top, rects[1].right, rects[1].bottom);
            if (capture) AutosportCaptureCompleted();
            else if (transition) AutosportLog("UI transition sample phase=%s nativeFrame=%llu", transition, frame);
        } else if (capture && (frame < 3 || frame % 120 == 0)) {
            AutosportLog("native capture pending: %s", AutosportBridgeStatus());
        }
        frameOpen = false;
    } else {
        if (frameOpen && (frame < 3 || frame % 120 == 0)) AutosportLog("native submit lacks a common D3D11 eye texture");
        closeFrame();
    }
    // During startup the back buffer already holds the frame shown on the desktop; keep it.
    presentMirror(eyes && eyes[0].api == 5 && !startupFromBack ? eyes[0].texture : nullptr);
    startupFromBack = false;
}

struct Site { UINT call, target; void (__cdecl *replacement)(); UINT resume; };
void __cdecl prepareGameExit() {
    AutosportLog("Native terminal cleanup RVA=%X callerThread=%lu", AutosportGameBuild()->terminalCleanup, GetCurrentThreadId());
    AutosportPrepareForGameExit();
    reinterpret_cast<void (__cdecl*)()>(gameImage + AutosportGameBuild()->terminalCleanup)();
}
void __cdecl finishBenchmark() {
    // The benchmark worker has already committed to ExitProcess(0). Let it
    // return to the engine so the ordinary window close can run on the owner.
    if (benchmarkClosePosted.exchange(true)) return;
    const HWND window = gameWindow.load();
    DWORD pid{};
    if (window && GetWindowThreadProcessId(window, &pid) && pid == GetCurrentProcessId() &&
        PostMessageW(window, WM_CLOSE, 0, 0)) {
        AutosportLog("Native benchmark finished; queued game window close from thread=%lu", GetCurrentThreadId());
        return;
    }
    AutosportLog("Native benchmark window unavailable; forwarding original terminal exit");
    AutosportPrepareForGameExit();
    reinterpret_cast<void (__cdecl*)()>(gameImage + AutosportGameBuild()->terminalExit)();
    ExitProcess(0);
}
// Race start camera. When the race scene begins, RVA 2D4AE5 looks up the player's view by
// name on the vehicle view manager (RVA 830300: __thiscall, djb2 of the name against each
// view's hash at +0xD0, index or -1) and selects it: the saved current_camera, or chase_close
// in benchmark and attract sessions (Practice / Race). With -gasvrcockpit=1 a headset Practice
// / Race session gets the car's head-cam (the driver cockpit, defined for every shipped car)
// instead, or the game's choice for a car without one. It runs on the game's own thread; the
// camera button still cycles views afterwards.
using ViewLookupFn = int (__thiscall*)(void*, const char*);
ViewLookupFn stockViewLookup = nullptr;
int __fastcall raceStartView(void* manager, void*, const char* requested) {
    AutosportSetVehicleViews(manager);
    // The seat adjustment follows this race's head-cam: its index, and the car it belongs to (the
    // view's owner +0x84 holds the car's model name at +8, e.g. "sls"; seat.cpp).
    const int cockpit = stockViewLookup(manager, "head-cam");
    AutosportSetHeadCam(cockpit);
    char car[8]{};
    if (cockpit >= 0) {
        using ViewFn = const BYTE* (__thiscall*)(void*, int);
        __try {
            const BYTE* view = reinterpret_cast<ViewFn>(const_cast<BYTE*>(gameImage) + AutosportGameBuild()->vehicleView)(manager, cockpit);
            const BYTE* owner = *reinterpret_cast<const BYTE* const*>(view + 0x84);
            const char* name = *reinterpret_cast<const char* const*>(owner + 8);
            for (int i = 0; i < 3 && name[i]; ++i) car[i] = name[i];
            if (name[3]) car[0] = 0;
        } __except (EXCEPTION_EXECUTE_HANDLER) { car[0] = 0; }
    }
    AutosportSeatCar(car);
    // The player's own cameras: the six the camera button cycles through (chase_close 0, chase_far
    // 1, bumper 2, bonnet 4, head-cam 6, dash-cam 10 in the cars checked, the Focus and the Cruze; names matched
    // to the views' djb2 hashes at +0xD0) and their Look Back / Left / Right views. Only these
    // count as driving (game_device AutosportCarCameraLive): after a race the game cuts to its
    // own shots of the car under the race results and the paddock menu, and its replay cameras
    // (gp_roof, gp_side_L, gp_wheel_R...) are not intro shots.
    unsigned driving = 0;
    for (const char* name : {"chase_close", "chase_far", "bumper", "bonnet", "dash-cam", "head-cam", "chase_close_reverse", "chase_far_reverse",
                             "bumper_reverse", "bonnet_reverse", "dash-cam_reverse", "head-cam_reverse", "head-cam-left", "head-cam-right"}) {
        const int index = strcmp(name, "head-cam") == 0 ? cockpit : stockViewLookup(manager, name);
        if (index >= 0 && index < 32) driving |= 1u << index;
    }
    AutosportSetDrivingViews(driving);
    {
        char label[48]{};
        __try { strncpy_s(label, requested ? requested : "(none)", _TRUNCATE); }
        __except (EXCEPTION_EXECUTE_HANDLER) { strcpy_s(label, "(unreadable)"); }
        static LONG logged;
        if (InterlockedIncrement(&logged) <= 50)
            AutosportLog("Race start view: %s requested, head-cam %d, driving views 0x%X, car %s, frame=%llu", label, cockpit, driving, car[0] ? car : "?", frame);
    }
    if (AutosportStartInCockpit() && AutosportUseHeadset() && AutosportPracticeSession()) {
        if (cockpit >= 0) {
            char label[48]{};
            __try { strncpy_s(label, requested ? requested : "(none)", _TRUNCATE); }
            __except (EXCEPTION_EXECUTE_HANDLER) { strcpy_s(label, "(unreadable)"); }
            AutosportLog("Race start camera head-cam (view %d) instead of %s at frame=%llu", cockpit, label, frame);
            return cockpit;
        }
        AutosportLog("Race start camera: this car has no head-cam view; keeping the game's choice");
    }
    return stockViewLookup(manager, requested);
}

// HUD parts. The OSD manager's per-player setup (RVA 149480, __thiscall(manager, player)) reads
// the profile's HUD options: entire_OSD through RVA 2C1250 (call at 14949B), then dial_OSD,
// minimap_OSD, counters_OSD and positions_OSD through the settings lookup RVA 9F0F90
// (__thiscall(container, category, name) returning a setting whose vtable +8 gives its value),
// and sets the manager's part flags from them. With -gasvrhudparts the launcher's choices
// answer those five reads instead; the profile itself is never written, so the game's own HUD
// options are unchanged outside the session. Changing them in the game's pause menu still
// applies until the next race start.
using HudEnabledFn = int (__thiscall*)(void*);
using SettingLookupFn = void* (__thiscall*)(void*, void*, const char*);
HudEnabledFn stockHudEnabled = nullptr;
SettingLookupFn stockSettingLookup = nullptr;
struct ForcedSetting { void* const* vtable; int value; };
int __fastcall forcedSettingValue(const ForcedSetting* self, void*) { return self->value; }
void* forcedSettingTable[4]{};
ForcedSetting forcedOff{forcedSettingTable, 0}, forcedOn{forcedSettingTable, 1};
// The launcher's bit for each of the interned setting names the four lookups pass (GameBuild
// hudNames): dial, minimap, counters, positions_OSD.
constexpr unsigned hudPartBits[] = {2, 4, 8, 16};
int __fastcall hudEnabled(void* settings, void*) {
    AutosportRaceHudSetUp();
    unsigned mask;
    if (!AutosportHudParts(mask)) return stockHudEnabled(settings);
    static LONG logged;
    if (InterlockedIncrement(&logged) <= 20) AutosportLog("HUD parts from the launcher: entire HUD %s, mask=%u, frame=%llu", mask & 1 ? "on" : "off", mask, frame);
    return mask & 1;
}
void* __fastcall hudPartSetting(void* container, void*, void* category, const char* name) {
    unsigned mask;
    if (AutosportHudParts(mask))
        for (int i = 0; i < 4; ++i)
            if (name == reinterpret_cast<const char*>(gameImage + AutosportGameBuild()->hudNames[i])) return mask & hudPartBits[i] ? &forcedOn : &forcedOff;
    return stockSettingLookup(container, category, name);
}

// In-race pause. The pause state's entry (around RVA 255E8B: it plays hud_pause_on) sets byte
// +0x1301 of a game service, [[state+0xC]+4][*RVA E5749C], and then calls RVA 247C60
// (__thiscall(state), no stack arguments; this is its only caller). The pause exit clears the
// byte (RVA 26AD11). The bridge records the service here; each native frame reads the byte.
using PauseEntryFn = int (__thiscall*)(void*);
PauseEntryFn stockPauseEntry = nullptr;
int __fastcall pauseEntered(void* state, void*) {
    __try {
        const BYTE* context = *reinterpret_cast<BYTE* const*>(static_cast<BYTE*>(state) + 0xC);
        BYTE* const* services = *reinterpret_cast<BYTE* const* const*>(context + 4);
        const unsigned index = *reinterpret_cast<const unsigned*>(gameImage + AutosportGameBuild()->pauseService);
        AutosportSetPauseState(services[index]);
        AutosportLog("Race pause entered at frame=%llu flag=%u", frame, unsigned(services[index][0x1301]));
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        AutosportLog("Race pause entered at frame=%llu; its pause flag was not readable", frame);
    }
    return stockPauseEntry(state);
}

template<class F> Site site(UINT call, UINT target, F callback, UINT resume = 0) {
    return {call, target, reinterpret_cast<void (__cdecl*)()>(callback), resume};
}
} // namespace

bool AutosportInstallNativeOvr(bool desktop) noexcept {
    auto* base = reinterpret_cast<BYTE*>(GetModuleHandleW(nullptr));
    const GameBuild* build = AutosportGameBuild();
    if (!base || !build) return false;
    AutosportLog("Game build: %s%s", build->name, desktop ? ", desktop session" : "");
    // All HMD-dependent game->SDK calls, plus SDK initialization and shutdown (game_build.h).
    // The game retains its shared perspective and ortho projections. Only the named OSD
    // camera temporarily receives the seated projection during its stereo draw.
    const BYTE drawFrame[] = {0x53,0x8b,0xdc,0x83,0xec,0x08,0x83,0xe4,0xf0,0x83,0xc4,0x04,0x55,0x8b,0x6b,0x04};
    const BYTE osdCaller[] = {0x8b,0x86,0x64,0x01,0x00,0x00,0x8b,0x88,0x98,0x00,0x00,0x00,
        0x8b,0x90,0x94,0x00,0x00,0x00,0x8b,0x86,0xbc,0x00,0x00,0x00,0x6a,0x10,
        0x6a,0x00,0x51,0x52,0x50,0xe8};
    UINT osdDelta;
    std::memcpy(&osdDelta, base + build->osdCaller + sizeof(osdCaller), sizeof(osdDelta));
    if (std::memcmp(base + build->drawFrontend, drawFrame, sizeof(drawFrame)) ||
        std::memcmp(base + build->osdCaller, osdCaller, sizeof(osdCaller)) ||
        build->osdCaller + sizeof(osdCaller) + 4 != build->osdLayoutReturn || build->osdLayoutReturn + osdDelta != build->drawFrontend) return false;
    // In NativeSite order.
    void (__cdecl* const replacements[SiteCount])() = {
        reinterpret_cast<void (__cdecl*)()>(prepareGameExit),
        reinterpret_cast<void (__cdecl*)()>(finishBenchmark),
        reinterpret_cast<void (__cdecl*)()>(finishBenchmark),
        reinterpret_cast<void (__cdecl*)()>(AutosportDrawFrontendOverlay),
        reinterpret_cast<void (__cdecl*)()>(AutosportDrawFrontendOverlay),
        reinterpret_cast<void (__cdecl*)()>(AutosportDrawFrontendOverlay),
        reinterpret_cast<void (__cdecl*)()>(AutosportSlateVisibility),
        reinterpret_cast<void (__cdecl*)()>(AutosportSlateVisibility),
        reinterpret_cast<void (__cdecl*)()>(AutosportLoadingEnteredThunk),
        reinterpret_cast<void (__cdecl*)()>(AutosportLoadingExitedThunk),
        reinterpret_cast<void (__cdecl*)()>(endFrame),
        reinterpret_cast<void (__cdecl*)()>(beginFrame),
        reinterpret_cast<void (__cdecl*)()>(destroyHmd),
        reinterpret_cast<void (__cdecl*)()>(shutdownLegacySdk),
        reinterpret_cast<void (__cdecl*)()>(initialize),
        reinterpret_cast<void (__cdecl*)()>(createHmd),
        reinterpret_cast<void (__cdecl*)()>(attachWindow),
        reinterpret_cast<void (__cdecl*)()>(dismissHealthWarning),
        reinterpret_cast<void (__cdecl*)()>(textureSize),
        reinterpret_cast<void (__cdecl*)()>(eyePose),
        reinterpret_cast<void (__cdecl*)()>(recenterTracking),
        reinterpret_cast<void (__cdecl*)()>(configureRenderer),
        reinterpret_cast<void (__cdecl*)()>(setCaps),
        reinterpret_cast<void (__cdecl*)()>(configureTracking),
        reinterpret_cast<void (__cdecl*)()>(selectProjectionEye),
        reinterpret_cast<void (__cdecl*)()>(hudOrtho),
        reinterpret_cast<void (__cdecl*)()>(uiCameraCall),
        reinterpret_cast<void (__cdecl*)()>(raceStartView),
        reinterpret_cast<void (__cdecl*)()>(hudEnabled),
        reinterpret_cast<void (__cdecl*)()>(hudPartSetting),
        reinterpret_cast<void (__cdecl*)()>(hudPartSetting),
        reinterpret_cast<void (__cdecl*)()>(hudPartSetting),
        reinterpret_cast<void (__cdecl*)()>(hudPartSetting),
        reinterpret_cast<void (__cdecl*)()>(pauseEntered),
        reinterpret_cast<void (__cdecl*)()>(AutosportOpponentLodApply),
        reinterpret_cast<void (__cdecl*)()>(AutosportShadowFit)};
    Site sites[SiteCount];
    for (unsigned i = 0; i < SiteCount; ++i)
        sites[i] = {build->sites[i].call, build->sites[i].target, replacements[i],
                    i == SiteBenchmarkEnd ? build->benchmarkEndResume : i == SiteBenchmarkResults ? build->benchmarkResultsResume : 0};
    // Original worker return: clear both active flags, pop EBX (only on the
    // results path), then the common pop ESI / pop EBP / ret 4.
    const BYTE workerReturn[] = {0xc6,0x86,0x8a,0,0,0,0,0xc6,0x86,0x94,0,0,0,0,0x5b,0x5e,0x5d,0xc2,4,0};
    if (std::memcmp(base + build->benchmarkResultsResume, workerReturn, sizeof(workerReturn))) return false;
    // The benchmark worker's terminal ExitProcess (benchmark end, and in-game Quit in a launcher
    // Practice / Race, which runs on -benchmarkAttract) becomes a window close, so the game's own
    // teardown releases the OpenXR session. Normal play never reaches it.
    // A desktop session needs no window close for that: no OpenXR session is open.
    const bool benchmarkExit = !desktop && (!AutosportRegularPlay() || AutosportPracticeSession());
    bool used[SiteCount];
    for (unsigned i = 0; i < SiteCount; ++i)
        used[i] = desktop ? i == SiteLoadingEntered || i == SiteLoadingExited : !sites[i].resume || benchmarkExit;
    for (unsigned i = 0; i < SiteCount; ++i) {
        if (!used[i]) continue;
        const Site& s = sites[i];
        UINT delta;
        std::memcpy(&delta, base + s.call + 1, sizeof(delta));
        if (base[s.call] != 0xE8 || s.call + 5 + delta != s.target) return false;
        if (s.resume) {
            UINT slot;
            std::memcpy(&slot, base + s.call + 9, sizeof(slot));
            if (std::memcmp(base + s.call + 5, "\x6a\x00\xff\x15", 4) ||
                slot != reinterpret_cast<UINT>(base + build->exitProcessSlot)) return false;
        }
    }
    // Launcher Practice / Race (desktop or headset) run on -benchmarkAttract, so the game sets its
    // frontend data benchmark_mode_enabled, and its pause menu (states.bin ScreenPauseMainMenu)
    // then hides Continue and Options and ignores Back / Esc: the player could not return to the
    // race. Those sessions store 0 there instead. The benchmark worker reads its own state
    // (RVA F399B8 +0x84), not this value, so session results and Quit are unchanged.
    const bool resumable = AutosportPracticeSession();
    if (resumable)
        for (UINT at : build->benchmarkModeOn)
            if (base[at] != 0xC6 || base[at + 1] != 0x45 || base[at + 3] != 1) return false;
    UINT patched[SiteCount + 2];
    size_t patchedCount = 0;
    for (unsigned site = 0; site < SiteCount; ++site)
        if (used[site]) patched[patchedCount++] = sites[site].call;
    if (resumable)
        for (UINT at : build->benchmarkModeOn) patched[patchedCount++] = at;
    struct Page { BYTE* address; DWORD original; };
    Page pages[SiteCount + 2]{};
    size_t count = 0;
    for (size_t index = 0; index < patchedCount; ++index) {
        // Each verified instruction lies wholly inside a single 4 KiB page.
        auto* page = base + (patched[index] & ~UINT(0xfff));
        bool seen = false;
        for (size_t i = 0; i < count; ++i) seen = seen || pages[i].address == page;
        if (seen) continue;
        DWORD original;
        if (!VirtualProtect(page, 4096, PAGE_EXECUTE_READWRITE, &original)) {
            for (size_t i = 0; i < count; ++i) {
                DWORD old;
                VirtualProtect(pages[i].address, 4096, pages[i].original, &old);
            }
            return false;
        }
        pages[count++] = {page, original};
    }
    stockEyeDesc = reinterpret_cast<NativeEyeDesc>(base + build->eyeDesc);
    AutosportConfigureShadowProbe(base);
    AutosportConfigureRacePause(base);
    stockOrtho = reinterpret_cast<NativeOrtho>(base + build->hudOrtho);
    stockCameraUpdate = reinterpret_cast<NativeCameraUpdate>(base + build->cameraUpdate);
    AutosportBindLoadingOverlay(base);
    gameImage = base;
    osdLayoutReturn = base + build->osdLayoutReturn;
    stockViewLookup = reinterpret_cast<ViewLookupFn>(base + build->viewLookup);
    stockHudEnabled = reinterpret_cast<HudEnabledFn>(base + build->hudEnabled);
    stockSettingLookup = reinterpret_cast<SettingLookupFn>(base + build->settingLookup);
    forcedSettingTable[2] = reinterpret_cast<void*>(&forcedSettingValue);
    stockPauseEntry = reinterpret_cast<PauseEntryFn>(base + build->pauseEntry);
    for (unsigned i = 0; i < SiteCount; ++i) {
        if (!used[i]) continue;
        const Site& s = sites[i];
        UINT delta = reinterpret_cast<UINT>(s.replacement) - reinterpret_cast<UINT>(base + s.call + 5);
        std::memcpy(base + s.call + 1, &delta, sizeof(delta));
        if (s.resume) {
            BYTE* tail = base + s.call + 5;
            tail[0] = 0xe9;
            UINT jump = s.resume - (s.call + 10);
            std::memcpy(tail + 1, &jump, sizeof(jump));
            std::memset(tail + 5, 0x90, 3);
        }
    }
    if (resumable) {
        for (UINT at : build->benchmarkModeOn) base[at + 3] = 0;
        AutosportLog("Practice / Race: benchmark_mode_enabled kept off, so the pause menu offers Continue");
    }
    bool ok = true;
    for (size_t i = 0; i < count; ++i) {
        DWORD old;
        if (!VirtualProtect(pages[i].address, 4096, pages[i].original, &old)) ok = false;
        if (!FlushInstructionCache(GetCurrentProcess(), pages[i].address, 4096)) ok = false;
    }
    return ok;
}

uint64_t AutosportNativeFrame() { return frame; }
void AutosportHeadOrientation(float (&q)[4]) {
    const auto& r = poses[0].q;
    q[0] = r.x; q[1] = r.y; q[2] = r.z; q[3] = r.w;
}
bool AutosportHeadView(float (&q)[4], float (&position)[3], float (&tangents)[4]) {
    // The game fits its shadows while it updates, before the frame's BeginFrame: this frame's views
    // if they are applied already, else the previous frame's.
    if (!descriptors || !viewsFrame || frame - viewsFrame > 1) return false;
    // Both eyes' orientations averaged (they differ only on canted displays), as the recenter does.
    const Rotation& a = poses[0].q; const Rotation& b = poses[1].q;
    const float sign = a.x*b.x + a.y*b.y + a.z*b.z + a.w*b.w < 0 ? -1.f : 1.f;
    Rotation mid{a.x + sign*b.x, a.y + sign*b.y, a.z + sign*b.z, a.w + sign*b.w};
    const float length = std::sqrt(mid.x*mid.x + mid.y*mid.y + mid.z*mid.z + mid.w*mid.w);
    if (!(length > 1e-6f)) return false;
    mid = {mid.x/length, mid.y/length, mid.z/length, mid.w/length};
    // Every corner of each eye's frustum, seen from the averaged orientation: the field of view
    // both eyes cover, as tangents up, down, left and right of its axis.
    float up = 0, down = 0, left = 0, right = 0;
    for (int eye = 0; eye != 2; ++eye) {
        const Fov& fov = descriptors[eye].fov;
        const Rotation relative = multiply(conjugate(mid), poses[eye].q);
        for (float x : {-fov.left, fov.right})
            for (float y : {-fov.down, fov.up}) {
                const Vec corner = rotate(relative, {x, y, -1});
                if (!(corner.z < -1e-3f)) return false;
                const float tx = corner.x / -corner.z, ty = corner.y / -corner.z;
                right = (std::max)(right, tx); left = (std::max)(left, -tx);
                up = (std::max)(up, ty); down = (std::max)(down, -ty);
            }
    }
    if (!(up + down > 0 && left + right > 0)) return false;
    Vec at = poses[0].position;
    float seat[3];
    if (AutosportSeatOffset(seat)) { at.x += seat[0]; at.y += seat[1]; at.z -= seat[2]; }
    q[0] = mid.x; q[1] = mid.y; q[2] = mid.z; q[3] = mid.w;
    position[0] = at.x; position[1] = at.y; position[2] = at.z;
    tangents[0] = up; tangents[1] = down; tangents[2] = left; tangents[3] = right;
    return true;
}
