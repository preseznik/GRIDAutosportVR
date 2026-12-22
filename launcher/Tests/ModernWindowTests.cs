namespace GRIDAutosportVR.Wpf;

using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// The new launcher window (Wpf\), shown off-screen without taking the focus: its Session page against
// the saved settings, its buttons and status in every state, and pictures of it in OUTPUT\modern-*.png.
internal static class ModernWindowTests
{
    private static Action<bool, string>? report;
    private static void Check(bool value, string? detail = null, [CallerArgumentExpression(nameof(value))] string? expression = null, [CallerLineNumber] int line = 0) =>
        report!(value, $"New window, line {line}: {detail ?? expression}");

    // Each of these is edited on the Session page.
    private static readonly string[] SessionSettings =
    [
        nameof(Choices.LaunchMode), nameof(Choices.Car), nameof(Choices.Track), nameof(Choices.TimeOfDay), nameof(Choices.Laps), nameof(Choices.Opponents), nameof(Choices.OpponentCars), nameof(Choices.VrCockpit),
        nameof(Choices.LauncherDifficulty), nameof(Choices.Transmission), nameof(Choices.AiDifficulty), nameof(Choices.FullDamage), nameof(Choices.Flashbacks), nameof(Choices.Abs), nameof(Choices.TractionControl),
        nameof(Choices.StabilityControl), nameof(Choices.CorneringAssist), nameof(Choices.SteeringAssist),
    ];

    private static readonly ContentCatalog Catalog = new(
        [new("sls", "Mercedes-Benz SLS AMG GT3", "Endurance", ["user", "03"]), new("r8l", "Audi R8 LMS Ultra", "Endurance", ["user"])],
        [new("cities/san_francisco/route_0", "cities", "san_francisco", "route_0", "San Francisco — route 0 (street)"), new("circuits/bathurst/route_0", "circuits", "bathurst", "route_0", "Mount Panorama — route 0"),
         new("circuits/brands_hatch/route_0", "circuits", "brands_hatch", "route_0", "Brands Hatch — route 0", true)]);

    private static readonly string BalancedQuality = GraphicsCatalog.ApplyPreset(GraphicsCatalog.Balanced, "off", 100).Quality;
    private static readonly Choices Race = new(LaunchMode: "Race", Track: "circuits/bathurst/route_0", GraphicsQuality: BalancedQuality, VrMsaa: "off", VrFieldOfView: 80);

