# Porting the controller rumble to GRID2VR, DiRT2VR and DIRT3VR

GRID Autosport VR 0.2.16 adds three things to Xbox controller rumble:

1. **A strength boost.** The game's own rumble is made stronger.
2. **Engine and braking rumble.** These are built from the game's UDP motion telemetry.
3. **An in-use check.** The added rumble only goes to a controller the player is driving with.

All three games (GRID 2, DiRT 2, DiRT 3) run on the same Codemasters EGO engine as Autosport and have the same problems: weak pad rumble, no engine rumble while driving, no braking rumble. This guide is for an agent porting the feature to one of those mods. It has two parts:

- **Part A**, how the feature works, the same for all four games. Read it first.
- **Part B**, one section per mod: what is different there and where the code goes. It comes from a read-only survey of each repo on 4 Dec 2026.

The reference code:

| What | Where |
|---|---|
| Whole bridge side, with the reasons in its header comment | [bridge/rumble.cpp](../bridge/rumble.cpp) |
| Launcher: motion staging | [launcher/Core/GraphicsCatalog.cs](../launcher/Core/GraphicsCatalog.cs) (`ApplyMotion`) |
| Launcher: session plan | [launcher/Core/VrPlaySession.cs](../launcher/Core/VrPlaySession.cs) (`PlanSessionSettings`) |
| Launcher: settings | [launcher/Core/LauncherSettings.cs](../launcher/Core/LauncherSettings.cs) (`Choices`) |
| Launcher: UI and help text | [launcher/Classic/MainForm.cs](../launcher/Classic/MainForm.cs) |
| User-facing description | [CHANGELOG.md](../CHANGELOG.md), the 0.2.16 entry |

Port the behaviour, not the code. Each mod has its own hook helpers, settings route, logging and file-restore machinery, so use those. Copy formulas and constants as given here.

---

## Part A — How it works

### A1. What the games do

**How pad rumble reaches the controller.**
- The game imports `XINPUT1_3.dll` **by ordinal only**: 2 = `XInputGetState`, 3 = `XInputSetState`, 4 = `XInputGetCapabilities`. All four games do this.
- It calls `XInputSetState` about once per frame for the controller it is bound to.
- Autosport also sends all zeros to controller 0 every frame when the player drives with the keyboard. Check whether your game does the same; it is why the in-use check (A5) exists.

**Why the rumble is weak.**
- `forcefeedback/effectsetup.xml` scales most effects down for a pad: surfaces about 0.1–0.3, scrapes 0.07. Only collisions and gear changes are near full.
- Players feel hard hits and little else.
- `devicesetup.xml` applies another scale for the pad device.

**What the game never sends.**
- An engine effect while driving. `FFBRevs` only plays standing still in neutral.
- A braking effect. Front-wheel lock is the nearest thing, and ABS mostly prevents it.

**Motion telemetry.**
- The setting is `<motion enabled ip port delay extradata>` in `Documents\My Games\<game>\hardwaresettings\hardware_settings_config.xml`.
- The game's default is `ip="dbox" port="20777" extradata="0"`.
- With `extradata="3"` the game sends one packet per frame through `ws2_32!sendto`, which is **ordinal 20** in all four exes.
- In Autosport each packet is 264 bytes (66 little-endian floats), about 90 per second.

### A2. The telemetry packet (verify per game)

These are the fields Autosport uses. They were measured on xr-sim, 3 Dec 2026, R8 LMS: idle 115.2, max 733.

| Index | Field | Autosport units |
|---|---|---|
| 0 | game time (stops in the pause menu) | s |
| 7 | speed | m/s |
| 25–28 | wheel speeds | m/s |
| 29 | throttle | 0–1 |
| 31 | brake | 0–1 |
| 33 | gear | |
| 37 | engine rate | **rpm / 10** |
| 63 | max engine rate | same unit as 37 |
| 64 | idle engine rate | same unit as 37 |
| 65 | number of gears | |

**Do not assume this map for another game; capture it first.**
- DiRT2VR's own docs say DiRT 2's field 37 is **rad/s**, not rpm/10.
- No doc confirms DiRT 2's packet size or whether it fills fields 63 and 64.

