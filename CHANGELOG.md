# Changelog

## 0.2.23

- **Possible fix for launch crashes with Meta's VR runtime.** With a Quest on Quest Link and Meta's own OpenXR runtime, the game could crash at launch, while SteamVR worked. The mod now starts VR in a different order on Meta's runtime, and so does **Show eye markers**. The session log also shows whether a crash happens while the VR session is being opened. Not yet confirmed on a real headset. If it still crashes, use SteamVR and report it with the session log.

## 0.2.22

- **The cockpit light works with Steam's overlay again.** Since the Steam update of 20 December, Steam's in-game overlay switched off the mod's **Cockpit light**, whatever you had chosen in Graphics → VR rendering. Parts of the cockpit in shade, in tunnels and in night races turned pure black again. The light now stays on with the overlay running, in the Steam and 2014 versions. Not yet checked in a headset.

## 0.2.21

- **No more leftover copies of the game.** After most Launch VR sessions, a 16 MB copy of the game's program file (`GRIDAutosport_avx.exe~RF….TMP`) stayed in the game folder, because Windows was still using it when the launcher put the original back. The launcher now deletes these copies once Windows releases them, including those left by earlier versions. It only deletes files it has verified as its own.
- **No more error when Windows is slow to release a VR file.** Sometimes Windows kept the VR renderer in use for more than 8 seconds after the game closed. The launcher then showed an error and finished cleaning up only at the next launch. It now restores the original files right away and deletes the VR file later.

## 0.2.20

- **A new launcher.** The launcher has a new window, with the same settings, careers and driving controls as before. Every page and section is in a list on the left. A column on the right shows what your next VR launch will use (picture size, headset, graphics preset and career) and how your last VR session ran. A flag at the bottom shows the launcher's state: green for ready, yellow when something needs your attention, red after a failed launch and chequered after a finished session.
- **The old launcher is still there.** The previous window stays as the **Classic launcher**. Switch between them in Settings → Launcher preferences (Advanced view); your settings stay the same. If the new window cannot open on your PC, Classic opens instead and says why. Classic's **Modern interface** switch is now called **Red style**.
- **Keyboard, screen readers and small screens.** Every part of the new launcher works from the keyboard, status changes are announced to screen readers, and its windows fit small and high-DPI screens. Not yet tried with a real screen reader.
- **Larger download.** The installer grows from 41 to about 57 MB, because it now includes what the new window needs.

## 0.2.19

- **Menus fit the screen.** Menus around a race, such as the paddock, vehicle tuning, upgrades and results, could run past the edges of the VR screen at some game resolutions, hiding options such as Replay. They now fit at any resolution. Loading cards are also easier to read at high resolutions.
- **Cleaner, steadier flat screen.** On the flat VR screen (loading, race menus, results and pre-race shots), thin lines and text shimmered even with anti-aliasing on. The picture is now scaled properly for your headset, and the scene behind the menus no longer moves with your head.
- **Replays start in 3D.** Replays used to start on the flat screen and could take 20 seconds or more to switch to 3D. They now start in 3D and stay in 3D from every camera. After an instant replay, the race also continues in 3D right away.

## 0.2.18

- **Game folders outside Steam.** You can now select a folder with the original Steam executable and start it directly on desktop or in VR. The game itself may still require Steam. Registered Steam installations launch through Steam as before.
- **Modified game executables.** The launcher now starts recognized modified copies directly, even inside a Steam library.
- **Automatic cleanup.** The launcher keeps all sessions and headset logs from the last 7 days and at least the newest 5 of each. It deletes older sessions without creating ZIPs once it verifies that the game files were restored. Recovery backups, saves and settings stay untouched.
- **Update downloads.** The launcher removes verified installers over 24 hours old once the same or a newer version is installed. It also clears abandoned update downloads after 24 hours.
- **Easier access to logs.** **Open logs** opens your latest session. In **Advanced → Settings**, use **Diagnostics → Log history** for older sessions or **Headset check → Headset logs** for OpenXR checks.

## 0.2.17

- **D-BOX motion rigs move again.** 0.2.16's engine and braking rumble took over the game's motion output for every launcher session, so a D-BOX rig stopped moving when the game was started from the launcher. With D-BOX's software installed, the launcher now leaves that output as it is. Engine and braking rumble are then off, and the session log says why. Controller rumble strength still works. Not yet tried with a D-BOX rig.
- **Clearer message when the game folder is refused.** If you choose a GRID Autosport folder that Steam did not install the game in, the launcher and installer now say why: the folder is outside a Steam library, Steam has no record of the game in that library, or the folder was renamed. They also say what to do, and if Steam has the game in another folder, they name it so you can choose it.

