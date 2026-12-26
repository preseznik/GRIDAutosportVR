#pragma once
#include <d3d11.h>
#include <cstdint>

// The game's D3D11CreateDevice (gasxr.dll's export; d3d11_proxy.cpp forwards the game's calls to it in
// the 2014 build's d3d11.dll), and the system's.
extern "C" HRESULT WINAPI AutosportCreateDevice(IDXGIAdapter* adapter, D3D_DRIVER_TYPE type, HMODULE software,
        UINT flags, const D3D_FEATURE_LEVEL* levels, UINT count, UINT sdk, ID3D11Device** device,
        D3D_FEATURE_LEVEL* achieved, ID3D11DeviceContext** context);
HRESULT AutosportSystemCreateDevice(IDXGIAdapter* adapter, D3D_DRIVER_TYPE type, HMODULE software, UINT flags, const D3D_FEATURE_LEVEL* levels,
        UINT count, UINT sdk, ID3D11Device** device, D3D_FEATURE_LEVEL* achieved, ID3D11DeviceContext** context);

bool AutosportUseHeadset();
bool AutosportRegularPlay();
bool AutosportStartInCockpit();
bool AutosportPracticeSession();
void AutosportSetVehicleViews(const void* manager);
void AutosportSampleVehicleCamera();
void AutosportSetPauseState(const void* state);
bool AutosportPreRaceIntro3D();
bool AutosportPauseMenuShown();
// One of the game's replays is on screen (game_device.cpp Replay): in stereo from every camera.
bool AutosportReplayShown();
bool AutosportLoadingScreen();
// The 2D menus and overlays of a race scene (paddock, tuning, results, replay controls) may be drawn.
bool AutosportRaceMenus();
bool AutosportRaceScene();
// Headset play with the car camera live in a race: not the menus, an intro shot or the pause menu.
bool AutosportCarCameraLive();
// The game executable's loaded base.
const BYTE* AutosportGameImage();
// Replaces one import of the game executable; the original stays callable through *original.
bool AutosportHookGameImport(const char* dll, const char* function, void* replacement, void** original);
// The same for an import by ordinal (xinput1_3, ws2_32).
bool AutosportHookGameImportOrdinal(const char* dll, WORD ordinal, void* replacement, void** original);
// Controller rumble (rumble.cpp): -gasvrrumble strength, -gasvrrumblefx engine and braking rumble, and the log.
void AutosportConfigureRumble(const wchar_t* commandLine);
// Seat adjustment (seat.cpp): the head-cam view of this race, the cockpit check, offsets and panel.
void AutosportSetHeadCam(int index);
void AutosportSetDrivingViews(unsigned mask);
void AutosportRaceHudSetUp();
bool AutosportCockpitView();
void AutosportSeatConfigure(const wchar_t* sessionFolder);
void AutosportSeatCar(const char* id);
bool AutosportSeatOffset(float (&metres)[3]);
bool AutosportSeatBlocksKey(UINT vk);
bool AutosportSeatKey(UINT vk, bool down, bool repeat);
// The seat panel (SeatPanelState, AutosportSeatPanel, AutosportPaintSeatPanel) follows HudPlacement.
// Replaces the LOD selector's apply call (RVA 5FE647): nearby opponents keep their best model in VR.
void __fastcall AutosportOpponentLodApply(void* manager, void*);
bool AutosportHudFollowsView();
bool AutosportHudParts(unsigned& mask);
float AutosportHudDistance();
// The seated HUD's placement (launcher Graphics -> VR HUD, the seat panel's HUD page): its distance,
// its apparent size and its offset right / up of straight ahead, from the seat. Live: the seat panel
// changes it while the race runs.
struct HudPlacement {
    int distance, size, right, up; // centimetres, percent, centimetres, centimetres
    static constexpr int MinDistance = 15, MaxDistance = 2000, MinSize = 10, MaxSize = 200;
    static constexpr int MaxRight = 100, MinUp = -100, MaxUp = 60;
    bool Valid() const {
        return distance >= MinDistance && distance <= MaxDistance && size >= MinSize && size <= MaxSize &&
               right >= -MaxRight && right <= MaxRight && up >= MinUp && up <= MaxUp;
    }
};
HudPlacement AutosportHudPlacement();
bool AutosportSetHudPlacement(const HudPlacement& placement);
// The seat / HUD panel's actions (seat.cpp), in the order of -gasvrseatkeys (the first ten: the
// keyboard's own; save, cancel and reset are Enter, Esc and Backspace there) and -gasvrpanelpad.
enum PanelAction { PanelOpen, PanelUp, PanelDown, PanelBack, PanelForward, PanelLeft, PanelRight, PanelSmaller,
                   PanelLarger, PanelPage, PanelSave, PanelCancel, PanelReset, PanelActionCount };
