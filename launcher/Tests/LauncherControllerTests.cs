using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace GRIDAutosportVR;

// The launcher without a window (LauncherController, LauncherActions, ShortcutCapture): a stand-in view,
// a fake Steam library, and short cmd.exe processes in place of the session supervisor and the probe.
// The Classic window then shows and saves every launcher choice.
internal static class LauncherControllerTests
{
    private static Action<bool, string>? report;
    private static void Check(bool value, string? detail = null, [CallerArgumentExpression(nameof(value))] string? expression = null, [CallerLineNumber] int line = 0) =>
        report!(value, $"Launcher controller, line {line}: {detail ?? expression}");

    private sealed class Progress : ILaunchProgress
    {
        public List<LaunchProgress> Steps { get; } = [];
        public bool Closed { get; private set; }
        public void DisplayProgress(LaunchProgress update) { Steps.Add(update); if (update.Finished) Closed = true; }
        public void Close() => Closed = true;
    }

    private sealed class View : ILauncherView
    {
        public LauncherController Launcher { get; }
        public List<string> Notices { get; } = [];
        public List<string> Statuses { get; } = [];
        public List<Progress> Windows { get; } = [];
        public Queue<VrLayerRecoveryChoice> LayerAnswers { get; } = [];
        public List<string[]> Started { get; } = [];
        public TexturePackResult TextureResult { get; set; } = new(true);
        public int Ended { get; private set; }
        public Action<LauncherActions>? OnState { get; set; }

        public Choices Choices { get; set; } = new();
        public string Notice { get => Notices.LastOrDefault() ?? ""; set => Notices.Add(value); }
        public bool CapturingShortcut { get; set; }
        public bool IsClosed { get; set; }
        public nint WindowHandle => 0;