## 0.2.16

- **Stronger controller rumble.** GRID Autosport's own rumble on an Xbox controller is weak: you mostly feel hard hits, and hardly kerbs, gravel or scrapes. The new Controls → Driving → Force feedback → **Controller rumble** (300% by default) makes weak rumble about three times stronger, while strong rumble rises towards full, so crashes still stand out. Set it to 100% for the game's own rumble. Works in Launch VR, and in Practice / Race on the desktop.
- **Engine and braking rumble.** GRID Autosport has no controller rumble for the engine while you drive, or for braking. Two new sliders next to Controller rumble add them: **Engine** (40% by default) hums with the revs and pulses on the rev limiter, and **Braking** (60%) rumbles as you brake at speed, with a fast pulse when a wheel locks or ABS works. Set either to 0% to turn it off. They only go to a controller you are driving with, so an idle controller stays quiet when you use a keyboard or wheel. They use the game's motion telemetry, which the launcher turns on for the session and keeps on your PC. If you already send telemetry to SimHub or another app with extradata 3, it is read on its way and still sent. Launch VR, and Practice / Race on the desktop. Not yet tried on a real controller.
- **Rumble in the session log.** The session log now records the rumble the game sends to each controller, for reports of weak or missing rumble.

## 0.2.15

- **Steadier cockpit steering wheel.** As you drive, the game adds its own corrections to the steering wheel's animation in the cockpit, up to half its lock either way, so the wheel and the driver's hands shake. The wheel now follows your steering alone, still smoothed as the game smooths it. Handling and force feedback are unchanged. It works with every Cockpit wheel choice, in the Steam and 2014 versions. To bring back the game's own animation, turn off Controls → Driving → **Steering corrections → Remove artificial corrections**. VR launches only. Not yet checked with a real wheel in a headset.

## 0.2.14

- **Cockpit steering wheel in the 2014 version.** Controls → Driving → **Cockpit steering wheel** (Hide driver and Follow) now also works when you play the 2014 version of GRID Autosport, not only the Steam version.

## 0.2.13

- **The cockpit steering wheel turns as far as yours.** The game turns the steering wheel in the cockpit about 90° each way at full lock, whatever your wheel's rotation: with a 900° wheel, yours turned five times as far as the one you see. Controls → Driving → **Cockpit steering wheel** can now turn it as far as your own wheel. Choose **Hide driver** or **Follow**, and set **Your wheel's rotation** to the rotation in your wheel's driver software (G HUB, Fanatec, Thrustmaster), lock to lock. Hide driver hides the driver while you are in the cockpit view and turns the wheel as far as yours. Follow keeps the driver: the wheel turns with yours, degree for degree, up to the game's full lock, and stays there as you turn further, so small corrections match your hands and the driver's arms never tangle. **Default** keeps the game's own wheel. VR launches of the Steam version.

## 0.2.12

- **Wheel with its own shifter or pedals.** A Thrustmaster T300 RS or T500 RS with the TH8A shifter, or a Fanatec ClubSport wheel base with ClubSport pedals, can now be bound together in Driving controls. Launch VR refused them with "Two bound devices map to the same game input preset"; both now go into the game's own preset for that pair, each device with its own bindings. Other setups are unchanged.

## 0.2.11

- **Flat screen.** Press **F6** while you play in VR to put the race on the flat screen in front of you, the one menus and loading screens use, for a view that looks wrong or uncomfortable in 3D; press it again to go back to VR. On the flat screen the picture stays still when you look around, like a monitor, and your seat position and cockpit light stay as they are. Change the key (or choose no key) under Controls → VR → **Keyboard shortcuts**, and add an Xbox controller or wheel button under **Controller / wheel buttons**. Nothing else changes: menus, loading screens and the pause menu work as before, and time on the flat screen is not counted in Last VR session.
- **The seat and HUD panel pauses the race.** Opening the in-game seat / HUD panel in a single-player race now pauses the race, without the pause menu, so you can set up your seat in a new car without restarting the race; saving or cancelling carries on. While paused the cockpit stays in 3D and follows your head, so you see each change as you make it. Online races keep running.
- **Yellow stays yellow.** Since 0.2.1 the sharper texture filtering in VR also reached the game's colour grading: bright yellows turned green and brake lights went darker, on yellow cars, road lines and trackside banners, most visible in city races. Texture filtering (Graphics → VR rendering) now sharpens only the track, car and scenery textures, and the colours are the game's own again.
- **Shadows wherever you look.** The game fits its shadows to the narrow view of its own cockpit camera, not to what the headset shows. Looking out of a side window, or anywhere away from straight ahead, showed shadows with straight, wrong edges, such as your own car's shadow on the road, and sunlight inside the cabin where the roof should shade it. Shadows now cover the whole headset view, wherever you turn your head.

