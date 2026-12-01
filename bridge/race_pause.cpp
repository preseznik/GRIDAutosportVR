// The race paused while the seat / HUD panel is open (seat.cpp), without the pause menu.
//
// The pause menu's state (StatePause) does not stop the race itself: in single player the game asks
// its "game broadcaster" for BroadcastMessage_Pause with state 1, and for state 2 to resume. Its own
// pause request does exactly that (Steam RVA 247E10): it skips it online (the check at RVA 3C2A60 on
// the service at index *RVA E574E0), looks the broadcaster up by name (RVA 6BF230 on a handle) and
// sends a stack copy of the message (vtable RVA CF2E30, +4 0, +8 the state) with RVA 212A00, which queues it for the broadcaster's listeners. The flow state StateSendPauseMsg
// (msg_state pause / unpause) sends the same message. The bridge sends it the same way when the panel
// opens in a race and the game's own pause menu is not open, and the unpause when the panel closes
// (saved, cancelled, or closed by a new race start). Online races are never paused. The 2014 build's
// addresses were matched from the same function there (RVA 53E260); every one is checked before use.
// The broadcaster is looked up once as a race loads, on the game's update thread, and its handle kept;
// the request is taken at the native BeginFrame, on the thread that renders the game (the send
// queues the message under the broadcaster's own lock, as for senders on any thread). bridge.log:
// "Race paused while the seat panel is open" / "Race resumed as the seat panel closed".
#include <windows.h>
#include <atomic>
#include <cstring>
#include "bridge_api.h"
#include "game_build.h"

namespace {
using LookupFn = void** (__thiscall*)(void** handle, const char* name);
using SendFn = void (__thiscall*)(void* broadcaster, const void* message);
using OnlineFn = bool (__thiscall*)(void* service);

const BYTE* image;
const GameBuild* build;
bool ready;
BYTE* const* volatile services; // The game's services table, from the last StateLoading exit.
void* volatile broadcaster;      // The game broadcaster, looked up once on the game's update thread and kept.
std::atomic<int> request{0};    // 1 pause, 2 resume.
bool paused;                     // The bridge paused the race and has not resumed it yet.

struct PauseMessage { const void* vtable; unsigned zero, state; };

bool same(UINT rva, const char* bytes, size_t size) { return std::memcmp(image + rva, bytes, size) == 0; }

// The message's name getter (vtable slot 1): mov eax, offset "BroadcastMessage_Pause"; ret.
bool pauseMessageVerified() {
    const BYTE* getter = *reinterpret_cast<BYTE* const*>(image + build->pauseMessage + 4);
    if (getter[0] != 0xB8 || getter[5] != 0xC3) return false;
    const char* name = *reinterpret_cast<const char* const*>(getter + 1);
    return std::strcmp(name, "BroadcastMessage_Pause") == 0;
}

bool verify() {
    __try {
        return same(build->broadcasterLookup, "\x55\x8b\xec\x8b\x45\x08\x56\x50\x8b\xf1\xe8", 11) &&
               same(build->broadcastSend, "\x55\x8b\xec\x51\x53\x8b\xd9\x56\x8d\x8b\xd0\x00\x00\x00", 14) &&
               same(build->onlineCheck, "\x8b\xc1\x8b\x88\x74\x27\x00\x00\x8b\x80\x68\x13\x00\x00", 14) &&
               std::strcmp(reinterpret_cast<const char*>(image + build->broadcasterName), "game broadcaster") == 0 &&
               pauseMessageVerified();
    } __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}

// 1: online (never paused), 0: single player, -1: not known yet (no race loaded).
int online() {
    BYTE* const* table = services;
    if (!table) return -1;
    __try {
        void* service = table[*reinterpret_cast<const unsigned*>(image + build->onlineService)];
        if (!service) return -1;
        return reinterpret_cast<OnlineFn>(const_cast<BYTE*>(image) + build->onlineCheck)(service) ? 1 : 0;
    } __except (EXCEPTION_EXECUTE_HANDLER) { return -1; }
}

// The broadcaster by name, as the game's own pause request finds it. Its handle holds a reference,
// kept for the session (the broadcaster lives as long as the game), so the render thread never
// changes its reference count.
void findBroadcaster() {
    if (broadcaster) return;
    void* handle = nullptr;
    __try {
        reinterpret_cast<LookupFn>(const_cast<BYTE*>(image) + build->broadcasterLookup)(&handle,
            reinterpret_cast<const char*>(image + build->broadcasterName));
    } __except (EXCEPTION_EXECUTE_HANDLER) { handle = nullptr; }
    broadcaster = handle;
}

// Queues BroadcastMessage_Pause; the send copies it into the broadcaster's queue under its lock.
bool send(unsigned state) {
    void* target = broadcaster;
    if (!target) return false;
    __try {
        const PauseMessage message{image + build->pauseMessage, 0, state};
        reinterpret_cast<SendFn>(const_cast<BYTE*>(image) + build->broadcastSend)(target, &message);
        return true;
    } __except (EXCEPTION_EXECUTE_HANDLER) { return false; }
}
}

void AutosportConfigureRacePause(const BYTE* base) {
    image = base;
    build = AutosportGameBuild();
    ready = build && !wcsstr(GetCommandLineW(), L" -gasvrpanelpause=0") && verify();
    AutosportLog("Seat panel pause: %s", ready ? "ready" : build && wcsstr(GetCommandLineW(), L" -gasvrpanelpause=0") ? "off (-gasvrpanelpause=0)"
                                                         : "off, the game's pause broadcast was not recognised");
}

void AutosportRecordGameServices(const void* state) {
    if (!state) return;
    __try {
        const BYTE* context = *reinterpret_cast<BYTE* const*>(static_cast<const BYTE*>(state) + 0xC);
        services = context ? *reinterpret_cast<BYTE* const* const*>(context + 4) : nullptr;
    } __except (EXCEPTION_EXECUTE_HANDLER) { services = nullptr; }
    if (ready) findBroadcaster();
    static LONG logged;
    if (InterlockedIncrement(&logged) == 1)
        AutosportLog("Seat panel pause: game services recorded, broadcaster %s (thread %lu)", broadcaster ? "found" : "not found", GetCurrentThreadId());
    paused = false; // A new race scene starts running.
}

void AutosportPanelPause(bool open) {
    if (ready) request.store(open ? 1 : 2);
}

void AutosportTakePanelPause() {
    const int want = request.exchange(0);
    if (!want) return;
    if (want == 1 && !paused) {
        const int net = online();
        if (net != 0 || AutosportPauseMenuShown() || !AutosportRaceScene()) {
            AutosportLog("Seat panel opened; the race keeps running (%s)", net == 1 ? "online race" : net < 0 ? "no race loaded"
                                                                          : AutosportPauseMenuShown() ? "the pause menu is open" : "not in a race scene");
            return;
        }
        paused = send(1);
        AutosportLog(paused ? "Race paused while the seat panel is open (thread %lu)" : "Race pause request failed (thread %lu)", GetCurrentThreadId());
    } else if (want == 2 && paused) {
        paused = false;
        AutosportLog(send(2) ? "Race resumed as the seat panel closed" : "Race resume request failed");
    }
}