        // Each process the launcher would start is a cmd.exe with the next command; none is left: it does not start.
        public View(string? game, string? probe, string? renderer, params string[] commands)
        {
            Launcher = new(this, game, probe, renderer);
            var next = 0;
            Launcher.StartProcess = start =>
            {
                Started.Add([Path.GetFileName(start.FileName), .. start.ArgumentList]);
                if (next >= commands.Length) return null;
                var command = commands[next++];
                if (OnStart is { } ready) ready(start);
                var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c " + command)
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true })!;
                Running?.Invoke(process);
                return process;
            };
        }
        public Action<ProcessStartInfo>? OnStart { get; set; }
        public Action<Process>? Running { get; set; }

        public void StateChanged() { var actions = Launcher.Actions(); if (Statuses.LastOrDefault() != actions.Status) Statuses.Add(actions.Status); OnState?.Invoke(actions); }
        public void ShowChoices(Choices choices) => Choices = choices;
        public void ShowCatalog(ContentCatalog catalog) { }
        public void ShowHudPlacement(HudPlacement hud) => Choices = Choices.WithHud(hud);
        public void ShowDeviceButtons(DrivingBinding? recenter, DrivingBinding? flatScreen) => Choices = Choices with { RecenterDevice = recenter, FlatDevice = flatScreen };
        public void ShowHeadset() { }
        public void SessionEnded() => ++Ended;
        public ILaunchProgress OpenLaunchProgress() { Windows.Add(new()); return Windows[^1]; }
        public bool ConfirmMissingControllers(string question) => throw new InvalidOperationException("No controllers are bound in these tests.");
        public VrLayerRecoveryChoice ConfirmLayerRecovery(VrLayerRecovery recovery) => LayerAnswers.Dequeue();
        public TexturePackResult InstallCockpitTextures(CockpitPackCatalog pack, string? localZip) => TextureResult;
        public UnsavedAnswer? Unsaved { get; set; }
        public List<bool> Remembered { get; } = [];
        public Exception? CannotRemember { get; set; }
        public UnsavedAnswer AskAboutUnsaved() => Unsaved ?? throw new InvalidOperationException("Nothing was unsaved.");
        public void RememberLauncher(bool classic) { if (CannotRemember is { } error) throw error; Remembered.Add(classic); }
        public void CloseForOther() => IsClosed = true;
    }

    // Off the test's own thread, whose message loop is not running.
    private static void Wait(Func<Task> action) => Task.Run(action).GetAwaiter().GetResult();

    internal static void Run(string data, string game, Action<bool, string> check)
    {
        report = check;
        // Each part starts, and the tests after these too, without files another one saved.
        foreach (var part in new Action[] { () => States(game), Settings, () => Sessions(game), () => Layers(game), () => Desktop(game), () => Recovery(game), () => Headset(data, game),
            () => Textures(game), Shortcuts, PanelButtons, () => Switching(game) })
        {
            part();
            foreach (var file in new[] { LauncherSettings.SettingsPath, LauncherSettings.WindowPath, HudPlacementFile.FilePath, VrLaunchStatus.StorePath, VrApiLayers.RecoveryPath, HeadsetResolution.StorePath }) File.Delete(file);
        }
    }

    private const string RestoreNote = "the launcher then restores the original game files.";

    private static void States(string game)
    {
        var none = new View(null, null, null);
        none.Launcher.Open();
        Check(none.Launcher.Actions() is { Idle: true, Editable: true, LaunchDesktop: false, LaunchVr: false, Save: false, Recover: false, SessionRunning: false, EndSession: false, CheckHeadset: false,
            Event: false, Camera: false, Seat: false, DrivingControls: true, ChangeProfile: true, Status: "Choose your GRID Autosport folder in Settings → Paths and runtime." });

        var installed = new View(game, null, null);
        installed.Launcher.Open();
        const string renderer = @"The launcher package is missing renderer\gasxr.dll.";
        Check(installed.Launcher.Catalog.Cars.Count > 0 && installed.Launcher.Catalog.Tracks.Count > 0);
        Check(installed.Launcher.Actions() is { LaunchDesktop: true, DesktopDescription: "Start the unmodified game on the desktop.", LaunchVr: false, VrDescription: renderer, Status: renderer, Seat: true,
            Event: false, TimeOfDay: false, Opponents: false });
        installed.Choices = installed.Choices with { LaunchMode = "Practice", Track = "circuits/spa_francorchamps/route_10" };
        Check(installed.Launcher.Actions() is { LaunchDesktop: false, DesktopDescription: renderer, Save: true, Event: true, TimeOfDay: true, Camera: true, Opponents: false });
        installed.Choices = installed.Choices with { LaunchMode = "Race", Track = "circuits/bathurst/route_0" };
        Check(installed.Launcher.Actions() is { Event: true, TimeOfDay: false, Opponents: true });
        installed.CapturingShortcut = true;
        Check(installed.Launcher.Actions() is { Idle: false, Editable: true, Seat: true, Event: false, Camera: false, Save: false, LaunchDesktop: false, ChangeProfile: false });

        // An event that is not installed, and the discipline note.
        var catalog = new ContentCatalog([new("sls", "SLS", "Endurance", ["user"]), new("r8l", "R8", "Endurance", ["user"]), new("f3a", "F3", "Open Wheel", ["user"]), new("odd", "Odd", "Other", ["user"]), new("od2", "Odd 2", "Other", ["user"])],
            [new(RaceSession.DefaultTrack, "cities", "san_francisco", "route_0", "San Francisco")]);
        var race = new Choices(LaunchMode: "Race", OpponentCars: "class");
        Check(LauncherActions.SessionProblem(race, catalog) is null && LauncherActions.SessionProblem(new(), ContentCatalog.Empty) is null);
        Check(LauncherActions.SessionProblem(race, ContentCatalog.Empty) == "No installed cars or tracks were found for Practice or Race.");
        Check(LauncherActions.SessionProblem(race with { Car = "zzz" }, catalog) == "Choose a car: zzz is not installed.");
        Check(LauncherActions.SessionProblem(race with { Track = "circuits/x/route_0" }, catalog) == "Choose a track: circuits/x/route_0 is not installed.");
        installed.Launcher.UseCatalog(catalog);
        string Summary(Choices choices) { installed.Choices = choices; return installed.Launcher.Actions().SessionSummary; }
        Check(Summary(race).EndsWith(" Discipline: Endurance."), Summary(race));
        foreach (var alone in new[] { ("f3a", "Open Wheel"), ("odd", "Other") })
            Check(Summary(race with { Car = alone.Item1 }).EndsWith($" Discipline: {alone.Item2}; no other installed car shares it, so opponents use your car."), Summary(race with { Car = alone.Item1 }));
        Check(!Summary(race with { OpponentCars = "same" }).Contains("Discipline") && !Summary(race with { LaunchMode = "Practice" }).Contains("Discipline"));
    }

    private static void Settings()
    {
        var view = new View(null, null, null);
        view.Launcher.Open();
        view.Choices = view.Choices with { SkipIntro = true };
        view.Launcher.ChoiceEdited();
        Check(view.Notice == "Unsaved changes. Save settings or launch to keep them." && view.Launcher.Actions().Save);
        view.Choices = view.Choices with { SkipIntro = false };
        view.Launcher.ChoiceEdited();
        Check(view.Notice == "" && !view.Launcher.Actions().Save);
        view.Notice = "Kept."; view.Launcher.ChoiceEdited();
        Check(view.Notice == "Kept.");
        view.Choices = view.Choices with { SkipIntro = true };
        Check(view.Launcher.SaveChoices(true) && view.Notice == "Settings saved for the next launch." && view.Launcher.Saved.SkipIntro && LauncherSettings.Load().SkipIntro);
        view.Launcher.RestoreDefaults();
        Check(view.Choices == new Choices() && view.Notice == "Launcher defaults restored. Save settings or launch to keep them." && view.Launcher.Actions().Save);

        // The cockpit's HUD page saved a placement: shown and taken as saved, unless the HUD has unsaved changes.
        view.Launcher.SaveChoices(false);
        void Placed(HudPlacement hud, int minutes) { HudPlacementFile.Write(hud); File.SetLastWriteTimeUtc(HudPlacementFile.FilePath, DateTime.UtcNow.AddMinutes(minutes)); }
        view.Choices = view.Choices with { ClassicColor = true };
        Placed(new(2m, 80, 5, -10), 1);
        view.Notice = "Kept."; view.Launcher.ReloadHudPlacement();
        Check(view.Choices.Hud == new HudPlacement(2m, 80, 5, -10) && view.Choices.ClassicColor && view.Launcher.Saved.Hud == view.Choices.Hud && view.Notice == "Kept.");
        view.Choices = view.Choices with { ClassicColor = false };
        Placed(new(3m, 80, 5, -10), 2); view.Launcher.ReloadHudPlacement();
        Check(view.Choices.HudDistance == 3m && view.Notice == "HUD placement from the cockpit loaded." && view.Choices == view.Launcher.Saved);
        view.Choices = view.Choices with { HudSize = 120 };
        Placed(new(4m, 80, 5, -10), 3); view.Launcher.ReloadHudPlacement();
        Check(view.Choices is { HudDistance: 3m, HudSize: 120 });
    }

    private static void Sessions(string game)
    {
        // A VR session that runs and ends: the supervisor's status is followed while it runs.
        var view = new View(game, null, null, "ping -n 3 127.0.0.1 >nul");
        view.Launcher.Open();
        view.Choices = view.Choices with { ClassicColor = true };
        view.Running = process => File.WriteAllText(VrLaunchStatus.StorePath, JsonSerializer.Serialize(new VrLaunchStatus(process.Id, process.StartTime.ToUniversalTime(), VrLaunchStatus.Running, "VR is running.")));
        LauncherActions? during = null; string? ending = null;
        Task? end = null;
        view.OnState = actions =>
        {
            if (view.Launcher.LaunchStatus is not { Stage: VrLaunchStatus.Running } || during is not null) return;
            during = actions;
            end = Task.Run(async () => { await view.Launcher.EndSessionAsync(); ending = view.Notices.FirstOrDefault(n => n.Contains("not running yet")); });
        };
        Wait(view.Launcher.LaunchVrAsync);
        end?.GetAwaiter().GetResult();
        Check(view.Started.Single().SequenceEqual(["GRIDAutosportVR.exe", "--play-vr", "--game-dir", game]), string.Join(' ', view.Started.SelectMany(s => s)));
        Check(during is { SessionRunning: true, EndSession: true, Idle: false, Editable: false, DrivingControls: false, LaunchVr: false, LaunchDesktop: false, Save: false, Recover: false, Seat: false, ChangeProfile: false,
            Status: "VR active · OpenXR (system Default). VR session in progress. Quit the game normally, or choose End session; " + RestoreNote }, during?.Status);
        Check(ending == "GRID Autosport is not running yet. The session ends when the launch times out.", ending);
        Check(view.Notices.Any(n => n == "Checking the headset before starting the game. Put on your headset. Press F10 in the game to recenter, F6 for the flat screen and back."));
        Check(view.Notice == "VR session ended. Original game files restored." && view.Ended == 1 && view.Launcher is { Supervising: false, Busy: false, LaunchStatus: null }, view.Notice);
        Check(view.Windows.Single() is { Closed: true } window && window.Steps[0] == new LaunchProgress("Checking the headset…") && window.Steps.Contains(new("VR is running.", Finished: true)));
        Check(LauncherSettings.Load().ClassicColor && !view.Launcher.Actions().Save); // A launch saves.
        File.Delete(VrLaunchStatus.StorePath);

        // A supervisor that fails says why, or its exit code; the progress window keeps the reason.
        var failing = new View(game, null, null, "(echo Connect your headset. 1>&2) & exit 1", "exit 5");
        failing.Launcher.Open();
        Wait(failing.Launcher.LaunchVrAsync);
        Check(failing.Notice == "Connect your headset." && failing.Windows[0] is { Closed: false } reason && reason.Steps[^1] == new LaunchProgress("Connect your headset.", Failed: true), failing.Notice);
        Wait(failing.Launcher.LaunchVrAsync);
        Check(failing.Notice == "VR session exited with code 5." && failing.Ended == 2, failing.Notice);
        Wait(failing.Launcher.LaunchVrAsync);
        Check(failing.Notice == "The session supervisor did not start." && failing.Windows[2].Steps[^1].Failed && !failing.Launcher.Supervising);

        // A window closed during the session is left alone; nothing is launched without a game folder.
        var closed = new View(game, null, null, "exit 1");
        closed.Launcher.Open();
        closed.Running = _ => closed.IsClosed = true;
        Wait(closed.Launcher.LaunchVrAsync);
        Check(closed.Ended == 0 && !closed.Launcher.Supervising && closed.Notice.StartsWith("Checking the headset"));
        var none = new View(null, null, null, "exit 0");
        Wait(none.Launcher.LaunchVrAsync);
        Check(none.Started.Count == 0 && none.Windows.Count == 0);
        Check(new Choices(LaunchMode: "Race", FlatKey: 0) is var race && Launch(race).Notices.Any(n => n.StartsWith("Race: ") && n.EndsWith("Press F10 in the game to recenter.")));

        View Launch(Choices choices)
        {
            var one = new View(game, null, null, "exit 0");
            one.Launcher.Open(); one.Choices = choices;
            Wait(one.Launcher.LaunchVrAsync);
            return one;
        }
    }

    private static void Layers(string game)
    {
        var reshade = new VrLayerBypass("XR_APILAYER_reshade", @"C:\ReShade\reshade.json", new string('A', 64), @"C:\ReShade\ReShade64.dll", "DISABLE_XR_APILAYER_reshade");
        VrApiLayers.SaveRecovery(new("ReShade blocks VR.", [reshade], "report"));
        // Agreed and remembered: launched again with the layer named to the supervisor.
        var view = new View(game, null, null, "exit 3", "exit 0");
        view.Launcher.Open();
        view.LayerAnswers.Enqueue(new(true, true));
        Wait(view.Launcher.LaunchVrAsync);
        var encoded = VrApiLayers.Encode([reshade]);
        Check(view.Started.Count == 2 && view.Started[1][^4..].SequenceEqual([Installation.XrLayerBypassArgument, encoded, Installation.RememberXrLayersArgument, encoded]));
        Check(view.Notices.Contains("Review the VR compatibility prompt to continue…") && view.Notices.Contains("Checking the headset again with ReShade disabled for GRID Autosport VR…") &&
              view.Notice == "VR session ended. Original game files restored.", view.Notice);
        // Agreed for this launch only, and blocked again with no layer to offer.
        var once = new View(game, null, null, "exit 3", "(echo Still blocked. 1>&2) & exit 3");
        once.Launcher.Open();
        once.LayerAnswers.Enqueue(new(true, false));
        once.OnStart = _ => { if (once.Started.Count == 2) VrApiLayers.ClearRecovery(); };
        Wait(once.Launcher.LaunchVrAsync);
        Check(once.Started[1][^2..].SequenceEqual([Installation.XrLayerBypassArgument, encoded]) && once.Notice == "VR still could not start after disabling ReShade. Still blocked.", once.Notice);
        // Declined: nothing is disabled or launched.
        VrApiLayers.SaveRecovery(new("ReShade blocks VR.", [reshade], "report"));
        var declined = new View(game, null, null, "exit 3", "exit 0");
        declined.Launcher.Open();
        declined.LayerAnswers.Enqueue(new(false, false));
        Wait(declined.Launcher.LaunchVrAsync);
        Check(declined.Started.Count == 1 && declined.Notice == "VR launch cancelled. No OpenXR layer was disabled." && declined.Windows.Single().Closed && !declined.Launcher.Supervising);
        VrApiLayers.ClearRecovery();
    }

    private static void Desktop(string game)
    {
        var view = new View(game, null, null);
        view.Launcher.Open();
        try { VrPlaySession.EnsureIdle(); }
        catch (IOException)
        {
            // The game is running on this PC: its graphics settings are left alone and nothing starts.
            Wait(view.Launcher.LaunchDesktopAsync);
            Check(view.Started.Count == 0 && view.Notice.StartsWith("Close GRID Autosport"), view.Notice);
            Console.WriteLine("Desktop launch checks skipped (GRID Autosport is running).");
            return;
        }
        var config = File.ReadAllBytes(GraphicsCatalog.ConfigPath);
        try
        {
            // Normal is the unmodified game, with the desktop graphics set first.
            view.Choices = view.Choices with { DesktopVSync = false, DesktopMsaa = "off", DesktopDisplay = "window" };
            Wait(view.Launcher.LaunchDesktopAsync);
            Check(view.Started.Single() is not ["GRIDAutosportVR.exe", ..] && view.Notice == "Requested desktop launch." && view.Windows.Count == 0, view.Notice);
            Check(File.ReadAllBytes(GraphicsCatalog.ConfigPath).SequenceEqual(GraphicsCatalog.ApplyDesktop(config, false, "off", "window")) && !File.ReadAllBytes(GraphicsCatalog.ConfigPath).SequenceEqual(config));
            // Practice is a supervised session.
            var practice = new View(game, null, null, "exit 0");
            practice.Launcher.Open();
            practice.Choices = practice.Choices with { LaunchMode = "Practice" };
            string? status = null;
            practice.OnState = actions => { if (practice.Launcher.Supervising) status = actions.Status; };
            Wait(practice.Launcher.LaunchDesktopAsync);
            Check(practice.Started.Single().SequenceEqual(["GRIDAutosportVR.exe", "--play-desktop", "--game-dir", game]) && practice.Notice == "Session ended. Original game files restored.", practice.Notice);
            Check(status == "Practice in progress on the desktop. Pause in the game to restart or quit, or choose End session; " + RestoreNote && practice.Windows.Single().Steps[0].Message == "Preparing the game files…", status);
            Check(practice.Notices.Any(n => n.EndsWith(" The game starts on the desktop. Finish with Quit in the game's pause menu: " + RestoreNote)));
        }
        finally { File.WriteAllBytes(GraphicsCatalog.ConfigPath, config); }
    }

    private static void Recovery(string game)
    {
        var view = new View(game, null, null);
        view.Launcher.Open();
        Wait(view.Launcher.RecoverAsync);
        Check(view.Notice == "No VR session needed restoring." && !view.Launcher.Recovering);
        var lease = Path.Combine(game, Installation.PlayLease);
        File.WriteAllText(lease, "{}");
        try
        {
            var damaged = new View(game, null, null);
            damaged.Launcher.Open();
            Check(damaged.Launcher.RecoveryError is { Length: > 0 } error && damaged.Launcher.Actions() is { Recover: true, LaunchVr: false, LaunchDesktop: false, ChangeProfile: false } actions &&
                  actions.Status == "Restore original files needs attention: " + error && actions.VrDescription == error);
            Wait(damaged.Launcher.RecoverAsync);
            Check(damaged.Notice == damaged.Launcher.RecoveryError);
        }
        finally { File.Delete(lease); }

        // Choosing a folder: one without the game is refused and the current one kept.
        var choosing = new View(null, null, null);
        choosing.Launcher.Open();
        choosing.Launcher.ChooseGame(Path.GetTempPath());
        Check(choosing.Launcher.GameFolder is null && choosing.Notice == Installation.FolderProblem(Path.GetTempPath()));
        choosing.Launcher.ChooseGame(game);
        Check(choosing.Launcher.GameFolder == game && choosing.Launcher.Catalog.Cars.Count > 0 && choosing.Notice == "Game folder selected.", choosing.Notice);
    }

    private static void Headset(string data, string game)
    {
        var probe = Path.Combine(data, "stand-in-probe.exe");
        File.WriteAllBytes(probe, [0]);
        var view = new View(game, probe, null, "exit 0", "exit 2");
        view.Launcher.Open();
        LauncherActions? during = null;
        view.OnState = actions => during ??= view.Launcher.CheckingHeadset ? actions : null;
        view.OnStart = start => File.WriteAllLines(start.ArgumentList[^1], ["runtime=xr-sim version=1.0", "headset=Test headset position_tracking=1", "eye0=2000x2200 recommended_samples=1"]);
        Check(view.Launcher.Actions().CheckHeadset);
        Wait(() => view.Launcher.CheckHeadsetAsync(stereo: false));
        Check(during is { CheckHeadset: false, Idle: false, LaunchVr: false } && view.Started[0][1] == "--query" && !view.Launcher.CheckingHeadset);
        Check(view.Launcher.Headset == new HeadsetResolution("xr-sim 1.0", "Test headset", 2000, 2200) && HeadsetResolution.Load() == view.Launcher.Headset && view.Notice.StartsWith("Runtime check passed; headset resolution refreshed."), view.Notice);
        view.OnStart = null;
        Wait(() => view.Launcher.CheckHeadsetAsync(stereo: true));
        Check(view.Started[1][1] == "--session" && view.Notice == Installation.ProbeError(2) + " The probe did not create its log.", view.Notice);
        File.Delete(probe);
    }

    private static void Textures(string game)
    {
        if (CockpitTexturePack.Current is not { } pack) return;
        var view = new View(game, null, null, "exit 0");
        view.Launcher.Open();
        Wait(view.Launcher.RefreshCockpitTexturesAsync);
        Check(view.Launcher is { CockpitTexturesInstalled: false, CockpitTextureBusy: false } && view.Launcher.CockpitTextureStatus == pack.Status(false) && view.Launcher.Actions() is { InstallCockpitTextures: true, RemoveCockpitTextures: false });
        // Launch VR with the option on needs the pack: a cancelled or failed download launches nothing.
        view.Choices = view.Choices with { NewCockpitTextures = true };
        Wait(view.Launcher.LaunchVrAsync);
        Check(view.Started.Count == 0 && !view.Launcher.Busy && view.Notice == "Cockpit texture download cancelled. Launch again to retry, or untick Use redrawn cockpit textures to launch with the originals.", view.Notice);
        view.TextureResult = new(false, "No connection.");
        Wait(view.Launcher.LaunchVrAsync);
        Check(view.Started.Count == 0 && view.Notice == "Cockpit textures: No connection. Untick Use redrawn cockpit textures to launch with the originals.", view.Notice);
        Check(view.Launcher.CockpitTextureStatus == pack.Status(false) && !view.Launcher.CockpitTextureBusy);
    }

    private static void Shortcuts()
    {
        var choices = new Choices();
        Check(ShortcutCapture.Recenter(choices, VirtualKey.Escape, 0) == new CapturedKey(true, null, "Recenter shortcut unchanged."));
        Check(ShortcutCapture.Recenter(choices, VirtualKey.Control, 1) == new CapturedKey(false) && ShortcutCapture.Flat(choices, VirtualKey.RightWindows, 0) == new CapturedKey(false));
        Check(ShortcutCapture.Recenter(choices, 115, 2) == new CapturedKey(false, null, "Choose another key; system shortcuts are reserved."));
        Check(ShortcutCapture.Recenter(choices, 117, 0) == new CapturedKey(false, null, "F6 is the flat screen key; choose another.") && ShortcutCapture.Flat(choices, 121, 0) == new CapturedKey(false, null, "F10 is the recenter key; choose another."));
        Check(ShortcutCapture.Recenter(choices, 120, 5) is { Finished: true, Changed: { RecenterKey: 120, RecenterModifiers: 5 }, Notice: "Recenter shortcut changed. Save settings or launch to keep it." });
        Check(ShortcutCapture.Flat(choices, VirtualKey.Back, 0) is { Finished: true, Changed: { FlatKey: 0, FlatModifiers: 0 }, Notice: "Flat screen: no key. Save settings or launch to keep it." });
        Check(ShortcutCapture.Flat(choices, VirtualKey.Back, 1) is { Finished: true, Changed: { FlatKey: VirtualKey.Back, FlatModifiers: 1 } });
        // Seat keys: Tab, the arrows, none, none, -, +, H.
        Check(ShortcutCapture.Seat(choices, 0, VirtualKey.Escape, 0) == new CapturedKey(true, null, "Seat key unchanged.") && ShortcutCapture.Seat(choices, 0, VirtualKey.Shift, 4) == new CapturedKey(false));
        Check(ShortcutCapture.Seat(choices, 0, VirtualKey.Up, 0) == new CapturedKey(false, null, "Up arrow is already Up."));
        const string single = "Choose another key: one key without Ctrl, Alt or Shift; Enter, Esc and Backspace are the panel's own.";
        Check(ShortcutCapture.Seat(choices, 0, VirtualKey.Back, 0).Notice == single && ShortcutCapture.Seat(choices, 0, 65, 1).Notice == single);
        Check(ShortcutCapture.Seat(choices, 9, VirtualKey.Back, 0) is { Finished: true, Notice: "Seat / HUD page: no key. Save settings or launch to keep it." } cleared && cleared.Changed!.SeatKeys == "9,38,40,37,39,0,0,189,187,0");
        Check(ShortcutCapture.Seat(choices, 5, 121, 0) is { Notice: "Sideways left: F10. Save settings or launch to keep it. It is also the recenter key." } shared && shared.Changed!.SeatKeys == "9,38,40,37,39,121,0,189,187,72");
        Check(ShortcutCapture.Seat(choices, 5, 117, 0).Notice == "Sideways left: F6. Save settings or launch to keep it. It is also the flat screen key.");
    }

    private static void PanelButtons()
    {
        // Default order: ls,up,down,left,right,lb,rb,lt,rt,x,a,b,y.
        var (names, from) = PanelPad.Assign(PanelPad.Default.Split(','), 0, "a");
        Check(from == 10 && PanelPad.Format(names) == "a,up,down,left,right,lb,rb,lt,rt,x,none,b,y");
        Check(PanelPad.Assign(names, 1, PanelPad.None) is { MovedFrom: -1 } none && none.Names[1] == PanelPad.None && PanelPad.Assign(names, 2, "down").MovedFrom == -1);
        var wheel = new DrivingBinding { Device = "Wheel", DeviceId = "{6F1D2B60-D5A0-11CF-BFC7-444553540000}", DeviceType = "{C262046D-0000-0000-0000-504944564944}", Input = "di_button_3" };
        var bound = PanelWheel.Bind(PanelWheel.Bind(new DrivingBinding?[PanelControls.Count], 0, wheel), 4, wheel);
        Check(bound[0] is null && bound[4] is { Action: "Seat panel: Forward / further", Input: "di_button_3" } && bound.Count(b => b is not null) == 1);
        var dpad = PanelWheel.BindDpad(bound, wheel.DeviceId, wheel.Device, wheel.DeviceType);
        Check(dpad.Skip(1).Take(4).Select(b => b!.Input).SequenceEqual(["di_dpad_0_up", "di_dpad_0_down", "di_dpad_0_left", "di_dpad_0_right"]) && dpad[4]!.Action == "Seat panel: Forward / further" && bound[1] is null);
        Check(SeatOffset.FromCentimetres(1.5m, -2m, 0.25m) == new SeatOffset(15, -20, 2));
        var window = new LauncherWindow(900, 720, true, false, "Session|VR HUD").Resized(new(1500, 1050), 144);
        Check(window == new LauncherWindow(1000, 700, true, false, "Session|VR HUD"));
    }

    // To the other launcher window: only between sessions, with what the player says about unsaved choices.
    private static void Switching(string game)
    {
        var view = new View(game, null, null, "exit 0", "exit 0", "exit 0");
        view.Launcher.Open();
        view.CapturingShortcut = true;
        Check(!view.Launcher.Actions().SwitchLauncher);
        view.Launcher.SwitchLauncher(classic: true);
        Check(view.Started.Count == 0 && view.Remembered.Count == 0 && !view.IsClosed, "not while a key is waited for");
        view.CapturingShortcut = false;
        view.Launcher.SwitchLauncher(classic: true);
        Check(view.IsClosed && view.Remembered.SequenceEqual([true]) && view.Started.Single().SequenceEqual(["GRIDAutosportVR.exe", "--game-dir", game]), string.Join(' ', view.Started.SelectMany(s => s)));
        Check(!File.Exists(LauncherSettings.SettingsPath), "switching saves no settings of its own");

        // Unsaved choices.
        var saved = new Choices(LaunchMode: "Race"); var edited = saved with { Laps = 9 };
        LauncherSettings.Save(saved);
        foreach (var (answer, closes, kept) in new[] { (UnsavedAnswer.Cancel, false, saved), (UnsavedAnswer.Discard, true, saved), (UnsavedAnswer.Save, true, edited) })
        {
            view = new View(game, null, null, "exit 0") { Unsaved = answer };
            view.Launcher.Open(); view.Choices = edited;
            view.Launcher.SwitchLauncher(classic: false);
            Check(view.IsClosed == closes && view.Started.Count == (closes ? 1 : 0) && view.Remembered.SequenceEqual(closes ? [false] : Array.Empty<bool>()) && LauncherSettings.Load() == kept, answer.ToString());
        }

        // What cannot be done leaves this window open, and the next start as it was.
        LauncherSettings.SaveWindow(new());
        view = new View(null, null, null) { Choices = edited };
        view.Launcher.Open();
        view.Launcher.SwitchLauncher(classic: true); // No process is left.
        Check(!view.IsClosed && view.Started.Single().Length == 1 && view.Remembered.SequenceEqual([true, false]) && view.Notice == "The Classic launcher could not be opened: it did not start.", view.Notice);
        view = new View(null, null, null, "exit 0") { CannotRemember = new UnauthorizedAccessException("Access to the path is denied.") };
        view.Launcher.Open();
        view.Launcher.SwitchLauncher(classic: false);
        Check(!view.IsClosed && view.Started.Count == 0 && view.Notice == "The new launcher was not opened, because the choice could not be saved: Access to the path is denied.", view.Notice);
    }

    // Every launcher choice with another value than its default.
    internal static Choices EveryChoice()
    {
        var button = new DrivingBinding { Action = "Recenter", Device = "Wheel", DeviceId = "{6F1D2B60-D5A0-11CF-BFC7-444553540000}", DeviceType = "{C262046D-0000-0000-0000-504944564944}", Input = "di_button_3" };
        return new Choices(HudFollowView: true, ModernInterface: false, VrRenderScale: 135, RecenterKey: 120, RecenterModifiers: 5, KeepHorizonLevel: false,
            LaunchMode: "Race", Car: "r8l", Track: "circuits/brands_hatch/route_0", Laps: 9, Opponents: 4, OpponentCars: "mixed", VrCockpit: false,
            HudShow: false, HudDial: false, HudMinimap: false, HudCounters: false, HudPositions: false, HudDistance: 2.35m, ScreenDistance: 3.5m, Intro3D: true, RecenterDevice: button,
            NewCockpitTextures: true, SeatKeys: "9,38,40,37,39,65,66,189,187,0", Runtime: OpenXrRuntimes.SteamVr, SkipIntro: true, ForceFeedbackOverride: true, ForceFeedbackStrength: 80, ForceFeedbackWeight: 70,
            ForceFeedbackVibration: 60, GraphicsQuality: GraphicsCatalog.Encode(GraphicsCatalog.Preset("ultra").Values), VrMsaa: "off", DiagnosticLogging: true, PerformanceDisplay: true, ClassicColor: true,
            TextureFiltering: TextureFilters.Steady, CockpitLight: CockpitLights.Night, TimeOfDay: "night", LauncherDifficulty: true, Transmission: Difficulty.Transmissions[1].Id, Abs: false, TractionControl: false,
            StabilityControl: true, CorneringAssist: true, SteeringAssist: true, FullDamage: false, AiDifficulty: 4, Flashbacks: 2, DesktopVSync: false, DesktopMsaa: "off", DesktopDisplay: "window",
            HudSize: 85, HudRight: -12, HudUp: 7, VrFieldOfView: 60, VrFieldOfViewCrop: FieldOfView.Vertical, PanelPad: "a,up,down,left,right,lb,rb,lt,rt,x,none,b,y",
            PanelWheel: PanelWheel.Format(PanelWheel.Bind(new DrivingBinding?[PanelControls.Count], 3, button with { Input = "di_button_7" })), FlatKey: 118, FlatModifiers: 2,
            FlatDevice: button with { Action = FlatScreen.Action, Input = "di_button_4" }, CockpitWheel: CockpitWheels.Follow, WheelRotation: 540, RemoveSteeringCorrections: false,
            RumbleStrength: 150, EngineRumble: 25, BrakeRumble: 35);
    }

    // Every launcher choice survives the Classic window: shown, edited, saved and read back.
    internal static void ClassicKeepsEveryChoice(Action<bool, string> check)
    {
        report = check;
        var sample = EveryChoice();
        var properties = typeof(Choices).GetProperties(BindingFlags.Instance | BindingFlags.Public);
        foreach (var property in properties) // A new setting must be added to the sample.
            Check(!Equals(property.GetValue(sample), property.GetValue(new Choices())), "the sample leaves " + property.Name + " at its default");
        var modern = LauncherAppearance.Modern;
        LauncherSettings.Save(sample);
        try
        {
            var loaded = LauncherSettings.Load();
            foreach (var property in properties) Check(Equals(property.GetValue(loaded), property.GetValue(sample)), "settings.json changes " + property.Name);
            using var form = new MainForm(null, null, null) { ShowInactive = true, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000) };
            var view = (ILauncherView)form;
            foreach (var property in properties)
                Check(Equals(property.GetValue(view.Choices), property.GetValue(sample)), $"Classic shows {property.Name} as {property.GetValue(view.Choices)}, not {property.GetValue(sample)}");
            Check(!form.Controls.Find("SaveSettings", true).Single().Enabled);
            // Each value comes from its control, not only from the choices last shown (which keep a setting Classic has no control for).
            var shown = typeof(MainForm).GetField("shown", BindingFlags.Instance | BindingFlags.NonPublic)!;
            shown.SetValue(form, new Choices());
            foreach (var property in properties) Check(Equals(property.GetValue(view.Choices), property.GetValue(sample)), "Classic has no control for " + property.Name);
            shown.SetValue(form, sample);
            ((CheckBox)form.Controls.Find("SkipIntro", true).Single()).Checked = false;
            form.Show(); // A hidden button cannot be clicked.
            ((Button)form.Controls.Find("SaveSettings", true).Single()).PerformClick();
            Check(LauncherSettings.Load() == sample with { SkipIntro = false }, "Classic saves the edit and keeps everything else");
            form.Hide();
            view.ShowChoices(new());
            Check(view.Choices == new Choices());
            form.Close();
            ClassicSwitches(sample with { SkipIntro = false });
        }
        finally { File.Delete(LauncherSettings.SettingsPath); File.Delete(HudPlacementFile.FilePath); LauncherAppearance.Modern = modern; }
    }

    // Classic's way to the new window, and what it says when that one did not open.
    private static void ClassicSwitches(Choices saved)
    {
        LauncherSettings.SaveWindow(new LauncherWindow(1000, 700, false, true, "VR HUD", new WindowBounds(1100, 760), Classic: true));
        var settings = File.ReadAllBytes(LauncherSettings.SettingsPath);
        MainForm Open(string? problem = null)
        {
            var form = new MainForm(null, null, null, problem) { ShowInactive = true, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-30000, -30000) };
            form.Show(); return form;
        }
        T Find<T>(MainForm form, string name) where T : Control => (T)form.Controls.Find(name, true).Single();
        LauncherController Launcher(MainForm form) => (LauncherController)typeof(MainForm).GetField("launcher", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;

        using (var form = Open("The new launcher window could not open, so this is the Classic launcher."))
        {
            Check(Find<SelectableStatusText>(form, "SessionNotice").Text.StartsWith("The new launcher window could not open"));
            List<string[]> started = [];
            Launcher(form).StartProcess = start => { started.Add([.. start.ArgumentList]); return Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c exit 0") { UseShellExecute = false, CreateNoWindow = true }); };
            form.Tabs.SelectedIndex = 3;
            Find<CheckBox>(form, "DiagnosticLogging").Checked = false;
            form.AnswerUnsaved = () => UnsavedAnswer.Cancel;
            Find<Button>(form, "UseNewLauncher").PerformClick();
            Check(!form.IsDisposed && started.Count == 0 && LauncherSettings.LoadWindow().Classic);
            form.AnswerUnsaved = () => UnsavedAnswer.Discard;
            Find<Button>(form, "UseNewLauncher").PerformClick();
            Check(form.IsDisposed && started.Single().Length == 0, "Classic closes for the new window");
        }
        // Only the choice of window changed: also in this window's size, view and closed sections, and the other's.
        Check(LauncherSettings.LoadWindow() == new LauncherWindow(1000, 700, false, true, "VR HUD", new WindowBounds(1100, 760), Classic: false, NoteSeen: true), LauncherSettings.LoadWindow().ToString());
        Check(File.ReadAllBytes(LauncherSettings.SettingsPath).SequenceEqual(settings) && LauncherSettings.Load() == saved);
        // Closed without switching, Classic stays the player's launcher.
        LauncherSettings.SaveWindow(LauncherSettings.LoadWindow() with { Classic = true });
        using (var form = Open()) form.Close();
        Check(LauncherSettings.LoadWindow() is { Classic: true, NoteSeen: true });
        File.Delete(LauncherSettings.WindowPath);
    }
}
