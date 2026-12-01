// Per-car seat adjustment in the cockpit view (GRID2VR's Controls -> Seat and in-game Tab panel),
// and the HUD's placement on the same panel's HUD page.
//
// Offsets are millimetres right / up / forward of the game's own head-cam position, one line per
// car in <data>\seat-adjustments.txt ("car right up forward"; <data> is the launcher's data folder,
// two levels above the session folder). The launcher edits the same file under Controls -> Seat and
// writes the car names the panel shows to <data>\car-names.txt ("car<TAB>name").
// The car is the one whose head-cam the race start selected (native_ovr raceStartView); the offset
// is added to the head pose only while that head-cam is the live view (AutosportCockpitView).
//
// The panel (an OpenXR quad drawn by xr_bridge, GRID2VR's layout) is worked by PanelAction: open,
// up, down, back, forward, left, right, smaller, larger, page, save, cancel, reset. Three inputs work
// at once, each set in the launcher (Controls -> Seat -> Panel controls):
//  - keyboard: -gasvrseatkeys=OPEN,UP,DOWN,BACK,FORWARD[,LEFT,RIGHT,SMALLER,LARGER,PAGE] (Windows
//    virtual-key codes, 0 for none; default Tab, the arrows, none, none, -, +, H). Shift with back /
//    forward is left / right; Enter saves, Esc cancels and Backspace resets; numpad + / - size.
//  - Xbox controller: -gasvrpanelpad=13 hex masks, one per action (XINPUT_GAMEPAD buttons, 10000 the
//    left trigger, 20000 the right one, 0 none; default left stick click, the D-pad, LB / RB, LT / RT,
//    X, A, B, Y). Read from every controller each frame (AutosportSeatPoll).
//  - wheel: with -gasvrpanelwheel=1 the launcher watches the wheel buttons bound to the actions and
//    writes "SEQUENCE MASK" (the actions held, bit per action) to <session>\panel-wheel.state.
// While the panel is open its keys are withheld from the game (window messages, Raw Input and
// GetAsyncKeyState), and so are the controllers (AutosportSeatWithholdsPad), until their buttons are
// released after it closes. Wheel buttons still reach the game.
//
// Seat page: up / down move the seat up and down, back / forward back and forward, left / right
// sideways, 1 cm a press; reset clears this car. HUD page (page, only with the fixed HUD): up / down
// move the HUD 1 cm, back / forward bring it closer or further (5 cm within 1 m, else 10 cm), left /
// right 1 cm, smaller / larger 5%; the HUD moves as you press. Save (or open again) saves both pages:
// the HUD placement, one for every car, to <data>\hud-placement.txt ("distance size right up": cm,
// percent, cm, cm), which the launcher's Graphics -> VR HUD reads and writes too and which replaces
// the launch's -gasvrhud* values. Held directions and size repeat.
#include <windows.h>
#include <algorithm>
#include <cstdio>
#include <cstring>
#include <cwchar>
#include <map>
#include <mutex>
#include <string>
#include "bridge_api.h"