To capture:
1. Point `<motion>` at `127.0.0.1` on a free port with `extradata="3"`.
2. Run a short UDP listener that prints the packet size and fields 0, 7, 25–28, 29, 31, 33, 37, 63, 64 and 65.
3. Drive: idle in neutral, rev to the limiter, brake hard at speed.
4. Back up the player's hardware settings file before you start, and restore it afterwards.

If the packet is not 264 bytes, or 63 and 64 are zero:
- Make the size a constant for that game.
- Learn max and idle from the stream instead: idle is the lowest engine rate seen at standstill; max is the highest seen, with a floor until the limiter has been hit once.

The engine formula only uses the **ratio** `r = (rate - idle) / (max - idle)`, so the unit of field 37 does not matter as long as 63 and 64 use the same unit.

### A3. Strength boost

- **Setting:** `PERCENT`, 100–400. Default **300**; 100 means the game's own rumble.
- **Formula:** `g = PERCENT / 100`. Each motor value `x = speed / 65535` becomes `1 - (1 - x)^g`.
  - Weak rumble becomes about g times stronger.
  - Strong rumble eases toward full, so crashes still stand out.
- **Rounding:**
  - A zero stays zero.
  - A non-zero result is never below 1.
- **Where:** in the `XInputSetState` detour, before the call goes on to the real function.
- **Limit (DiRT 2):** the boost cannot revive effects the XML sets to zero. DiRT 2 sets `rubmlerScale` (sic) to 0.0 for gravel, sand and cobblestone. Editing the game's effectsetup.xml is out of scope unless the user asks for it.

### A4. Engine and braking rumble

**Settings.**
- `ENGINE` and `BRAKE`, each 0–100 percent. Defaults: engine **40**, braking **60**. 0 turns that one off.
- The telemetry `PORT` and a `MODE`, both chosen by the launcher (A6).

**Motors.** On an Xbox controller, left (`wLeftMotorSpeed`) is the heavy motor and right is the light motor.

**Engine, on the light motor:**
1. `r = clamp((rate - idle) / (max - idle), 0, 1)`. Skip the engine if `max <= idle + 1` or `rate <= 0`.
2. `engine = ENGINE × (0.15 + 0.85 r²)`.
3. Rev limiter: when `r > 0.97` and throttle > 0.8, add an 8 Hz pulse on the heavy motor. Use `ENGINE × 0.35` when `(now_ms / 62) % 2` is odd, otherwise nothing.

**Braking, on the heavy motor:**
1. Only when brake > 0.05 and speed > 1 m/s.
2. `brake = BRAKE × 0.6 × brake × min(1, speed / 20)`.
3. Lock or ABS: when brake > 0.2, speed > 3, and the slowest of the four wheel speeds is under 0.6 × speed, add a 12 Hz pulse.
   - `pulse = BRAKE × ((now_ms / 40) % 2 ? 1.0 : 0.35)`
   - heavy = `max(brake, pulse)`
   - light = `max(light, 0.8 × pulse)`

**Mixing.** Each motor sends `max(boosted game value, extra × 65535)`.

**Stopping.** The extra rumble stops when:
- no packet has arrived for 200 ms (menus, loading), or
- field 0 (game time) has not changed for 250 ms (pause).

Without this the engine keeps humming in the pause menu.

**Locking.** The packet is written on the game's network thread and read on the thread that calls XInput. Guard it: Autosport copies the floats under an SRW lock.

### A5. Only a controller in use

Send the engine and braking rumble to controller *n* only when one of these is true:

- **The game's own rumble has reached it this session.** A non-zero `XInputSetState` for *n* has been seen. That proves the game is bound to that pad.
- **Its input moved in the last 20 s.** To see this, hook `XInputGetState` (ordinal 2), call the real function first, then check:
  - any button pressed,
  - a trigger above `XINPUT_GAMEPAD_TRIGGER_THRESHOLD`,
  - a stick outside its `XINPUT_GAMEPAD_*_THUMB_DEADZONE`.

  If so, stamp the time for that controller.

**Why.** A player reported in Autosport: during a keyboard race, an idle pad on the desk hummed with the engine, because the game sends to controller 0 every frame.

