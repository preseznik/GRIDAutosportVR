// The game builds the bridge supports, and where each keeps the code and data the bridge uses.
// Every value is an RVA in that build's GRIDAutosport executable. The Steam build (2019 update,
// GRIDAutosport_avx.exe) is the reference; the 2014 build (GRIDAutosport.exe 1.0.103.1840, linked
// 2014-11-03) is the same game version, linked in a different order. Its addresses were mapped
// from the Steam build's by matching functions (shared strings, then aligned call graphs) and
// instructions, and every structure offset the bridge reads is the same in both.
#pragma once
#include <windows.h>

enum NativeSite : unsigned {
    SitePrepareExit, SiteBenchmarkEnd, SiteBenchmarkResults, SiteFrontend1, SiteFrontend2, SiteFrontend3,
    SiteSlate1, SiteSlate2, SiteLoadingEntered, SiteLoadingExited, SiteEndFrame, SiteBeginFrame, SiteDestroyHmd,
    SiteShutdownSdk, SiteInitialize, SiteCreateHmd, SiteAttachWindow, SiteHealthWarning, SiteTextureSize,
    SiteEyePose, SiteRecenter, SiteConfigureRenderer, SiteSetCaps, SiteConfigureTracking, SiteEyeDesc, SiteHudOrtho,
    SiteUiCamera, SiteRaceStartView, SiteHudEnabled, SiteHudPart1, SiteHudPart2, SiteHudPart3, SiteHudPart4,
    SitePauseEntered, SiteOpponentLod, SiteShadowFit, SiteCount
};

struct GameBuild {
    const char* name;
    const wchar_t* executable;      // The file the VR session stages and the game runs as.
    DWORD timestamp, imageSize;     // PE header, to recognise the build.
    DWORD importName;               // The d3d11.dll import name the launcher renames to gasxr.dll.
    struct { UINT call, target; } sites[SiteCount]; // Five-byte E8 calls the bridge redirects.
    UINT benchmarkEndResume, benchmarkResultsResume, exitProcessSlot;
    // Functions the bridge calls.
    UINT internName, enumerateDevices, releaseVector, bindDevice, loadingDispatch, makeVisibility, drawFrontend,
         terminalCleanup, terminalExit, vehicleView, focusedCar, opponentLodApply, shadowFit, eyeDesc, hudOrtho,
         cameraUpdate, viewLookup, hudEnabled, settingLookup, pauseEntry;
    // Data: the service indices (input, players, pause), the benchmark state, the HUD setting names.
    UINT inputService, playersService, pauseService, benchmarkState, hudNames[4];
    // Code: the OSD layout call and its return address.
    UINT osdCaller, osdLayoutReturn;
    // Frontend state vtables (Discipline and Championship) and the slots the bridge wraps.
    UINT disciplineTable, disciplineEnter, championshipTable, championshipEnter, videoLeave;
    // Code: the two "mov byte ptr [ebp+x],1" whose value the game stores in its frontend data
    // benchmark_mode_enabled when a benchmark (or -benchmarkAttract) race starts.
    UINT benchmarkModeOn[2];
    // The input service's saved-data vtable: +4 writes its control maps to a save stream (one
    // argument, the stream, whose vtable +4 is Write(data, size) returning 0), +8 reads them
    // (stream, version); +0xC / +0x10 wrap both with a version byte, +0x14 returns it (4).
    UINT controlsSaveTable;
    // Difficulty (difficulty.cpp). The setting names (assist_abs, assist_traction_control,
    // assist_stability_control, assist_cornering, assist_auto_steer, realistic_damage, ai_difficulty,
    // transmission_type, career_flashbacks), the settings lookup's two categories (assists and damage;
    // the rest) and the settings service's index variable.
    UINT settingNames[9], settingCategories[2], settingsService;
    UINT flashbackCount;       // __cdecl(context): the race's flashbacks, starting with push ebp; mov ebp,esp; mov ecx,[abs32].
    UINT transmissionReads[2]; // The gearbox setup's E8 calls to the profile store's find (transmission_type, _drag).
    UINT keyboardAssists;      // The "je" that skips turning the assists on for a keyboard or tilt device.
    // The race start's human path (__thiscall(race, int, int) ret 8) and its four E8 callers; the
    // race's vehicle list lookup (__thiscall(list, index)); the car setup (__thiscall(race, human,
    // vehicle) ret 8) and the AI level and damage setups (__thiscall(race)) the human path runs.
    UINT humanStart, humanStartCalls[4], vehicleAt, carSetup, aiLevelSetup, damageSetup;
    // The race paused while the seat panel is open (race_pause.cpp), as the game's own pause request
    // does it (Steam RVA 247E10): the "game broadcaster" name, its lookup (__thiscall(handle, name)
    // ret 4), the broadcaster's send (__thiscall(broadcaster, message) ret 4), BroadcastMessage_Pause's
    // vtable (+4 0, +8 1 pause or 2 unpause), and the online check (__thiscall(service), al) with its
    // service's index variable.
    UINT broadcasterName, broadcasterLookup, broadcastSend, pauseMessage, onlineCheck, onlineService;
    // The cockpit steering wheel (wheel_rotation.cpp): the anim object's copy of a clip-posed part's
    // matrix to its nodes (__thiscall(anim, part, const float* matrix) ret 8) and its E8 call in the
    // anim update's part loop; the steering clip setter (__thiscall(driver, float steering)) and its
    // two E8 callers; InCarCharacterModelNode's vtable (the driver model).
    UINT wheelMatrix, wheelMatrixCall, wheelClip, wheelClipCalls[2], driverModelTable;
    // The driver's steering corrections: in each driver's update, before the steering filter, the two
    // "cmp byte ptr [eax+0AEE8h/0AEE9h],0" that turn on its use of the car's own steer and its added
    // correction (each followed by the branch that skips it).
    UINT steerCorrections[2];
    // The replay states' vtables (StateReplay: REPLAY on the race results; StateInstantReplay: during a
    // race and after a crash) and the slots the bridge wraps, 3 (enter) and 12 (leave), as above.
    UINT replayTable, replayEnter, replayLeave, instantReplayTable, instantReplayEnter, instantReplayLeave;
};

// The running game's build, or nullptr when it is not a supported one.
const GameBuild* AutosportGameBuild();