constexpr int PanelKeyCount = 10;
// The race paused while the seat panel is open (race_pause.cpp): the panel opening or closing (seat.cpp),
// taken at BeginFrame on the game's thread; the game's services table, recorded as StateLoading exits.
void AutosportConfigureRacePause(const BYTE* image);
void AutosportPanelPause(bool open);
void AutosportTakePanelPause();
void AutosportRecordGameServices(const void* state);
// Each frame (xr_bridge): the controllers' and the wheel's panel actions.
void AutosportSeatPoll();
// While the panel is open (and until its controller buttons are released) the game sees no controller.
bool AutosportSeatWithholdsPad();
// Controller USER's buttons as the bridge reads them (XINPUT_GAMEPAD wButtons, 0x10000 left trigger,
// 0x20000 right trigger), unaffected by what the game is shown; false when it is not connected.
bool AutosportPadState(unsigned long user, unsigned long& state);
// The seat panel while it is open: car name, millimetres, Shift held (sideways), the keyboard keys and
// controller masks per action, a controller seen, wheel buttons watched, a version that changes
// whenever any of it does, and its HUD page (shown, available with the fixed HUD, the live placement).
struct SeatPanelState { wchar_t name[96]; int right, up, forward; bool sideways; UINT keys[PanelKeyCount];
                        unsigned long pad[PanelActionCount]; bool padSeen, wheel; unsigned version;
                        bool hudPage, hudFixed; HudPlacement hud; };