## 0.2.10

- **Place the HUD in the cockpit.** Graphics → VR HUD now has **Size** (10–200%), **Height** (−100 to +60 cm) and **Sideways** (±100 cm) next to **Distance**, which now goes as close as 0.15 m. Made small and brought close, just in front of the dashboard or wheel, the HUD looks like part of the cockpit. In the game, open the seat panel in the cockpit and switch to its HUD page to place it live (keyboard: **Tab**, then **H**; Xbox controller: **left stick click**, then **X**): up / down height, back / forward closer and further, sideways left / right, smaller / larger, and save. One placement is used for every car, and the HUD moves as a whole. With Follow view on, the HUD follows your head as before.
- **Seat and HUD panel by controller and wheel.** The in-game seat / HUD panel now works with an Xbox controller too: **left stick click** opens it, the **D-pad** moves the seat or HUD, **LB / RB** move it sideways, **LT / RT** size the HUD, **X** switches between seat and HUD, **A** saves, **B** cancels and **Y** resets. Held, the moves repeat. While the panel is open the game does not see the controller. Controls → Seat → **Panel controls** sets every key and button per device: keyboard, Xbox controller and wheel, all working at once. **Wheel D-pad to move** binds a connected wheel's D-pad; other wheel buttons can be bound to any action (they still reach the game, so pick spare ones).
- **Field of view.** Graphics → VR rendering → **Field of view** trims the edges of your view while you drive and renders a proportionally smaller picture, for more performance: at 70% the game draws about half the pixels. Objects keep their normal size, and the trimmed edges stay black. **Crop** trims **All edges** (default) or only the **Top and bottom (helmet)**, keeping the full width like a helmet visor. It goes from 100% (the default, the headset's full view) down to 10%; 50% is marked as the suggested minimum. Menus, loading screens and videos keep their full screen. The HUD keeps its place; if its edges fall in the trimmed area, make it smaller under Graphics → VR HUD → **Size**. **Next VR launch** shows the smaller render size, and **Recommend for this PC** takes the field of view into account.

## 0.2.9

- **Brighter cockpit in day races.** The cockpit brightness fix from night races now works in day races too: the parts of the cockpit in shade, and the whole cockpit in a tunnel, stay visible instead of turning pure black, while sunlit parts look as before. It is on by default, also when you update. Graphics → VR rendering → **Cockpit light** is now a choice: **Always** (default), **At night** (night races only, as in 0.2.8) or **Off** (the game's own cockpit).
- **Smaller data folder.** The launcher now removes session logs older than 30 days (the 20 newest always stay) and downloaded update installers once they are installed. Settings, profiles and the cockpit texture pack are not touched.

## 0.2.8

- **Modified copies of the game, untested.** Patched or repackaged copies of the Steam or 2014 game are now allowed to try VR, with a warning that they weren't tested. Career profiles still need the unmodified Steam version.

## 0.2.7

- **Career saves with a wheel.** With a wheel the game has no preset of its own for (Logitech G29 and G920, Fanatec wheel bases and others) and launcher driving bindings on, the game could not save at all: a new career showed "autosave will be disabled… Continue anyway?", and choosing No brought the same question back, flickering between its choices. Races played were lost. The launcher now gives such a wheel its bindings in a way the game saves with, the wheel works in the menus with its D-pad and buttons, and a new career's first race already uses your launcher bindings.
- **Car list.** CARS.txt beside the launcher lists every car by name with the code the game's files use for it (its `cars\models` folder), its discipline and its file in the optional cockpit texture pack, so a car is easy to find for editing.

## 0.2.6

- **Career profiles.** The new **Profile** tab keeps separate GRID Autosport careers, as in GRID2VR: **Create new profile…** starts a fresh career or a copy of your current one, and **Use this profile** picks the one every launch uses, Launch VR and Launch on the desktop alike. A profile's saves stay in the launcher's own folder on this PC; your normal Steam career (and its Steam Cloud copy) is not touched and comes back when you choose **Current game career**. A fresh profile opens the game's Load Saved Data screen with no save: choose **Start new game**. With a profile selected, Launch on the desktop with Normal also starts through the launcher, which keeps the profile's saves; Practice and Race never save. Profiles need the Steam version of the game. Each career's **Progress** shows its completed career and online races, read from the game's own save (the count on its Load Saved Data screen); a race counts once you reach the paddock after it. **Create new profile… → 100% complete career** copies your current career and completes it: every championship and cup won, also with Ravenwest (platinum on the Awards screens), every Ravenwest and level milestone award, and every discipline at the top level, which opens the GRID Grand Slam, Masters Trophy and Legends Series. Your current season and settings come along unchanged. It needs the Steam version and a career the game has saved at least once.
- **Desktop graphics settings, VSync on.** **Graphics → Desktop** sets VSync (on by default), anti-aliasing and fullscreen or window for **Launch** on the desktop, Normal and Practice / Race. The launcher writes them into the game's own graphics settings just before the desktop launch, so the game no longer starts on the desktop without VSync after a VR session. **Launch VR** always runs without VSync, so the headset, not the monitor, sets the frame rate, and puts your own settings back afterwards.
- **Race results stay on the VR screen.** In a Normal VR launch, after a race the results, the driver and team standings and the paddock menu jumped off the VR screen whenever the game cut to one of its replay cameras: they were then drawn across your whole view, twice their size and fixed to your head, with their edges out of sight. After a race they now stay on the VR screen until the next race starts. Career progress is saved after those screens, once you reach the paddock, so click through them before you quit.
- **Every pause screen fits the VR screen.** In a race, the pause menu's own list fitted the screen, but the screens it opens (Options and its Controls screens, Rules, Difficulty and the confirmation dialogs) were drawn too large and cut off at both sides and the bottom. Every pause screen now shows whole, at any game resolution.

## 0.2.5

- **Difficulty in Practice and Race.** Practice and Race load no save profile, and the game set up the player's car there as a computer-controlled one: your car drove with ABS only, and the game's Difficulty screen in the pause menu changed nothing. Your car now gets the game's difficulty settings (by default Medium AI, automatic transmission, ABS and traction control, full damage and 5 flashbacks). **Launcher → Difficulty** starts Practice and Race with your own transmission (automatic, manual, H-pattern shifter, with clutch), AI difficulty, damage, flashbacks and assists (ABS, traction control, stability control, cornering and steering assist), and the pause menu's Difficulty screen shows them; a change made there applies when the game restarts the event for it. Normal launches keep the difficulty from your save profile.
- **Night Practice and Race.** **Launcher → Session → Time of day** (also on Quick start) runs Practice and Race at night on the routes the game has a night version of: most routes at Algarve, Austin, Brands Hatch, Hockenheim, Mont-Tremblant, Okutama, Sepang, Spa-Francorchamps and Yas Marina. It is available when such a route is chosen; other routes run by day, and the session summary says so.
- **A visible cockpit at night.** In night races the inside of the car was pitch black wherever no outside light reached it: the dashboard, the steering wheel, your arms and the seats. The game's interior lighting cuts everything below a fixed brightness to black for its helmet camera, and at night almost the whole cabin is below it. **Graphics → VR rendering → Cockpit light at night** (on by default) removes that cut at night and adds a little light, so the cabin stays faintly visible in the light of the night around you. Daytime races are unchanged.
- **Driving controls work in Normal launches.** In a Normal VR launch the game applied the controls saved in your profile after Press Start, so the controller and wheel bindings from Driving controls did nothing there (they worked only in Practice and Race). They now apply in Normal launches too, from the first race on, for that session only: the controls saved in your profile are kept as they are, and the game's own saves keep them even while the launcher's bindings are in use (changes made in the game's Controls screen during such a session are not saved). Keyboard bindings still apply in Practice and Race only.
- **Your controller on the Practice and Race loading screen.** The loading screen before Practice and Race showed Enter as its continue button and took only Enter: the launcher made your controller or wheel the player's only once loading was over. It now does so as loading starts, so the screen's button is your controller's.
- **Menus stay after a race.** In a Normal VR launch the race results, the paddock area and the menus after them were blank again once you left a race (Return to paddock area, the finish, or back to the main menu). 0.2.4 removed the grey bar whenever the game showed a car through the race camera, and after a race the game does that under the results and behind the menus too. The bar is now removed only while you drive in a race, on your own cameras (chase, bumper, bonnet, dashboard and the driver's view, and looking back or to the side from them).
- **No more team-mate radio on every shift.** A button bound to Gear Up or Gear Down in Driving controls could also stay on a team radio action: the Xbox preset puts Team orders on RB and LB, and a wheel the game has no preset for (Logitech G29 and G920, Fanatec DD and others) kept the game's gamepad defaults, team orders and Clutch, on its shift paddles. Every shift then had the race engineer say "I've asked your teammate...". A button you bind to a driving action now leaves any other driving or team radio action on that controller, as the game's own control settings do, and bindings saved earlier keep the driving action. Menu and replay controls still share buttons with driving.

## 0.2.4

- **Controllers checked before launch.** Launch VR, and Launch with Practice or Race, now check that the wheels and other controllers in Driving controls are connected. If Windows has given a wheel a new identity (after a driver or G HUB update, another USB port or a reinstall), its bindings and controller recenter button follow it, and the launcher says so. If a bound controller is missing, or now reports as another model (as after switching a wheel's compatibility mode), the launcher names it and asks before starting a session in which its bindings would do nothing.
- **Sharp image for the whole session.** With the game set to fullscreen, anything that took focus from the game during a session (another window, the VR streamer, Alt+Tab) made Windows drop it out of fullscreen. The game then switched to a small 800x600 window, and the headset image dropped to a fraction of its resolution for the rest of the session, often a few seconds into a race. VR launches now run the game in a window of the same size, which keeps full resolution whatever has focus. Your own display settings are restored afterwards.
- **The VR screen is closer by default.** The screen for videos, loading and menus now starts at 1.5 m (Graphics → VR screen → Distance), the nearest setting. A distance you saved earlier is kept.
- **Menus are back in Normal launches.** 0.2.3's fix for the grey bar while racing also hid the game's menus in a Normal VR launch, so the main menu and every screen before the race were blank in the headset. The bar is now removed only while you drive, and the menus show again.

## 0.2.3

- **Practice and Race on the desktop.** **Launch** now starts the chosen Practice or Race on the desktop too, with your car, track, laps and opponents, and your controller or wheel already in charge. The launcher adds its session files for the run and restores the original files when the game exits, as for VR. With **Normal**, Launch still starts the unmodified game.
- **The 2014 GRIDAutosport.exe is no longer changed.** For the 2014 version the launcher now leaves GRIDAutosport.exe exactly as it is and puts the VR renderer beside it as d3d11.dll for the session, removing it afterwards. Some copies of the 2014 version refused to start once the executable was changed (Windows reported error 0xc0000142). If the game folder already has a d3d11.dll from another mod, such as ReShade, the launcher asks you to move it first. The Steam version is unchanged.
- **No more launcher error as VR starts.** The launcher could show an error ("Cannot access a disposed object. Object name: 'Icon'") just as VR started, when the game changed the display mode while the launch progress window was closing. VR itself kept running.
- **No grey bar at the bottom of the view.** With the game set to a widescreen resolution (most monitors), a dark band with a grey bar, left over from the loading screen, covered the bottom of the view while driving in VR. It is gone.
- **The pause menu is readable at any game resolution.** With a widescreen game resolution, the in-race pause menu was shrunk into a thin strip above a large dark panel. It now fills the screen as intended.
- **Continue from the pause menu.** In Practice and Race the pause menu had no Continue, so you could only restart or quit. It now has **Continue** (and **Options**), as in the rest of the game. Choose Continue to return to the race; Esc or Back still does not close the menu.

## 0.2.2

- **No more shadow stripes on buildings.** With the sun behind you, sunlit walls showed dark stripes that changed as you turned your head. The game keeps the scene's depth in 16 bits, too coarse for the cockpit camera's close near plane, so its shadows misjudged where walls are. VR now keeps the scene's depth in 32 bits.
- **The 2014 GRIDAutosport.exe works too.** Besides the Steam version, the launcher now accepts GRIDAutosport.exe 1.0.103.1840 from 2014 in any folder, starts it directly instead of through Steam, and the VR renderer supports it with all the same features. When a chosen folder is not usable, the launcher says why.

## 0.2.1

- **Colors in VR no longer look washed out.** The headset now shows the game's colors as a monitor does, with full contrast and dark shadows. **Graphics → VR rendering → Classic colors** keeps the lighter look of 0.2.0 and earlier if you prefer it.
- **Sharper textures at an angle.** VR launches use 16x anisotropic filtering instead of the game's mostly 4x. **Graphics → VR rendering → Texture filtering** also offers **16x and steadier distance** or the game's own filtering.
- **The view no longer skews when you brake.** With launcher driving controls, the game's own default look mappings stayed on wheel axes, so on many wheels (Logitech G29 and G920, Fanatec Clubsport and others) the brake or clutch pedal also moved the view. Look actions you have not bound now lose any input you bound for driving and, on wheels and pedals, every axis; look buttons stay. In presets for a wheel base with separate pedals, a binding now applies only to the device you bound it on.
- **Performance display.** Settings → Diagnostics → Performance display shows a small panel below your view in the headset: frames per second against the headset's refresh rate (amber while below it) and how busy your graphics card is. Off by default.
- **Diagnostic logging.** Settings → Diagnostics → Diagnostic logging adds troubleshooting detail to the session logs (the frame rate and GPU usage each second, and a summary of your PC and VR runtime) for bug reports. Off by default; **Open logs** shows the files.

Known issue: with the sun behind you, shadows on buildings change shape as you move your head. The game refits its shadows to the view every frame; a fix is being worked on.

## 0.2.0

- **Graphics presets for VR.** Graphics → Graphics preset picks the game's own presets (Ultra Low to Ultra), **VR Balanced** (High with Medium crowd and VR anti-aliasing Off) or **Potato / Low-End** (Ultra Low, anti-aliasing Off, 70% render scale), with every quality setting of the game's Graphics menu under Quality settings and **VR anti-aliasing** beside them. **Game settings** (the default) keeps the quality you chose in the game. A preset applies to VR launches only: the launcher sets it in the game's graphics settings for the session and puts yours back afterwards.
- **Recommend for this PC** suggests a preset and VR render scale from your graphics card and headset, or from your last VR session, with **Undo preset**. **Last VR session** shows the frame rate measured while driving against the headset's rate.
- **Launch progress.** Launch VR shows a small window with each step (checking the headset, preparing the game files, Steam starting the game, loading, waiting for the headset) until VR is running, and the reason when VR cannot start. It does not take focus from the game, and **Hide** lets the launch continue. The launcher's status line follows the session too.
- **Simple and Advanced views.** **Simple** (beside **?**) shows the essentials on one Quick start page: Play (runtime, launch mode and the session), Performance (graphics preset, Recommend, VR render scale) and Controls & comfort (recenter key, driving controls, HUD, seat adjustment). **Advanced** shows every tab, after a confirmation. Both edit the same settings, and switching never changes or saves one. New installations start in Simple; existing settings open in Advanced.

## 0.1.1

- **VR runtime.** Settings → Paths and runtime → VR runtime chooses OpenXR (system Default, this PC's 32-bit OpenXR runtime), VDXR or SteamVR for the headset check and the VR session, without changing the system default.
- **Pause menu in Practice and Race.** Esc, or Start on a controller, opens the game's pause menu, with Restart and Quit; Quit now closes the VR session cleanly before the game exits.
- **Skip intro / logos.** Settings → Paths and runtime → Skip intro / logos skips the two startup logo videos when the game starts in VR.
- **Force feedback.** Controls → Driving → Force feedback ("Use launcher force feedback", off by default) sets Wheel weight, Strength and Vibration for the force the game sends to your wheel in VR; 100% is the game's own force.
- **OpenXR add-ons that stop VR from starting** ([#1](https://github.com/preseznik/GRIDAutosportVR/issues/1)). An add-on layer such as ReShade or OpenXR OBS Mirror without a working 32-bit library stopped the headset check ("The 32-bit OpenXR probe failed with exit code 1"). Launch VR now names the layer and offers **Disable and retry**, for GRID Autosport VR only; the choice can be remembered and undone under Settings → VR compatibility.

## 0.1.0

First release of GRID Autosport VR.

- Native stereo VR with head tracking through a 32-bit OpenXR runtime (Virtual Desktop VDXR tested on a Quest 3).
- Normal, Practice and Race launches, with car, track, laps and AI opponents.
- Cockpit start, per-car seat adjustment with an in-game seat panel, and full detail on nearby opponents.
- VR render scale, VR HUD options and a seated screen for videos, loading, menus and intro shots.
- Custom driving controls with force feedback, and keyboard, controller or wheel recenter bindings.
- Optional redrawn cockpit textures for 79 cars, downloaded from the launcher.
- A red modern interface, Help / About and verified GitHub updates; original game files are restored after each session.

Requires the Steam GRID Autosport (AVX executable, build 4011980). No game files or saves are included. Practice and Race have no pause menu (use End session), and the pre-race intro's info panel is cut at the left (Intro shots in 3D hides it). Report issues with the session logs.