namespace {
struct Offset { int right, up, forward; }; // millimetres
constexpr int limit = 500, step = 10;
constexpr UINT defaultKeys[PanelKeyCount] = {VK_TAB, VK_UP, VK_DOWN, VK_LEFT, VK_RIGHT, 0, 0, VK_OEM_MINUS, VK_OEM_PLUS, 'H'};
constexpr DWORD defaultPad[PanelActionCount] = {0x0040, 0x0001, 0x0002, 0x0004, 0x0008, 0x0100, 0x0200,
                                                 0x10000, 0x20000, 0x4000, 0x1000, 0x2000, 0x8000};
UINT keys[PanelKeyCount];
DWORD pad[PanelActionCount];
std::mutex lock;
std::map<std::string, Offset> saved;
std::map<std::string, std::wstring> names;
wchar_t file[MAX_PATH], hudFile[MAX_PATH], wheelFile[MAX_PATH];
char car[8];
Offset live{}, before{};
bool open, sideways, hudPage, swallowPad, padSeen;
HudPlacement hudBefore{};
constexpr HudPlacement hudDefault{100, 100, 0, 0};
constexpr int hudSizeStep = 5, hudOffsetStep = 1;
unsigned version = 1;
// Controller and wheel actions held, with when each was pressed or last repeated.
unsigned held;
ULONGLONG heldSince[PanelActionCount];

bool validCar(const char* id) {
    return std::strlen(id) == 3 && std::strspn(id, "abcdefghijklmnopqrstuvwxyz0123456789") == 3;
}
int clamp(int v) { return v < -limit ? -limit : v > limit ? limit : v; }

void load() {
    saved.clear();
    FILE* f = _wfsopen(file, L"rb", _SH_DENYWR);
    if (!f) return;
    char line[128];
    while (fgets(line, sizeof(line), f) && saved.size() < 256) {
        char id[16]{};
        int r = 0, u = 0, fw = 0;
        if (line[0] == '#') continue;
        if (sscanf_s(line, "%15s %d %d %d", id, unsigned(sizeof(id)), &r, &u, &fw) == 4 && validCar(id))
            saved[id] = {clamp(r), clamp(u), clamp(fw)};
    }
    fclose(f);
}

void loadNames(const wchar_t* data) {
    wchar_t path[MAX_PATH];
    swprintf_s(path, L"%s\\car-names.txt", data);
    FILE* f = _wfsopen(path, L"rb", _SH_DENYWR);
    if (!f) return;
    char line[256];
    while (fgets(line, sizeof(line), f) && names.size() < 512) {
        char* tab = std::strchr(line, '\t');
        if (!tab) continue;
        *tab = 0;
        if (!validCar(line)) continue;
        char* name = tab + 1;
        name[std::strcspn(name, "\r\n")] = 0;
        wchar_t wide[96]{};
        if (*name && MultiByteToWideChar(CP_UTF8, 0, name, -1, wide, 95) > 0) names[line] = wide;
    }
    fclose(f);
}

bool store() {
    wchar_t temp[MAX_PATH];
    swprintf_s(temp, L"%s.tmp", file);
    FILE* f = _wfsopen(temp, L"wb", _SH_DENYWR);
    if (!f) return false;
    fputs("# GRID Autosport VR seat adjustments: car right up forward (millimetres)\n", f);
    for (const auto& [id, o] : saved)
        if (o.right || o.up || o.forward) fprintf(f, "%s %d %d %d\n", id.c_str(), o.right, o.up, o.forward);
    const bool ok = fclose(f) == 0;
    return ok && MoveFileExW(temp, file, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
}

void loadHud() {
    FILE* f = _wfsopen(hudFile, L"rb", _SH_DENYWR);
    if (!f) return;
    char line[128];
    while (fgets(line, sizeof(line), f)) {
        if (line[0] == '#') continue;
        HudPlacement hud{};
        if (sscanf_s(line, "%d %d %d %d", &hud.distance, &hud.size, &hud.right, &hud.up) == 4) {
            if (AutosportSetHudPlacement(hud))
                AutosportLog("HUD placement from hud-placement.txt: %d cm, %d%%, right %d cm, up %d cm", hud.distance, hud.size, hud.right, hud.up);
            else AutosportLog("HUD placement in hud-placement.txt is out of range; the launch's values stay");
        }
        break;
    }
    fclose(f);
}

bool storeHud(const HudPlacement& hud) {
    wchar_t temp[MAX_PATH];
    swprintf_s(temp, L"%s.tmp", hudFile);
    FILE* f = _wfsopen(temp, L"wb", _SH_DENYWR);
    if (!f) return false;
    fputs("# GRID Autosport VR HUD placement: distance (cm) size (percent) right (cm) up (cm)\n", f);
    fprintf(f, "%d %d %d %d\n", hud.distance, hud.size, hud.right, hud.up);
    const bool ok = fclose(f) == 0;
    return ok && MoveFileExW(temp, hudFile, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
}

// Moves the live HUD by one press, kept within its limits. Distance moves 5 cm within 1 m, else 10 cm.
void stepHud(int distance, int size, int right, int up) {
    HudPlacement hud = AutosportHudPlacement();
    if (distance > 0) distance = hud.distance < 100 ? 5 : 10;
    else if (distance < 0) distance = hud.distance <= 100 ? -5 : -10;
    hud.distance = (std::min)((std::max)(hud.distance + distance, HudPlacement::MinDistance), HudPlacement::MaxDistance);
    hud.size = (std::min)((std::max)(hud.size + size, HudPlacement::MinSize), HudPlacement::MaxSize);
    hud.right = (std::min)((std::max)(hud.right + right, -HudPlacement::MaxRight), HudPlacement::MaxRight);
    hud.up = (std::min)((std::max)(hud.up + up, HudPlacement::MinUp), HudPlacement::MaxUp);
    AutosportSetHudPlacement(hud);
}

bool repeats(int action) {
    return action == PanelUp || action == PanelDown || action == PanelBack || action == PanelForward ||
           action == PanelLeft || action == PanelRight || action == PanelSmaller || action == PanelLarger;
}

// One panel action (the caller holds the lock). False when it did nothing (a closed panel's keys).
bool act(int action, bool repeat) {
    if (!open) {
        if (action != PanelOpen || repeat || !car[0] || !AutosportCockpitView()) return false;
        open = true; before = live; hudBefore = AutosportHudPlacement(); hudPage = false; ++version;
        AutosportLog("Seat panel opened for %s", car);
        AutosportPanelPause(true);
        return true;
    }
    switch (action) {
    case PanelPage:
        if (!repeat && (hudPage || !AutosportHudFollowsView())) hudPage = !hudPage;
        break;
    case PanelCancel:
        if (repeat) return true;
        live = before; open = false;
        AutosportSetHudPlacement(hudBefore);
        AutosportLog("Seat panel cancelled for %s", car);
        break;
    case PanelOpen: case PanelSave: {
        if (repeat) return true;
        saved[car] = live; open = false;
        const bool ok = *file && store();
        AutosportLog("Seat %s saved%s: right %d mm, up %d mm, forward %d mm", car, ok ? "" : " (file not written)",
                     live.right, live.up, live.forward);
        const HudPlacement hud = AutosportHudPlacement();
        if (std::memcmp(&hud, &hudBefore, sizeof(hud))) {
            const bool hudOk = *hudFile && storeHud(hud);
            AutosportLog("HUD placement saved%s: %d cm, %d%%, right %d cm, up %d cm", hudOk ? "" : " (file not written)",
                         hud.distance, hud.size, hud.right, hud.up);
        }
        break;
    }
    default:
        if (hudPage) {
            switch (action) {
            case PanelUp: stepHud(0, 0, 0, hudOffsetStep); break;
            case PanelDown: stepHud(0, 0, 0, -hudOffsetStep); break;
            case PanelBack: stepHud(-1, 0, 0, 0); break;
            case PanelForward: stepHud(1, 0, 0, 0); break;
            case PanelLeft: stepHud(0, 0, -hudOffsetStep, 0); break;
            case PanelRight: stepHud(0, 0, hudOffsetStep, 0); break;
            case PanelSmaller: stepHud(0, -hudSizeStep, 0, 0); break;
            case PanelLarger: stepHud(0, hudSizeStep, 0, 0); break;
            case PanelReset: if (!repeat) AutosportSetHudPlacement(hudDefault); break;
            default: return true;
            }
        } else {
            switch (action) {
            case PanelUp: live.up = clamp(live.up + step); break;
            case PanelDown: live.up = clamp(live.up - step); break;
            case PanelBack: live.forward = clamp(live.forward - step); break;
            case PanelForward: live.forward = clamp(live.forward + step); break;
            case PanelLeft: live.right = clamp(live.right - step); break;
            case PanelRight: live.right = clamp(live.right + step); break;
            case PanelReset: if (!repeat) live = {}; break;
            default: return true;
            }
        }
    }
    if (!open) AutosportPanelPause(false);
    if (!open && held) swallowPad = true; // Controller buttons held at closing stay away from the game.
    ++version;
    return true;
}

bool shiftHeld() { return (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0; }

// The keyboard action for a key, or -1. Shift turns back / forward into left / right.
int keyAction(UINT vk, bool shift) {
    if (vk == VK_RETURN) return PanelSave;
    if (vk == VK_ESCAPE) return PanelCancel;
    if (vk == VK_BACK) return PanelReset;
    if (vk == VK_ADD) return PanelLarger;
    if (vk == VK_SUBTRACT) return PanelSmaller;
    for (int i = 0; i < PanelKeyCount; ++i) {
        if (!keys[i] || vk != keys[i]) continue;
        if (shift && i == PanelBack) return PanelLeft;
        if (shift && i == PanelForward) return PanelRight;
        return i;
    }
    return -1;
}

bool blocked(UINT vk) {
    if (keyAction(vk, false) >= 0) return true;
    return vk == VK_SHIFT || vk == VK_LSHIFT || vk == VK_RSHIFT;
}

bool validKey(unsigned vk) {
    return vk >= 1 && vk <= 254 && vk != VK_RETURN && vk != VK_ESCAPE && vk != VK_BACK && vk != VK_SHIFT &&
           vk != VK_CONTROL && vk != VK_MENU && vk != VK_LSHIFT && vk != VK_RSHIFT;
}

void parseKeys() {
    std::copy(std::begin(defaultKeys), std::end(defaultKeys), keys);
    const wchar_t* arg = wcsstr(GetCommandLineW(), L" -gasvrseatkeys=");
    if (!arg) return;
    unsigned v[PanelKeyCount]{};
    const int n = swscanf_s(arg, L" -gasvrseatkeys=%u,%u,%u,%u,%u,%u,%u,%u,%u,%u", &v[0], &v[1], &v[2], &v[3], &v[4],
                            &v[5], &v[6], &v[7], &v[8], &v[9]);
    if (n != 5 && n != PanelKeyCount) return;
    for (int i = 0; i < n; ++i) {
        if (v[i] == 0 && i >= 5) continue; // Only the first five are always bound.
        if (!validKey(v[i])) return;
        for (int j = 0; j < i; ++j) if (v[j] && v[i] == v[j]) return;
    }
    for (int i = 0; i < n; ++i) keys[i] = v[i];
}

void parsePad() {
    std::copy(std::begin(defaultPad), std::end(defaultPad), pad);
    const wchar_t* arg = wcsstr(GetCommandLineW(), L" -gasvrpanelpad=");
    if (!arg) return;
    DWORD v[PanelActionCount]{};
    arg += wcslen(L" -gasvrpanelpad=");
    for (int i = 0; i < PanelActionCount; ++i) {
        wchar_t* end = nullptr;
        v[i] = wcstoul(arg, &end, 16);
        if (end == arg || v[i] > 0x3ffff || (i + 1 < PanelActionCount && *end != L',')) return;
        arg = end + 1;
    }
    std::copy(std::begin(v), std::end(v), pad);
}

// The actions the controllers hold now (bridge_api: AutosportPadState reads them for the bridge).
unsigned padActions() {
    unsigned actions = 0;
    for (DWORD user = 0; user < 4; ++user) {
        DWORD state = 0;
        if (!AutosportPadState(user, state)) continue;
        padSeen = true;
        for (int i = 0; i < PanelActionCount; ++i) if (pad[i] && (state & pad[i]) == pad[i]) actions |= 1u << i;
    }
    return actions;
}

// The wheel actions the launcher reports held, read at most every 20 ms.
unsigned wheelActions() {
    static ULONGLONG checked;
    static unsigned actions;
    if (!*wheelFile) return 0;
    const ULONGLONG now = GetTickCount64();
    if (now - checked < 20) return actions;
    checked = now;
    HANDLE f = CreateFileW(wheelFile, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING, 0, nullptr);
    if (f == INVALID_HANDLE_VALUE) return actions = 0;
    char text[48]{};
    DWORD read = 0;
    ReadFile(f, text, sizeof(text) - 1, &read, nullptr);
    CloseHandle(f);
    unsigned sequence = 0, mask = 0;
    if (sscanf_s(text, "%u %u", &sequence, &mask) == 2) actions = mask & ((1u << PanelActionCount) - 1);
    return actions;
}

using RawDataFn = UINT (WINAPI*)(HRAWINPUT, UINT, LPVOID, PUINT, UINT);
using AsyncKeyFn = SHORT (WINAPI*)(int);
RawDataFn stockRawData;
AsyncKeyFn stockAsyncKey;
UINT WINAPI filteredRawData(HRAWINPUT input, UINT command, LPVOID data, PUINT size, UINT headerSize) {
    const UINT result = stockRawData(input, command, data, size, headerSize);
    if (result == UINT(-1) || command != RID_INPUT || !data || headerSize != sizeof(RAWINPUTHEADER) ||
        result < sizeof(RAWINPUTHEADER) + sizeof(RAWKEYBOARD)) return result;
    auto* raw = static_cast<RAWINPUT*>(data);
    if (raw->header.dwType == RIM_TYPEKEYBOARD && AutosportSeatBlocksKey(raw->data.keyboard.VKey)) {
        raw->data.keyboard.VKey = 0xFF; // KEYBOARD_OVERRUN_MAKE_CODE: no key.
        raw->data.keyboard.MakeCode = 0;
    }
    return result;
}
SHORT WINAPI filteredAsyncKey(int key) {
    const SHORT state = stockAsyncKey(key);
    return key > 0 && key < 256 && AutosportSeatBlocksKey(UINT(key)) ? 0 : state;
}
} // namespace

void AutosportSeatConfigure(const wchar_t* sessionFolder) {
    if (!sessionFolder || !*sessionFolder) return;
    wchar_t data[MAX_PATH];
    wcscpy_s(data, sessionFolder);
    for (int up = 0; up < 2; ++up) {
        wchar_t* slash = wcsrchr(data, L'\\');
        if (!slash) return;
        *slash = 0;
    }
    std::lock_guard<std::mutex> guard(lock);
    parseKeys();
    parsePad();
    swprintf_s(file, L"%s\\seat-adjustments.txt", data);
    swprintf_s(hudFile, L"%s\\hud-placement.txt", data);
    if (wcsstr(GetCommandLineW(), L" -gasvrpanelwheel=1")) swprintf_s(wheelFile, L"%s\\panel-wheel.state", sessionFolder);
    load();
    loadHud();
    loadNames(data);
    const bool raw = AutosportHookGameImport("user32.dll", "GetRawInputData", reinterpret_cast<void*>(&filteredRawData),
                                              reinterpret_cast<void**>(&stockRawData));
    const bool async = AutosportHookGameImport("user32.dll", "GetAsyncKeyState", reinterpret_cast<void*>(&filteredAsyncKey),
                                                reinterpret_cast<void**>(&stockAsyncKey));
    AutosportLog("Seat adjustments: %u car(s) saved, %u car names; keys open=%u up=%u down=%u back=%u forward=%u left=%u right=%u smaller=%u larger=%u page=%u; "
                 "controller %x %x %x %x %x %x %x %x %x %x %x %x %x; wheel %d; key filter raw=%d async=%d",
                 unsigned(saved.size()), unsigned(names.size()), keys[0], keys[1], keys[2], keys[3], keys[4], keys[5], keys[6], keys[7], keys[8], keys[9],
                 pad[0], pad[1], pad[2], pad[3], pad[4], pad[5], pad[6], pad[7], pad[8], pad[9], pad[10], pad[11], pad[12],
                 *wheelFile ? 1 : 0, raw, async);
}

// The race start's head-cam car (an empty ID when the car has none).
void AutosportSeatCar(const char* id) {
    std::lock_guard<std::mutex> guard(lock);
    if (open) AutosportPanelPause(false);
    if (!validCar(id)) { car[0] = 0; live = {}; open = false; ++version; return; }
    if (std::strcmp(car, id)) AutosportLog("Seat car %s", id);
    strcpy_s(car, id);
    const auto found = saved.find(car);
    live = found == saved.end() ? Offset{} : found->second;
    open = false;
    ++version;
    if (live.right || live.up || live.forward)
        AutosportLog("Seat %s: right %d mm, up %d mm, forward %d mm", car, live.right, live.up, live.forward);
}

// Metres right / up / forward to add to the head pose, while the cockpit view is live.
bool AutosportSeatOffset(float (&metres)[3]) {
    if (!AutosportCockpitView()) return false;
    std::lock_guard<std::mutex> guard(lock);
    if (!car[0] || !(live.right || live.up || live.forward)) return false;
    metres[0] = live.right * .001f; metres[1] = live.up * .001f; metres[2] = live.forward * .001f;
    return true;
}

bool AutosportSeatBlocksKey(UINT vk) {
    std::lock_guard<std::mutex> guard(lock);
    return open && blocked(vk);
}

// A key from the game window (down or up). True when the panel used it: the game must not see it.
bool AutosportSeatKey(UINT vk, bool down, bool repeat) {
    std::lock_guard<std::mutex> guard(lock);
    if (!open) return down && keyAction(vk, false) == PanelOpen && act(PanelOpen, repeat);
    if (!blocked(vk)) return false;
    if (vk == VK_SHIFT || vk == VK_LSHIFT || vk == VK_RSHIFT) { ++version; return true; } // Redraw BACK / FORWARD as LEFT / RIGHT.
    if (!down) return true;
    const int action = keyAction(vk, shiftHeld());
    if (action >= 0) act(action, repeat);
    return true;
}

// Each frame: the controllers' and the wheel's panel actions, on press and repeated while held.
void AutosportSeatPoll() {
    std::lock_guard<std::mutex> guard(lock);
    if (!*file) return;
    const unsigned now = padActions() | wheelActions();
    const ULONGLONG time = GetTickCount64();
    for (int i = 0; i < PanelActionCount; ++i) {
        const unsigned bit = 1u << i;
        if ((now & bit) && !(held & bit)) {
            heldSince[i] = time + 350; // first repeat after 350 ms, then every 90 ms
            held |= bit;
            act(i, false);
        } else if ((now & bit) && open && repeats(i) && time >= heldSince[i]) {
            heldSince[i] = time + 90;
            act(i, true);
        }
    }
    held = now;
    if (swallowPad && !padActions()) {
        DWORD any = 0, state = 0;
        for (DWORD user = 0; user < 4; ++user) if (AutosportPadState(user, state)) any |= state;
        if (!any) swallowPad = false;
    }
}

bool AutosportSeatWithholdsPad() {
    std::lock_guard<std::mutex> guard(lock);
    return open || swallowPad;
}

// The seat panel's contents while it is open; version changes whenever they do.
bool AutosportSeatPanel(SeatPanelState& state) {
    std::lock_guard<std::mutex> guard(lock);
    if (!open) { state.version = version; return false; }
    const bool side = shiftHeld();
    if (side != sideways) { sideways = side; ++version; }
    state.version = version;
    const auto found = names.find(car);
    if (found != names.end()) wcsncpy_s(state.name, found->second.c_str(), _TRUNCATE);
    else swprintf_s(state.name, L"%hs", car);
    state.right = live.right; state.up = live.up; state.forward = live.forward;
    state.sideways = sideways;
    for (int i = 0; i < PanelKeyCount; ++i) state.keys[i] = keys[i];
    for (int i = 0; i < PanelActionCount; ++i) state.pad[i] = pad[i];
    state.padSeen = padSeen;
    state.wheel = *wheelFile != 0;
    state.hudPage = hudPage;
    state.hudFixed = !AutosportHudFollowsView();
    state.hud = AutosportHudPlacement();
    return true;
}