The boost alone needs no check: zero stays zero.

### A6. Telemetry staging (the launcher side)

Choose a mode from the player's `<motion>` element **as it is before the session**:

| The player's `<motion>` | What the session does | Mode |
|---|---|---|
| Enabled, `ip="dbox"`, **and D-BOX's software is installed** | Leave the file unchanged. | No engine or braking rumble (mode `dbox`). Say so in the session log. |
| Off, missing, or `ip="dbox"` (the default) without D-BOX's software | Session copy sets `enabled="true" ip="127.0.0.1" port="20799" delay="1" extradata="3"`. Add the element if it is missing. | `session`: the bridge **swallows** those packets, so nothing goes on the network. |
| Enabled to a real address, `extradata="3"` | Leave the file unchanged; use the player's port. | `own`: the bridge reads each packet, then passes it on unchanged (SimHub and the like keep working). |
| Enabled to a real address, extradata below 3 | Leave the file unchanged. | No engine or braking rumble. Tell the player why in the session log. |

**`ip="dbox"` is not an address.** With it, the game loads D-BOX's LiveMotion plug-in from `<Program Files>\D-BOX\Gaming\LiveMotion\dbox_grid\` and drives a D-BOX motion rig through it, without UDP. All four exes carry that path. Replacing `ip="dbox"` stops a player's rig. 0.2.16 did exactly that; a D-BOX owner reported it on 4 Dec 2026, for Autosport and DiRT 3. Autosport 0.2.17 detects D-BOX's software (`GraphicsCatalog.DboxInstalled`): a `D-BOX` folder under either Program Files, or `HKLM\SOFTWARE\D-BOX` in the 32- or 64-bit registry view. Then it leaves `<motion>` alone. Without D-BOX's software, `dbox` is just the game's default and is taken over as before.

Rules:
- The port 20799 is Autosport's. Any free fixed port is fine, as long as it is not 20777, the usual SimHub/D-BOX port.
- `delay="1"` means one packet per frame.
- Swallowing in `sendto`: return `length` without calling the real `sendto`.
- Only act on packets whose destination is IPv4, port == PORT. Every other `sendto` goes straight through.
- Use the mod's existing backup and restore of the hardware settings file. A crash mid-session must still restore the player's `<motion>`.

### A7. Where the hooks go

Prefer **import-table (IAT) hooks on the game exe, by ordinal**. Autosport uses `AutosportHookGameImportOrdinal(dll, ordinal, ...)` for:

- `ws2_32.dll` ordinal 20 (`sendto`): only when engine or braking > 0.
- `xinput1_3.dll` ordinal 2 (`XInputGetState`): only when engine or braking > 0.
- `xinput1_3.dll` ordinal 3 (`XInputSetState`): always, for the boost and the log.

Why IAT hooks:
- They only see the game's own calls, not other DLLs in the process: overlays, SimHub plugins, the mod's own rumble test.
- They chain cleanly over an inline (MinHook) hook on the same export.

If a mod already hooks one of these imports, **extend that detour; do not hook it twice** (see Part B).

Install once, at a point where the game's imports are resolved. Autosport does it on its first device creation, and only for real play (not research or capture builds).

### A8. Logging (needed for player reports)

Log these:
- **Configuration:** strength, engine and braking percent, port, mode, and whether each hook went in.
- **The first `XInputSetState` per controller, with its result.** 1167 = `ERROR_DEVICE_NOT_CONNECTED`: the game is rumbling an empty slot.
- **The first telemetry packet:** port, session or own, max/idle/gears. Also log **one** line if packets on the port have the wrong size: "extradata 3 needed".
- **Every 10 s**, but only for a controller that vibrated or had a failure, one line with:
  - sends, how many were non-zero;
  - each motor's peak and average-while-on, **as the game sent them**, before the boost;
  - engine and braking peaks, lock count, packet count, failures;
  - in use (game rumble / input) or not in use.

These lines are how the jmcglath report was diagnosed. In a mod whose runtime log filters lines by keyword (GRID2VR), make sure these lines pass the filter.

### A9. Launcher UI and settings

Put three sliders under the mod's existing force feedback / controls area:

| Slider | Range | Step | Default |
|---|---|---|---|
| Controller rumble | 100–400 % | 10 | 300 |
| Engine | 0–100 % | 5 | 40 |
| Braking | 0–100 % | 5 | 60 |

- Validate on load and save. An invalid value falls back to the default.
- Only pass a setting to the bridge when it differs from "off": strength ≠ 100, engine or braking > 0.

Adapt the help text from `RumbleNotes` / `RumbleEffectNotes` in [SettingHelp.cs](../launcher/Core/SettingHelp.cs). Keep the facts:
- the game's rumble is weak;
- 100% is the game's own;
- the game's Vibration setting still applies;
- engine and braking come from motion telemetry kept on this PC;
- the player's own extradata 3 telemetry is read and still sent;
- only a controller you drive with gets them.

### A10. Tests and verification

**Self-tests** (follow the mod's existing style):
- Settings: defaults, save/load, invalid values.
- Arguments or env vars: present or absent for each setting combination.
- Motion staging, seven cases: D-BOX default without D-BOX installed, `dbox` with D-BOX installed (unchanged), `dbox` but motion off with D-BOX installed (taken over), motion off, element missing, own with extradata 3, own with less.
- The session plan: rumble note and settings.
- Native, where the mod has native tests: the boost curve, the engine and braking formulas, and the stop and in-use rules.

**On the real game** (the mod's harness, or play):
1. The log shows the configuration lines, the first send, and the first packet.
2. Idle: engine light motor about ENGINE × 0.15; it rises with the revs; the limiter pulse shows.
3. Hard braking at speed: heavy motor up to BRAKE × 0.6; a lock or ABS adds a pulse and a lock count.
4. Pause: the extra rumble stops within 0.25 s.
5. Keyboard only with a pad connected: the pad gets no engine or braking rumble, and the 10 s line says "not in use".
6. Own mode: point `<motion>` at a listener on another port with extradata 3. Every packet still arrives there.
7. Session mode: nothing leaves the PC on the session port.
8. The player's hardware settings file is byte-identical afterwards.

**Lessons from Autosport:**
- **Back up the player's live hardware settings file right before every test run** and restore that copy, not an older one. A stale copy once overwrote a newer config of the user's.
- A harness run that sends to controller 0 buzzes a real pad if one is plugged in.
- Kill the game as soon as a test has its result.

Ask the user to try it on a real controller before release; xr-sim and test pads only prove the numbers.

---

## Part B — Per-mod notes

### B1. GRID2VR (`F:\Coding\Codex\Mods\GRID2VR`)

**Game**
- `D:\SteamLibrary\steamapps\common\GRID 2`. The bridge only accepts `grid2_avx.exe`; `grid2.exe` has the same imports.
- XINPUT1_3 ordinals 2, 3, 4 and WS2_32 ordinal 20 are all imported by ordinal.

**Force feedback files**
- `effectsetup.xml` has nothing for the engine while driving: only `FFBRevs` in neutral, 0.5 / 0.625. It has no braking effect.
- Surfaces 0.075–0.3 (tarmac's sample is empty), scrapes 0.07, collisions 0.9–1.0, gear change 0.65.
- `devicesetup.xml:17` has `xinput_pad scaleEffects="0.8"`. This is the same picture as Autosport.

**The packet** is very likely Autosport's: GRID 2 is the same generation. Still, capture it once (A2).

**Bridge** (C++, `src/`, CMake target `d3d11`)
- **Settings come from `*.request` files** in the session output folder, not from command-line flags. The pattern: `Run-Diagnostic.ps1:381-384` writes `force-feedback.request`, and the bridge reads it on the first `Present` (`diagnostics.cpp:792-813`). Add a `rumble.request`, or extend `force-feedback.request` with strength, engine, brake, port and mode.
- **The IAT helper exists:** `grid2vr::FindImportSlot(image, dll, ordinal, name)` (`src/pe_imports.h:12`) plus `SwapGuardedPointer`.
- **XInput ordinals 2 and 3 are already IAT-hooked** by `src/ffb_observer.cpp`:
  - Slots at `:22`, swapped at `:417-428`.
  - Detours `ObservedSet` `:111` and `ObservedGet` `:126` only count calls today.
  - **Put the boost, mixing and in-use tracking inside those two detours.** Do not add a second hook on the same slots.
  - `Stop` (`:465`) restores the slots. Add the `sendto` slot to the same install and stop path.
- **`sendto`:** hook WS2_32 ordinal 20 with the same helper.
  - The project does not link ws2_32. Including `<winsock2.h>` for the types is enough, because the detour calls through the saved pointer.
  - Include `winsock2.h` before `windows.h`.
- **Logging:** `Log()` (`diagnostics.cpp:196`) writes `trace.log`. In runtime sessions it keeps only lines containing words such as "session ", "refused", "failed", "configured", "requested", unless `diagnostic-logging.request` exists. Make the rumble lines match the filter (e.g. "Rumble configured: ...", "Rumble session: ..."), or add a "Rumble" keyword to it.
- **Native tests:** add them next to `force_feedback_shaping_test` / `ffb_observer_test` (`CMakeLists.txt:185-188`).

**Launcher** (C# WinForms)
- Settings: record `Choices` (`SessionClient.cs:7`, force feedback fields at `:52-53`), validated at `:116`.
- Launch: `LaunchCommand` (`SessionClient.cs:234`) runs `tools\Start-UserSession.ps1` with `-ForceFeedback S,W,E` (`:303-307`). Add a parameter in the same style.
- Panel: `ForceFeedbackPanel.cs`.
- Tests: `SelfTests.cs` (`ForceFeedbackTests.Run`, `:368`) and `tests\Test-*.ps1`.

**Motion staging is different here.**
- `Start-UserSession.ps1:202-207` builds the session `hardware-settings.xml` with `tools\graphics_profile.py` from a **template**, `tools\practice-settings.xml`, which has `<motion ip="dbox" ... extradata="0">` at line 42. It does not start from the player's file. `Run-StereoProbe.ps1:365-378` then copies it over the player's file; backup is at `:336-348`, restore is `Restore-UserSettings` in `User-Session.ps1:204`.
- So:
  - **Decide the mode from the player's file** before it is replaced.
  - **Write `<motion>` into the generated session XML**, in graphics_profile.py or right after it.
  - In own mode, copy the player's `<motion>` element as it is.
- Note: today the template already replaces any SimHub telemetry the player has during VR sessions. Own mode fixes that as a side effect. Mention it in the changelog.

### B2. DiRT2VR (`F:\Coding\Codex\Mods\DiRT2VR`)

**Game**
- `C:\Program Files (x86)\Steam\steamapps\common\Dirt 2\dirt2_game.exe`. It is not packed; `dirt2.exe` is the SecuROM stub. The game uses GFWL.
- XINPUT1_3 ordinals 2, 3, 4 and WS2_32 ordinal 20 are all imported by ordinal.

**Force feedback files** (`forcefeedback/effectsetup.xml`, different from GRID)
- Each sample has `rubmlerScale` for a pad.
- Surfaces 0.1–0.51, **with `rubmlerScale` 0.0 for cobblestone, gravel and sand**, so the boost cannot help there.
- Collisions 1.3 / 2.7 / 3.3; gear change 0.5.
- No engine or braking effect.
- `devicesetup.xml`: `XBOX360 Controller` scaleEffects 1.0.
- First check **on xr-sim or a pad** that the game calls `XInputSetState` every frame and which controller it targets. Nothing in the repo shows it yet; DiRT2VR has no rumble code at all.

**The packet differs (A2):**
- Field 37 is engine **rad/s**, according to `docs/goracer-car-port.md` and `docs/promo-video-capture.md:65`.
- The packet size and fields 63 and 64 are unconfirmed.
- Capture before coding. If 63 and 64 are empty, learn max and idle from the stream.
- Wheel order there is rl, rr, fl, fr, which does not matter for "slowest wheel".

**The player's file** currently has `<motion ip="127.0.0.1" port="20777" extradata="3">`, probably left by a lab run (the docs say the lab sets it and should restore it).
- With A6's rules that counts as **own** mode on port 20777.
- Do not "fix" it silently. Mention it to the user, who may want it set back to `dbox`.

**Bridge** (C++, `src/`, target `d3d11`; only active with DX11 and `DIRT2VR_ACTIVE=1`, `src/proxy.cpp:51-70`)
- **Settings are environment variables** (`GetEnvironmentVariableW(L"DIRT2VR_...")`, e.g. `force_feedback.cpp:151`). Use e.g. `DIRT2VR_RUMBLE=300` and `DIRT2VR_RUMBLE_FX=40,60,20799,session`.
- **There is no IAT hook helper.** Everything uses MinHook: `MH_CreateHook` + `EnableRecordedHook` (`src/gfwl_compat.cpp:69`), and a local `Hook()` in `seat_input.cpp:164`.
  - Write a small IAT-by-ordinal helper: walk the exe's import descriptors and match the DLL name case-insensitively. For each thunk with `IMAGE_SNAPSHOT_BY_ORDINAL`, compare `IMAGE_ORDINAL`, then `VirtualProtect` and swap. GRID2VR's `src/pe_imports.h` is a ready model.
  - Do **not** MinHook the `sendto` export: it would catch every module's sends.
- **`XInputGetState` is already MinHook-hooked** in `src/seat_input.cpp:196-240` (seat-adjust bindings, which can hide inputs from the game).
  - An IAT hook on ordinal 2 chains over it fine: game → IAT detour → export (inline) → seat detour.
  - Alternatively, record "moved" inside the existing detour. Either way, there must be one owner per hook.
  - Several other files call `XInputGetState` through `GetProcAddress` (chase_camera, photo_mode, paddock_zoom, f04_camera). IAT hooks will not see those calls, which is correct.
- **Install** in `vr::EnableStartupHooks` (`src/startup_hooks.cpp:23-62`), non-fatal like the force feedback step at `:36`.
- **Logging:** `vr::Log` (`common.cpp:44`) writes `trace.log` only when `DIRT2VR_LOGGING=1`. Check whether player sessions turn it on; the rumble lines are only useful if they reach the log that players send.
- **Native tests:** `tests/*_test.cpp` via `tests/NativeTests.cmake`. `tests/` is git-ignored, so the tests stay local.

**Launcher** (VB.NET)
- Settings: `VrSettings` (`launcher/Core.vb:94`), which already has `ForceFeedbackOn` (`:164`; checkbox `MainForm.vb:26/1157/1250`).
- Env vars are set in the `*.Configure(start, settings)` chain (`Session.vb:504-523`). Add a `RumbleLaunch.Configure` next to `ForceFeedbackLaunch.vb`.
- **Motion staging:** `GraphicsTransaction` (`launcher/Transactions.vb:257-345`) edits the player's file in place from `element|attr|value` specs, with a byte backup, a journal and `Recover()`.
  - Add `motion|enabled|true`, `motion|ip|127.0.0.1`, `motion|port|20799`, `motion|delay|1`, `motion|extradata|3` in session mode.
  - Specs can only change elements that exist. If `<motion>` is missing, skip engine and braking rumble with a log note, or extend the transaction to add elements, with tests for recovery.
- Private multiplayer runs use a per-run copy (`DirectVrLaunch.vb:24-26`). Apply the same specs there.
- **Tests:** `tests/launcher/*.vb` (`ForceFeedbackTests.vb` checks env vars).

### B3. DIRT3VR (`F:\Coding\Codex\Mods\DIRT3VR`)

**Game**
- `C:\Program Files (x86)\Steam\steamapps\common\DiRT 3 Complete Edition\dirt3_game.exe`, stock hash `c502b495…`.
- XINPUT1_3 ordinals 2, 3, 4 and WS2_32 ordinal 20 are all imported by ordinal.
- **The launcher also accepts a SimHub-patched exe**, whose Winsock import is renamed to **`wsmock.dll`** (`launcher/Core.vb:128-143`). The `sendto` hook must look for ordinal 20 in `ws2_32.dll` **or** `wsmock.dll`, and the tests must cover both.
- With SimHub, the player's `<motion>` most likely already sends extradata 3 → own mode.

**Force feedback files**
- Surfaces 0.1–0.3, and only the rumble strip has a pad sample.
- Scrapes 0.07, collisions 0.8–1.0, gear change 0.5.
- No engine or braking effect (`FFBRevs` only in neutral).
- `devicesetup.xml:17`: `xinput_pad scaleEffects="1.0"`.

**The player's file:** `<motion enabled="true" ip="dbox" port="20777" delay="1" extradata="0">` (line 35) → session mode.

**The packet:** DiRT 3's extradata 3 is the format SimHub reads; it is probably Autosport's layout. Capture once to confirm the units of 37, 63 and 64.

**Bridge** (C++, `src/`, target `d3d11` via `add_proxy()`, `CMakeLists.txt:26-38`; add the new source at line 28)
- **Settings are environment variables:** `GetEnvironmentVariableW`, e.g. `steering_shake.cpp:33`. Use e.g. `DIRT3VR_RUMBLE`, `DIRT3VR_RUMBLE_FX`.
- **There is no IAT hook helper.** Hooks are MinHook through `Hook()` (`src/seat_input.cpp:28`), and `GameCaller(_ReturnAddress())` (`:21`) restricts a hook to the game's code. Either:
  - **(preferred)** write the IAT-by-ordinal helper described for DiRT2VR, with the `wsmock.dll` fallback; or
  - MinHook the exports and filter with `GameCaller`. For `sendto`, that means hooking `wsmock.dll`'s export when it is present.
- **`XInputGetState` is already MinHook-hooked** for the seat-menu button filter (`seat_input.cpp:180-188`, installed `:232-235` via `GetProcAddress`). The same rule as DiRT2VR applies: an IAT hook chains over it; do not MinHook the export a second time.
- **Install** in `dirt3vr::ObserveCreation` (`src/diagnostics.cpp:307-338`), following the pattern `if(state.supported && Rumble::Requested()) Rumble::Install(Log);`.
- **Logging:** `Log()` (`diagnostics.cpp:55`) writes `native-<pid>.log` only with `DIRT3VR_DIAGNOSTICS=1`. The same question as DiRT2VR: make sure player logs carry the rumble lines.
- **Native tests:** `tests/native/`, `CMakeLists.txt:58+`.

**Launcher** (VB.NET)
- Settings: `LauncherSettings` (`launcher/Core.vb:186`).
- Env vars: `InteractiveSession.StartInfo` (`InteractiveSession.vb:45-109`) and `DesktopStartupSession.StartInfo` (`DesktopStartupSession.vb:76-90`). Set them in both.
- **Motion staging:**
  - `ExperimentalFiles.Graphics()` (`ExperimentalFiles.vb:25-49`) builds the session graphics file. It is staged through `OwnedFileTransaction` (`Recovery.vb:95`), with `Recover` at `:475`.
  - `ExperimentalFiles.RestoreSessionValues` (`:141`) restores **only the attributes listed in `SessionValues` (`:94-98`)**. **Add the five `<motion>` attributes to both `Graphics()` and `SessionValues`**, or the player keeps the session's telemetry address after the game.
  - Careful: `ExperimentalFiles.vb:114` returns `Nothing` unless **every** `SessionValues` key is found in the file. Adding the `<motion>` keys there unconditionally would break the graphics staging for a file without `<motion>`. Keep motion separate, only when engine or braking rumble is on and the element exists, or handle the missing element explicitly.
- The existing rumble test is in `DrivingInputMonitor.vb:212` → `tools/driving-input/input.cpp:108-122`. It calls XInput from the launcher process, so the bridge hooks will not affect it.
- **Tests:** `tests/launcher/*.vb` (`DrivingInputTests.vb`, `SimHubTests.vb`; add own-mode cases with the SimHub exe there), `tests/*.py`, `tests/native/`.

---

## Order of work (per mod)

1. Capture the telemetry packet; confirm size and fields (A2). Confirm the game's `XInputSetState` cadence and target controller.
2. Bridge: settings parsing, hooks (A7), boost (A3), engine and braking (A4), in-use (A5), log (A8). Native tests.
3. Launcher: settings, sliders, help text (A9), motion staging with restore (A6), the settings passed to the bridge, the session-log note. Self-tests.
4. Verify on the game (A10). Ask the user to try a real controller.
5. Docs and changelog in the mod's own style. Follow that repo's release rules; ask before committing or pushing.