bool AutosportSeatPanel(SeatPanelState& state);
// Paints the seat panel (GRID2VR's layout, or its HUD page) into premultiplied BGRA pixels (seat_panel.cpp).
bool AutosportPaintSeatPanel(const SeatPanelState& state, BYTE* pixels, UINT width, UINT height);
bool AutosportDiagnosticLogging();
bool AutosportPerformanceDisplay();
bool AutosportClassicColor();
// Texture filtering (texture_filtering.cpp): sampler logging and the 16x anisotropic override.
void AutosportConfigureTextureFiltering(ID3D11Device* device);
// Shadow acne (shadow_bias.cpp): rasterizer state logging and the -gasvrshadowbias depth bias scale.
void AutosportConfigureShadowBias(ID3D11Device* device);
// Test only: -gasvrshadowcb=N logs the shadow mask draws' constants (shadow_constants.cpp).
void AutosportConfigureShadowConstants(ID3D11Device* device);
// VR scene depth in 32-bit float instead of the game's 16 bits (depth_precision.cpp).
void AutosportConfigureDepthPrecision(ID3D11Device* device);
// Shadow cascades (shadow_probe.cpp): the fit call (RVA 28B7E4 -> 284BF0) and its research probe.
void __fastcall AutosportShadowFit(void* self, void* edx, void* a0, void* a1, void* a2, void* a3, void* camera);
void AutosportConfigureShadowProbe(const BYTE* image);
// The native frame serial and the head orientation (x, y, z, w) given to the game (native_ovr.cpp).
uint64_t AutosportNativeFrame();
void AutosportHeadOrientation(float (&q)[4]);
// The view the game renders in this headset frame, relative to its camera (x right, y up, -z forward;
// metres, the seat offset included): the eyes' averaged orientation and position, and the tangents
// up, down, left and right of the field of view both eyes cover about it, from this native frame or the
// one before (the game fits its shadows before BeginFrame). false without recent headset views.
bool AutosportHeadView(float (&q)[4], float (&position)[3], float (&tangents)[4]);
float AutosportScreenDistance();
// The seated screen's width in metres at any distance; 16:9 pictures use all of it (xr_bridge submit).
constexpr float AutosportScreenWidth = 2.4f;
bool AutosportKeepActive();
bool AutosportRecenterShortcut(unsigned& key, unsigned& modifiers);
// Flat screen toggle (the launcher's Controls -> VR -> Flat screen): -gasvrflatkey=VK -gasvrflatmods=MASK,
// false without a key; flat.request from its controller / wheel button. A press switches the race between
// stereo and the seated screen, for the rest of the session or until the next press.
bool AutosportFlatScreenShortcut(unsigned& key, unsigned& modifiers);
bool AutosportTakeDeviceFlatScreen();
void AutosportToggleFlatScreen(const char* source);
bool AutosportFlatScreenToggled();
bool AutosportKeepHorizonLevel();
bool AutosportEyeSizeRequest(unsigned& width, unsigned& height);
// VR field of view (-gasvrfov=X,Y, the launcher's Graphics -> VR rendering -> Field of view): each
// stereo eye keeps x of its width and y of its height (0.1-1, in tangent space). false: the full view.
bool AutosportFieldOfView(float& x, float& y);
bool AutosportUiComparison();
bool AutosportCompareSlate();
const char* AutosportTransitionSample();
bool AutosportFlatScreen();
// A career discipline / DLC championship intro video state is active (seated screen from the back buffer).
bool AutosportIntroVideo();
// A video opened over a loaded race scene (the career start's rush01.bk2) is playing.
bool AutosportSceneVideo();
bool AutosportStartupFromBackBuffer();
void __fastcall AutosportLoadingEntered(void* dispatcher, void*, const void* event);
void __fastcall AutosportLoadingExited(void* dispatcher, void*, const void* event);
// Practice / Race device claim (device_claim.cpp): -gasvrdevice=FAMILY[,FAMILY...].
bool AutosportTakeDeviceRecenter();
// Cockpit texture observe / replace (cockpit_textures.cpp): -gasvrcockpittextures=observe|replace.
struct ID3D11Device;
void AutosportConfigureCockpitTextures(ID3D11Device* device, const wchar_t* sessionFolder, const wchar_t* gameFolder);
// Test only: -gasvrcockpitprobe=N[,SCALE,SHIFT] logs the cockpit's lighting shaders and values (cockpit_light_probe.cpp).
void AutosportConfigureCockpitLightProbe(ID3D11Device* device, const wchar_t* sessionFolder);
// Test only: the reflection cube maps' faces over time (cube_probe.cpp).
void AutosportConfigureCubeProbe(ID3D11Device* device, const wchar_t* sessionFolder);
void AutosportCubeProbeFrame(ID3D11Device* device, ID3D11DeviceContext* context);
// Cockpit light (cockpit_light.cpp): -gasvrnightcockpit=1 at night, =2 by day as well.
void AutosportConfigureCockpitLight(ID3D11Device* device);
// After every Present of the game's swap chain, on its thread: overlays drawing in it reset the hooks.
void AutosportKeepCockpitLight(ID3D11DeviceContext* context);
// Launcher force feedback (force_feedback.cpp): -gasvrffb=STRENGTH,WEIGHT,VIBRATION, from DllMain.
void AutosportConfigureForceFeedback(const BYTE* image, const wchar_t* commandLine);
// Practice / Race: the player's car gets the difficulty settings, -gasvrdifficulty's to start with (difficulty.cpp).
void AutosportConfigureDifficulty(const BYTE* image, const wchar_t* commandLine);
// Cockpit steering wheel (wheel_rotation.cpp): -gasvrwheelrotation=DEGREES [-gasvrwheeldriver=hide], from DllMain.
void AutosportConfigureWheelRotation(const BYTE* image, const wchar_t* commandLine);
// Career profiles (profile_storage.cpp): the game's Steam Cloud saves in the profile's folder when the
// session folder asks for it. false: a request that cannot be honoured; the game must not run.
bool AutosportAttachProfileStorage(const BYTE* image, const wchar_t* sessionFolder);
void AutosportConfigureDeviceClaim(const BYTE* image, const wchar_t* commandLine, bool practice);
extern "C" void AutosportLoadingExitedThunk();
extern "C" void AutosportLoadingEnteredThunk();
bool AutosportCaptureRequested();
void AutosportCaptureCompleted();
const wchar_t* AutosportRunDirectory();
void AutosportLog(const char* format, ...);