    internal static void Run(string output, string game, Action<bool, string> check)
    {
        report = check;
        var context = SynchronizationContext.Current;
        var modern = LauncherAppearance.Modern;
        File.Delete(LauncherSettings.SettingsPath); File.Delete(LauncherSettings.WindowPath); File.Delete(HeadsetResolution.StorePath);
        var app = ModernLauncher.Create();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            Parts();
            EveryChoiceSurvives();
            Editing();
            States(game);
            WindowFile();
            Launch(output, game);
            Pictures(app, output, game);
        }
        finally
        {
            foreach (Window window in app.Windows) window.Close();
            app.Shutdown();
            SynchronizationContext.SetSynchronizationContext(context);
            LauncherAppearance.Modern = modern;
            File.Delete(LauncherSettings.SettingsPath); File.Delete(HudPlacementFile.FilePath); File.Delete(LauncherSettings.WindowPath); File.Delete(HeadsetResolution.StorePath); File.Delete(VrPerformance.StorePath);
        }
    }

    // ==== Helpers ====

    private sealed class NoProgress : ILaunchProgress { public void DisplayProgress(LaunchProgress update) { } public void Close() { } }

    private static ModernWindow Open(string? game = null, double width = 1180, double height = 780, string? probe = null, string? renderer = null)
    {
        var window = new ModernWindow(game, probe, renderer)
        {
            ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, Width = width, Height = height,
            ProgressWindow = () => new NoProgress(),
        };
        window.Show();
        Settle();
        // The installed cockpit textures are read after the window opens.
        Check(CockpitTexturePack.Current is null || WaitFor(() => window.Launcher.CockpitTextureStatus.Length > 0 && !window.Launcher.CockpitTextureStatus.StartsWith("Checking")));
        Settle();
        return window;
    }

    private static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static bool WaitFor(Func<bool> done, int seconds = 20)
    {
        var watch = Stopwatch.StartNew();
        while (!done() && watch.Elapsed < TimeSpan.FromSeconds(seconds))
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start(); Dispatcher.PushFrame(frame);
        }
        return done();
    }

    private static T Find<T>(DependencyObject root, string name) where T : FrameworkElement =>
        Descendants(root).OfType<T>().FirstOrDefault(element => element.Name == name) ?? throw new InvalidOperationException("The new window has no " + name);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); ++i)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child)) yield return below;
        }
    }

    private static void Press(ButtonBase button)
    {
        if (!button.IsEnabled) throw new InvalidOperationException(button.Name + " is disabled.");
        switch (UIElementAutomationPeer.CreatePeerForElement(button))
        {
            case IInvokeProvider invoke: invoke.Invoke(); break;
            case IToggleProvider toggle: toggle.Toggle(); break;
            case ISelectionItemProvider item: item.Select(); break;
        }
        Settle();
    }

    private static void Pick(ModernWindow window, string list, string id)
    {
        var selector = Find<Selector>(window, list);
        selector.SelectedItem = selector.Items.Cast<object>().Single(item => item is Choice choice ? choice.Id == id : item is CarItem car ? car.Id == id : ((TrackItem)item).Id == id);
    }

    private static Choices Shown(ModernWindow window) => ((ILauncherView)window).Choices;

    // ==== Tests ====

    private static void Parts()
    {
        // Every step of a launch, as the supervisor reports it.
        var start = LaunchSteps.For(null, "Checking the headset…", desktop: false);
        Check(start.Count == 7 && start[0] == new LaunchStep("Settings saved", LaunchStepState.Done) && start[1] == new LaunchStep("Checking the headset…", LaunchStepState.Current) && start.Skip(2).All(step => step.State == LaunchStepState.Ahead));
        foreach (var (stage, now) in new[] { (VrLaunchStatus.Checking, 1), (VrLaunchStatus.Preparing, 2), (VrLaunchStatus.Steam, 3), (VrLaunchStatus.Loading, 4), (VrLaunchStatus.Headset, 5) })
        {
            var steps = LaunchSteps.For(stage, "Now…", desktop: false);
            Check(steps.Take(now).All(step => step.State == LaunchStepState.Done) && steps[now] == new LaunchStep("Now…", LaunchStepState.Current) && steps.Skip(now + 1).All(step => step.State == LaunchStepState.Ahead), stage);
        }
        Check(LaunchSteps.For(VrLaunchStatus.Running, "VR is running.", desktop: false).All(step => step.State == LaunchStepState.Done));
        Check(LaunchSteps.For(VrLaunchStatus.Headset, "", desktop: false, failed: true)[5] == new LaunchStep("Connect to the headset: failed", LaunchStepState.Failed));
        Check(LaunchSteps.For(VrLaunchStatus.Steam, "Starting…", desktop: true).Select(step => step.Text).SequenceEqual(["Settings saved", "Game files prepared", "Starting…", "The game is running"]));

        Check(SettingHelp.Split("One. Two. Three.") == ("One.", "Two. Three.") && SettingHelp.Split("Only one.") == ("Only one.", ""));
        Check(RateBar.Filled(.91) == 9 && RateBar.Filled(.999) == 9 && RateBar.Filled(1) == 10 && RateBar.Filled(.3) == 3 && RateBar.Filled(-1) == 0);

        // The help note shows its first sentence until More.
        var note = new HelpNote { Note = SettingHelp.DifficultyNotes };
        string Words() => string.Concat(note.Inlines.Select(inline => ((System.Windows.Documents.Run)(inline is System.Windows.Documents.Hyperlink link ? link.Inlines.FirstInline : inline)).Text));
        var closed = Words();
        Check(closed.EndsWith("5 flashbacks. More") && !closed.Contains("Turn this on"), closed);
        var more = note.Inlines.OfType<System.Windows.Documents.Hyperlink>().Single();
        more.DoClick();
        Check(Words() == SettingHelp.DifficultyNotes + " Less");
        note.Note = SettingHelp.DifficultyNotes;
        Check(Words().EndsWith("Less"), "showing the same note again leaves it open");
        note.Note = "Only one.";
        Check(Words() == "Only one.");

        // The stepper keeps its limits, however the number comes in.
        var stepper = new Stepper { Minimum = 1, Maximum = 11, Value = 7 };
        var changes = 0; stepper.ValueChanged += () => ++changes;
        stepper.Value = 50; Check(stepper.Value == 11 && changes == 1);
        var range = (IRangeValueProvider)UIElementAutomationPeer.CreatePeerForElement(stepper).GetPattern(PatternInterface.RangeValue);
        range.SetValue(-3); Check(stepper.Value == 1 && range is { Minimum: 1, Maximum: 11, IsReadOnly: false });
    }

    // Settings of the pages still to come are kept; the Session page shows and returns its own.
    private static void EveryChoiceSurvives()
    {
        var sample = LauncherControllerTests.EveryChoice();
        LauncherSettings.Save(sample);
        var window = Open();
        try
        {
            window.Launcher.UseCatalog(Catalog);
            Check(Shown(window) == sample, "the new window changes a setting it loads");
            Check(!Find<Button>(window, "SaveSettings").IsEnabled);
            var shown = typeof(ModernWindow).GetField("shown", BindingFlags.Instance | BindingFlags.NonPublic)!;
            shown.SetValue(window, new Choices());
            foreach (var name in SessionSettings)
            {
                var property = typeof(Choices).GetProperty(name)!;
                Check(Equals(property.GetValue(Shown(window)), property.GetValue(sample)), $"the Session page has no editor for {name}: {property.GetValue(Shown(window))}");
            }
            shown.SetValue(window, sample);

            // One edit, saved: nothing else in the file changes.
            Pick(window, "LaunchMode", "Practice");
            Check(Find<Button>(window, "SaveSettings").IsEnabled && window.Notice.StartsWith("Unsaved changes"));
            Press(Find<Button>(window, "SaveSettings"));
            Check(LauncherSettings.Load() == sample with { LaunchMode = "Practice" } && !Find<Button>(window, "SaveSettings").IsEnabled && window.Notice == "Settings saved for the next launch.");
            ((ILauncherView)window).ShowChoices(new());
            Check(Shown(window) == new Choices());

            // The settings of other pages, changed by the launcher itself.
            ((ILauncherView)window).ShowHudPlacement(new(2m, 80, 5, -10));
            ((ILauncherView)window).ShowDeviceButtons(sample.RecenterDevice, sample.FlatDevice);
            Check(Shown(window) == new Choices().WithHud(new(2m, 80, 5, -10)) with { RecenterDevice = sample.RecenterDevice, FlatDevice = sample.FlatDevice });
        }
        finally { window.Close(); File.Delete(LauncherSettings.SettingsPath); File.Delete(HudPlacementFile.FilePath); }
    }

    // Every editor of the Session page, by hand.
    private static void Editing()
    {
        var window = Open();
        try
        {
            // Before the catalog loads, the chosen car and track are kept.
            Check(Shown(window) == new Choices());
            window.Launcher.UseCatalog(Catalog);
            var expected = new Choices();
            void Edit(Action edit, Func<Choices, Choices> change)
            {
                edit(); Settle();
                expected = change(expected);
                Check(Shown(window) == expected, $"after {change(new Choices())}: {Shown(window)}");
                Check(Find<Button>(window, "SaveSettings").IsEnabled && window.Notice.StartsWith("Unsaved changes"), "the launcher hears of " + change(new Choices()));
            }
            bool Enabled(string name) => Find<FrameworkElement>(window, name).IsEnabled;
            string Text(string name) => Find<TextBlock>(window, name).Text;

            Check(Enabled("LaunchMode") && !Enabled("SessionCar") && !Enabled("Laps") && !Enabled("VrCockpit") && !Enabled("Opponents") && !Enabled("Transmission") && Enabled("LauncherDifficulty"));
            Check(Text("PageLead") == "Normal: choose your car and event in the game's menus.");
            Edit(() => Pick(window, "LaunchMode", "Practice"), c => c with { LaunchMode = "Practice" });
            Check(Enabled("SessionCar") && Enabled("Laps") && Enabled("VrCockpit") && !Enabled("Opponents") && !Enabled("TimeOfDay"));
            Check(Find<TextBlock>(window, "NoNight").IsVisible, "a route without a night version says so");
            Edit(() => Pick(window, "SessionTrack", "circuits/brands_hatch/route_0"), c => c with { Track = "circuits/brands_hatch/route_0" });
            Check(Enabled("TimeOfDay") && !Find<TextBlock>(window, "NoNight").IsVisible);
            Edit(() => Pick(window, "TimeOfDay", "night"), c => c with { TimeOfDay = "night" });
            // Night stays chosen while a route without it shows Day.
            Edit(() => Pick(window, "SessionTrack", "circuits/bathurst/route_0"), c => c with { Track = "circuits/bathurst/route_0" });
            Check(Find<ListBox>(window, "TimeOfDay").SelectedItem is Choice { Id: "day" } && Text("PageLead").Contains("runs by day"));
            Edit(() => Pick(window, "SessionTrack", "circuits/brands_hatch/route_0"), c => c with { Track = "circuits/brands_hatch/route_0" });
            Check(Find<ListBox>(window, "TimeOfDay").SelectedItem is Choice { Id: "night" });
            Edit(() => Pick(window, "SessionCar", "r8l"), c => c with { Car = "r8l" });
            Edit(() => Press(Find<CheckBox>(window, "VrCockpit")), c => c with { VrCockpit = false });
            Edit(() => Pick(window, "LaunchMode", "Race"), c => c with { LaunchMode = "Race" });
            Check(Enabled("Opponents") && Enabled("OpponentCars"));
            Edit(() => Pick(window, "OpponentCars", "class"), c => c with { OpponentCars = "class" });

            // Numbers: the buttons, the keyboard, typing, and nonsense.
            var laps = Find<Stepper>(window, "Laps");
            Edit(() => Press(Find<ButtonBase>(laps, "PART_More")), c => c with { Laps = 4 });
            Edit(() => { for (var i = 0; i < 3; ++i) Press(Find<ButtonBase>(laps, "PART_Less")); }, c => c with { Laps = 1 });
            Check(!Find<ButtonBase>(laps, "PART_Less").IsEnabled && Find<ButtonBase>(laps, "PART_More").IsEnabled);
            var typed = Find<TextBox>(laps, "PART_Value");
            void Key(Key key) => typed.RaiseEvent(new System.Windows.Input.KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(typed)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Edit(() => { typed.Text = "12"; Key(System.Windows.Input.Key.Enter); }, c => c with { Laps = 12 });
            Edit(() => Key(System.Windows.Input.Key.Up), c => c with { Laps = 13 });
            Edit(() => typed.Text = "05", c => c with { Laps = 5 }); // Counts at once; the box is tidied when it is left.
            Check(typed.Text == "05");
            Edit(() => typed.Text = "0", c => c);
            Edit(() => Key(System.Windows.Input.Key.Enter), c => c with { Laps = 1 });
            Edit(() => { typed.Text = "99"; Key(System.Windows.Input.Key.Enter); }, c => c with { Laps = RaceSession.MaxLaps });
            Edit(() => { typed.Text = "abc"; Key(System.Windows.Input.Key.Enter); }, c => c);
            Check(typed.Text == RaceSession.MaxLaps.ToString());
            Edit(() => Press(Find<ButtonBase>(Find<Stepper>(window, "Opponents"), "PART_More")), c => c with { Opponents = 8 });

            // Turning the wheel over a list changes nothing and reaches the page.
            var reached = 0;
            var scroll = Find<ScrollViewer>(window, "PageScroll");
            ((UIElement)scroll.Content).MouseWheel += (_, _) => ++reached;
            foreach (var name in new[] { "SessionCar", "LaunchMode" })
                Edit(() => { var list = Find<Selector>(window, name); list.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent }); }, c => c);
            Check(reached >= 1, "the page gets the wheel turned over a list");

            // Difficulty.
            Edit(() => Press(Find<CheckBox>(window, "LauncherDifficulty")), c => c with { LauncherDifficulty = true });
            Check(Enabled("Transmission") && Enabled("Abs"));
            Edit(() => Pick(window, "Transmission", "clutch-h"), c => c with { Transmission = "clutch-h" });
            Edit(() => Pick(window, "AiDifficulty", "4"), c => c with { AiDifficulty = 4 });
            Edit(() => Pick(window, "Damage", "visual"), c => c with { FullDamage = false });
            Edit(() => Pick(window, "Flashbacks", "6"), c => c with { Flashbacks = 6 });
            Edit(() => Press(Find<CheckBox>(window, "Abs")), c => c with { Abs = false });
            Edit(() => Press(Find<CheckBox>(window, "TractionControl")), c => c with { TractionControl = false });
            Edit(() => Press(Find<CheckBox>(window, "StabilityControl")), c => c with { StabilityControl = true });
            Edit(() => Press(Find<CheckBox>(window, "CorneringAssist")), c => c with { CorneringAssist = true });
            Edit(() => Press(Find<CheckBox>(window, "SteeringAssist")), c => c with { SteeringAssist = true });
            Press(Find<Button>(window, "SaveSettings"));
            Check(LauncherSettings.Load() == expected);

            // Every editor has a name for screen readers.
            foreach (var control in Descendants(Find<ContentControl>(window, "PageHost")).OfType<Control>().Where(control => control is Selector or Stepper or CheckBox or TextBox))
                Check(UIElementAutomationPeer.CreatePeerForElement(control).GetName().Length > 0, control.GetType().Name + " " + control.Name + " has no name");
        }
        finally { window.Close(); File.Delete(LauncherSettings.SettingsPath); File.Delete(HudPlacementFile.FilePath); }
    }

    private static void States(string game)
    {
        // No game folder: a panel names the problem and its button is the way out.
        var window = Open();
        try
        {
            Check(Status(window) == (LauncherFlag.Yellow, "Choose your game folder") && Find<Border>(window, "Attention").IsVisible && Find<Button>(window, "AttentionAction") is { IsEnabled: true, Content: "Choose folder…" });
            Check(!Find<Button>(window, "LaunchVr").IsEnabled && !Find<Button>(window, "LaunchDesktop").IsEnabled && !Find<Button>(window, "EndSession").IsVisible);
            Check(Find<TextBlock>(window, "SizeNote").Text.Contains("Refresh headset"));
            window.Launcher.UseHeadset(SelfTests.Quest3);
            Check(Find<TextBlock>(window, "Size") is { IsVisible: true, Text: "3072 × 3264" } && Find<TextBlock>(window, "Headset").Text.Contains("Meta Quest 3"), Find<TextBlock>(window, "Size").Text);
        }
        finally { window.Close(); }

        // A session's files are still there and could not be restored.
        var lease = Path.Combine(game, Installation.PlayLease);
        File.WriteAllText(lease, "{}"); // Damaged: it names no session.
        window = Open(game);
        try
        {
            Check(Status(window) == (LauncherFlag.Yellow, "Original files need restoring") && Find<Button>(window, "AttentionAction") is { IsEnabled: true, Content: "Restore original files" }, Status(window).ToString());
            File.Delete(lease);
            Press(Find<Button>(window, "AttentionAction"));
            Check(WaitFor(() => !window.Launcher.Recovering && !Find<Border>(window, "Attention").IsVisible), "restoring clears the panel: " + window.Notice);

            // The fake game is no version the launcher knows: Launch works, Launch VR says why it does not.
            Check(Find<Button>(window, "LaunchDesktop").IsEnabled && !Find<Button>(window, "LaunchVr").IsEnabled && Status(window) == (LauncherFlag.Yellow, "Cannot launch VR yet"));
            Check(Find<TextBox>(window, "SessionNotice").Text.StartsWith(window.Launcher.Actions().VrDescription) && (string)Find<Button>(window, "LaunchVr").ToolTip == window.Launcher.Actions().VrDescription);

            // The rail: pages, and sections of the current one.
            Press(Rail(window, "PageGraphics"));
            Check(Find<TextBlock>(window, "PageTitle").Text == "Graphics" && Find<TextBlock>(window, "PageLead").Text.Contains("not in the new launcher yet"));
            Press(Rail(window, "PageSession"));
            Check(Find<TextBlock>(window, "PageTitle").Text == "Session" && Descendants(window).OfType<ListBox>().Any(list => list.Name == "LaunchMode"));
        }
        finally { window.Close(); if (File.Exists(lease)) File.Delete(lease); }
    }

    private static RadioButton Rail(ModernWindow window, string name) => Find<RadioButton>(window, name);
    private static (LauncherFlag Flag, string Headline) Status(ModernWindow window) => (Find<FlagMark>(window, "StatusFlag").Flag, Find<TextBlock>(window, "SessionStatus").Text);

    // The size, closed sections and Classic's part of launcher-window.json.
    private static void WindowFile()
    {
        LauncherSettings.SaveWindow(new LauncherWindow(1000, 700, true, false, "Headset check"));
        var window = Open(width: 1100, height: 760);
        Find<Section>(window, "DifficultySection").IsOpen = false;
        window.Close();
        var saved = LauncherSettings.LoadWindow();
        Check(saved == new LauncherWindow(1000, 700, true, false, "Difficulty|Headset check", new WindowBounds(1100, 760)), saved.ToString());
        window = new ModernWindow(null, null, null);
        Check(window is { Width: 1100, Height: 760 });
        window.Close(); // Without having been shown it leaves the file alone.
        window = Open();
        Check(!Find<Section>(window, "DifficultySection").IsOpen && Find<Section>(window, "BeforeSection").IsOpen);
        // Going to a closed section opens it.
        Press(Descendants(window).OfType<Button>().Single(button => button.Content is "Difficulty"));
        Check(Find<Section>(window, "DifficultySection").IsOpen);
        window.Close();
        Check(LauncherSettings.LoadWindow().CollapsedSections == "Headset check");
        // Classic, closing after this window, keeps its size too.
        Check(LauncherSettings.LoadWindow().Resized(new(900, 720), 96).Wpf == new WindowBounds(1180, 780));
        // Opened maximized, it goes back to its size in the middle of the screen.
        LauncherSettings.SaveWindow(new() { Wpf = new(800, 600, true) });
        window = new ModernWindow(null, null, null);
        var work = SystemParameters.WorkArea;
        Check(window is { WindowState: WindowState.Maximized, Width: 800, Height: 600 } && window.Left == work.Left + (work.Width - 800) / 2 && window.Top == work.Top + (work.Height - 600) / 2);
        window.Close();
        File.WriteAllText(LauncherSettings.WindowPath, """{"Width":900,"Height":720,"Wpf":{"Width":1,"Height":1}}""");
        Check(LauncherSettings.LoadWindow() == new LauncherWindow());
        File.Delete(LauncherSettings.WindowPath);
    }

    // Launch VR to VR running and back, then one that fails: short cmd.exe processes stand in for the supervisor.
    private static void Launch(string output, string game)
    {
        LauncherSettings.Save(Race);
        var window = Open(game);
        try
        {
            window.Launcher.UseHeadset(SelfTests.Quest3);
            var command = "ping -n 30 127.0.0.1 >nul";
            Process? worker = null;
            window.Launcher.StartProcess = _ => worker = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c " + command) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true });
            void Report(string stage, string message) => File.WriteAllText(VrLaunchStatus.StorePath, JsonSerializer.Serialize(new VrLaunchStatus(worker!.Id, worker.StartTime.ToUniversalTime(), stage, message, null)));
            IReadOnlyList<NextLaunchPanel.Step> Steps() => ((IEnumerable<NextLaunchPanel.Step>?)Find<ItemsControl>(window, "Steps").ItemsSource)?.ToArray() ?? [];

            var launch = window.Launcher.LaunchVrAsync();
            Check(Status(window) == (LauncherFlag.Green, "Launching") && Find<Button>(window, "LaunchVr") is { IsEnabled: false, Content: "Launching…" } && Find<Button>(window, "EndSession") is { IsVisible: true, IsEnabled: true });
            Check(!Find<ListBox>(window, "LaunchMode").IsEnabled && !Find<ComboBox>(window, "SessionCar").IsEnabled, "nothing can be edited during a launch");
            Check(Steps().Single(step => step.Now).Text == "Checking the headset…" && Find<TextBlock>(window, "Tips").Text.Contains("Press F10 in the game to recenter"));
            Report(VrLaunchStatus.Steam, "Steam is starting GRID Autosport…");
            Check(WaitFor(() => Steps().Single(step => step.Now).Text.StartsWith("Steam")) && Steps().Count(step => step.Done) == 3 && Find<TextBox>(window, "SessionNotice").Text == "Steam is starting GRID Autosport…");
            foreach (var palette in new[] { Palette.Dark, Palette.Light }) Picture(window, output, "launching", palette);
            window.Width = 600; window.Height = 780; Settle();
            Picture(window, output, "launching-600", Palette.Dark);
            window.Width = 1180; Settle();
            Report(VrLaunchStatus.Running, "VR is running.");
            Check(WaitFor(() => Status(window) == (LauncherFlag.Green, "VR is running")) && Steps().All(step => step.Done) && Find<Button>(window, "LaunchVr") is { IsEnabled: false, Content: "Launch VR" });
            worker!.Kill(entireProcessTree: true); // The one started above.
            Check(WaitFor(() => launch.IsCompleted) && Status(window).Headline == "Cannot launch VR yet" && Steps().Count == 0 && !Find<Button>(window, "EndSession").IsVisible, Status(window).ToString());

            command = "(echo The headset did not answer. Start Virtual Desktop and connect the headset, then launch again. 1>&2) & exit 1";
            launch = window.Launcher.LaunchVrAsync();
            Check(WaitFor(() => launch.IsCompleted) && window.Notice.StartsWith("The headset did not answer."), window.Notice);
            Check(window.Launcher.Outcome == LaunchOutcome.Failed);
            // The fake game cannot be launched in VR, so show what an installed one would.
            window.ShowState(window.Launcher.Actions() with { Flag = LauncherFlag.Red, Headline = "The launch failed", Detail = "The original game files are restored.", LaunchVr = true, LaunchDesktop = true, CheckHeadset = true });
            Check(Steps().Single(step => step.Now).Text == "Check the headset: failed" && Find<TextBox>(window, "AttentionText").Text.StartsWith("The headset did not answer.") && Find<Button>(window, "AttentionAction").Content is "Open logs");
            Check(Find<TextBox>(window, "SessionNotice").Text == "The original game files are restored." && Find<Button>(window, "RefreshHeadset").IsVisible);
            foreach (var palette in new[] { Palette.Dark, Palette.Light }) Picture(window, output, "failed", palette);
            Pick(window, "LaunchMode", "Practice");
            Check(window.Launcher.Outcome == LaunchOutcome.None && Steps().Count == 0, "the failed launch is cleared by the next edit");
        }
        finally { window.Close(); File.Delete(LauncherSettings.SettingsPath); File.Delete(HudPlacementFile.FilePath); File.Delete(VrLaunchStatus.StorePath); File.Delete(HeadsetResolution.StorePath); }
    }

    // ==== Pictures ====

    private static void Pictures(System.Windows.Application app, string output, string game)
    {
        LauncherSettings.Save(Race);
        File.WriteAllText(VrPerformance.StorePath, JsonSerializer.Serialize(new VrPerformance(new DateTime(2026, 12, 20, 19, 0, 0, DateTimeKind.Utc), 90, 300, 88, 81, .09, BalancedQuality, "off", 100, 2457, 2611, 80, 80)));
        foreach (var width in new[] { 1180, 900, 600 })
        {
            var window = Open(game, width);
            window.Launcher.UseCatalog(Catalog); window.Launcher.UseHeadset(SelfTests.Quest3);
            Pick(window, "SessionCar", "sls");
            Ready(window);
            foreach (var palette in Enum.GetValues<Palette>()) Picture(window, output, "session-" + width, palette);
            var unscrolled = Find<ScrollViewer>(window, "PageScroll");
            Check(unscrolled.ScrollableWidth == 0 && Overflowing(window) is var cut && cut.Length == 0, $"at {width}: {string.Join(", ", Overflowing(window))}");
            unscrolled.ScrollToBottom(); Settle();
            Picture(window, output, "session-end-" + width, Palette.Dark);
            window.Close();
        }

        // The smallest window, the finished session and an open list.
        var small = Open(game, 560, 540);
        small.Launcher.UseCatalog(Catalog); Ready(small);
        Check(Overflowing(small).Length == 0, "at 560: " + string.Join(", ", Overflowing(small)));
        Picture(small, output, "session-560", Palette.Dark);
        small.Close();
        var full = Open(game);
        full.Launcher.UseCatalog(Catalog); full.Launcher.UseHeadset(SelfTests.Quest3);
        Press(Find<CheckBox>(full, "LauncherDifficulty")); Press(Find<Button>(full, "SaveSettings"));
        full.Notice = "VR session ended. Original game files restored.";
        full.ShowState(Actions(full) with { Flag = LauncherFlag.Chequered, Headline = "Session finished", Detail = "The original game files are restored." });
        Press(Descendants(full).OfType<Button>().Single(button => button.Content is "Difficulty"));
        foreach (var palette in new[] { Palette.Dark, Palette.Light }) Picture(full, output, "finished-difficulty", palette);
        full.Close();
        var folder = Open();
        Picture(folder, output, "choose-folder", Palette.Dark);
        folder.Close();
        Controls(output);
        Themes.Show(app, Themes.Windows);
    }

    private static void Ready(ModernWindow window) =>
        window.ShowState(Actions(window) with { Flag = LauncherFlag.Green, Headline = "Ready", Detail = "Connect your headset, then choose Launch VR." });
    private static LauncherActions Actions(ModernWindow window) => window.Launcher.Actions() with { LaunchVr = true, LaunchDesktop = true, CheckHeadset = true };

    // Texts, buttons and editors that do not fit: past the window's edge, or cut off by their own place.
    private static string[] Overflowing(ModernWindow window) =>
        [.. Descendants(window).OfType<FrameworkElement>().Where(element => element.IsVisible && element is TextBlock or ButtonBase or Selector or Stepper)
            .Where(element => element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize)) is var box && (box.Left < -1 || box.Right > window.ActualWidth + 1) ||
                              element is not TextBlock { TextTrimming: not TextTrimming.None } && LayoutInformation.GetLayoutClip(element) is not null)
            .Select(element => element is TextBlock text ? text.Text : element.GetType().Name + " " + element.Name)];

    private static void Picture(FrameworkElement element, string output, string name, Palette palette)
    {
        Themes.Show(System.Windows.Application.Current, palette);
        Settle();
        var picture = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        picture.Render(element);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(Path.Combine(output, $"modern-{name}-{palette.ToString().ToLowerInvariant()}.png"));
        encoder.Save(file);
    }

    // Every control style of the theme, also those only the later pages use.
    private static void Controls(string output)
    {
        System.Windows.Style Named(string key) => (System.Windows.Style)System.Windows.Application.Current.FindResource(key);
        Choice[] three = [new("a", "Off"), new("b", "At night"), new("c", "Always")];
        FrameworkElement[] Rows(bool enabled)
        {
            FrameworkElement Card(string title, string text) => new StackPanel { Children = { new TextBlock { Text = title, Style = Named("H2") }, new TextBlock { Text = text, Style = Named("Hint") } } };
            return
            [
                new SettingRow { Label = "Buttons", IsEnabled = enabled, Content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { new Button { Content = "Refresh headset", VerticalAlignment = VerticalAlignment.Center }, new Button { Content = "Launch VR", Style = Named("LaunchVr"), Height = 74, Margin = new(20, 0, 0, 0) } } } },
                new SettingRow { Label = "Segments", IsEnabled = enabled, Content = new ListBox { Style = Named("Segments"), ItemsSource = three, SelectedIndex = 1 } },
                new SettingRow { Label = "List", IsEnabled = enabled, Content = new ComboBox { ItemsSource = three, SelectedIndex = 2 } },
                new SettingRow { Label = "Stepper", IsEnabled = enabled, Content = new Stepper { Value = 7 } },
                new SettingRow { Label = "Slider and number", IsEnabled = enabled, Content = new DockPanel { Children = { Docked(new TextBox { Style = Named("Number"), Text = "100%", Margin = new(14, 0, 0, 0) }), new Slider { Minimum = 50, Maximum = 300, Value = 135 } } } },
                new SettingRow { Label = "Text", IsEnabled = enabled, Content = new TextBox { Text = "My second career" } },
                new SettingRow { Label = "Switches", IsEnabled = enabled, Content = new StackPanel { Children = { new CheckBox { Style = Named("Switch"), IsChecked = true, Content = "On" }, new CheckBox { Style = Named("Switch"), Content = "Off", Margin = new(0, 8, 0, 0) } } } },
                new SettingRow { Label = "Ticks", IsEnabled = enabled, Content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { new CheckBox { IsChecked = true, Content = "Rev dial", Margin = new(0, 0, 20, 0) }, new CheckBox { Content = "Track map" } } } },
                new ListBox { Style = Named("Cards"), IsEnabled = enabled, SelectedIndex = 1, ItemsSource = new[] { Card("Game settings", "The quality you chose in GRID Autosport"), Card("VR Balanced", "High quality, Medium crowd, VR anti-aliasing Off"), Card("Potato / Low-End", "Ultra Low, anti-aliasing Off, 70% render scale") } },
            ];
        }
        static FrameworkElement Docked(FrameworkElement element) { DockPanel.SetDock(element, System.Windows.Controls.Dock.Right); return element; }
        var sheet = new UniformGrid { Columns = 2, Margin = new(20, 10, 20, 20) };
        foreach (var (title, enabled) in new[] { ("Enabled", true), ("Disabled", false) })
        {
            var body = new StackPanel();
            foreach (var row in Rows(enabled)) body.Children.Add(row);
            sheet.Children.Add(new Section { Header = title, Content = body, Margin = new(10, 20, 10, 0) });
        }
        var window = new Window { Content = sheet, Width = 1280, SizeToContent = SizeToContent.Height, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Left = -30000, Top = -30000, FontFamily = new("Segoe UI"), FontSize = 14, UseLayoutRounding = true };
        window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "Bg"); window.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Ink");
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
        window.Show(); Settle();
        foreach (var palette in Enum.GetValues<Palette>()) Picture(window, output, "controls", palette);
        window.Close();
    }
}
