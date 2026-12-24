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

// The new launcher window (Wpf\), shown off-screen without taking the focus: its pages against the saved
// settings (ModernPagesTests.cs), the windows it opens (ModernDialogTests.cs), its buttons and status in
// every state, and pictures of it in OUTPUT\modern-*.png.
internal static partial class ModernWindowTests
{
    private static Action<bool, string>? report;
    private static void Check(bool value, string? detail = null, [CallerArgumentExpression(nameof(value))] string? expression = null, [CallerLineNumber] int line = 0) =>
        report!(value, $"New window, line {line}: {detail ?? expression}");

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
        File.Delete(LauncherSettings.SettingsPath); File.Delete(LauncherSettings.WindowPath); File.Delete(HeadsetResolution.StorePath);
        var app = ModernLauncher.Create();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            Parts();
            EveryChoiceSurvives();
            SameFiles();
            EditingSession();
            EditingGraphics();
            EditingControls();
            EditingSettings();
            Check(typeof(Choices).GetProperties(BindingFlags.Instance | BindingFlags.Public).Select(property => property.Name).Except(byHand).ToArray() is var missed && missed.Length == 0, "never changed by hand: " + string.Join(", ", missed));
            Presets();
            Seat();
            Careers();
            Views();
            States(game);
            WindowFile();
            Switching(game);
            WithoutMouse(game);
            SmallScreen(output, game);
            Launch(output, game);
            Dialogs(output);
            Pictures(app, output, game);
        }
        finally
        {
            foreach (Window window in app.Windows) window.Close();
            app.Shutdown();
            SynchronizationContext.SetSynchronizationContext(context);
            File.Delete(LauncherSettings.SettingsPath); File.Delete(HudPlacementFile.FilePath); File.Delete(LauncherSettings.WindowPath); File.Delete(HeadsetResolution.StorePath); File.Delete(VrPerformance.StorePath);
        }
    }

    // ==== Helpers ====

    private sealed class NoProgress : ILaunchProgress { public void DisplayProgress(LaunchProgress update) { } public void Close() { } }

    // Answers the launcher's dialogs in the player's place.
    private sealed class Answers(Window owner) : Dialogs(owner)
    {
        public bool Yes = true;
        public int Asked;
        public string Question = "";
        public DrivingBinding? Bound;
        public override void About(string? gameFolder, bool canUpdate) => Question = "About";
        public override string? GameFolder(string? current) { Question = "Game folder"; return null; }
        public override string? TexturePack(string asset) => null;
        public override bool Confirm(string question, string title) { ++Asked; Question = question; return Yes; }
        public UnsavedAnswer OnUnsaved = UnsavedAnswer.Cancel;
        public override UnsavedAnswer Unsaved() { ++Asked; return OnUnsaved; }
        public override bool ShowAdvanced() { ++Asked; Question = "Advanced"; return Yes; }
        public override bool DrivingControls() { Question = "Driving controls"; return Yes; }
        public override void LiveInput(IReadOnlyList<DrivingBinding> bindings) => Question = "Live input";
        public override DrivingBinding? Button(string action) { Question = action; return Bound; }
        public override void LayerBypasses() => Question = "Layers";
        protected override bool Show(DialogWindow window) => throw new InvalidOperationException("No answer to " + window.Heading);
        public override bool CreateCareer(ProfileStore store) { store.Create("Second", CareerStart.Fresh); return true; }
        public override ILaunchProgress LaunchProgress() => new NoProgress();
    }
    private static Answers Asked(ModernWindow window) => (Answers)window.Dialogs;

    // Without a view chosen before, in the Advanced view.
    private static ModernWindow Open(string? game = null, double width = 1180, double height = 780, string? probe = null, string? renderer = null)
    {
        if (LauncherSettings.LoadWindow() is { AdvancedView: null } chosen) LauncherSettings.SaveWindow(chosen with { AdvancedView = true });
        var window = new ModernWindow(game, probe, renderer)
        {
            ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, Width = width, Height = height,
        };
        window.Dialogs = new Answers(window);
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

    // By name in the window's file too: what was never shown is in no tree yet.
    private static T Find<T>(DependencyObject root, string name) where T : FrameworkElement =>
        Descendants(root).OfType<T>().FirstOrDefault(element => element.Name == name) ?? (root as FrameworkElement)?.FindName(name) as T ?? throw new InvalidOperationException("The new window has no " + name);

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

    private static void Go(ModernWindow window, string page) { Press(Rail(window, "Page" + page)); Settle(); }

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
        Check(Words() == "Only one." && !note.Inlines.OfType<System.Windows.Documents.Hyperlink>().Any(), "no link where there is no more: Tab would stop at it");
        note.Note = SettingHelp.DifficultyNotes;
        Check(Words() == closed);

        // The stepper keeps its limits, however the number comes in.
        var stepper = new Stepper { Minimum = 1, Maximum = 11, Value = 7 };
        var changes = 0; stepper.ValueChanged += () => ++changes;
        stepper.Value = 50; Check(stepper.Value == 11 && changes == 1);
        var range = (IRangeValueProvider)UIElementAutomationPeer.CreatePeerForElement(stepper).GetPattern(PatternInterface.RangeValue);
        range.SetValue(-3); Check(stepper.Value == 1 && range is { Minimum: 1, Maximum: 11, IsReadOnly: false });
        var half = new Stepper { Decimals = 1, Suffix = " cm" }; half.Range(-50, 50, .5m);
        half.Value = 12.34m; Check(half.Value == 12.3m, "any tenth can be typed: " + half.Value);

        // A slider's values lie on its steps, written without spare zeros.
        var slider = new ValueSlider(); slider.Range(.5m, 5, .05m);
        foreach (var (value, words) in new[] { (1.00m, "1"), (1.234m, "1.25"), (1.22m, "1.2"), (9m, "5"), (0m, "0.5"), (2.350m, "2.35") })
        {
            slider.Value = value;
            Check(slider.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) == words, $"{value} becomes {slider.Value}");
        }
        slider.Range(100, 400, 10); slider.Value = 154; Check(slider.Value == 150);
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
            Check(Find<TextBlock>(window, "PageTitle").Text == "Graphics" && Find<TextBlock>(window, "PageLead").Text.StartsWith("Presets and quality settings apply to VR launches only."));
            Press(Descendants(window).OfType<Button>().Single(button => button.Content is "Desktop"));
            Check(Find<ScrollViewer>(window, "PageScroll").VerticalOffset > 500, "going to a section scrolls to it: " + Find<ScrollViewer>(window, "PageScroll").VerticalOffset);
            Check(AutomationProperties.GetItemStatus(Descendants(window).OfType<Button>().Single(button => button.Content is "Desktop")) == "Current section");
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
        LauncherSettings.SaveWindow(new LauncherWindow(1000, 700, true, true, "Headset check"));
        var window = Open(width: 1100, height: 760);
        Find<Section>(window, "DifficultySection").IsOpen = false;
        window.Close();
        var saved = LauncherSettings.LoadWindow();
        Check(saved == new LauncherWindow(1000, 700, true, true, "Difficulty|Headset check", new WindowBounds(1100, 760)), saved.ToString());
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

    // The note for players of the earlier launcher, and the way to Classic. What a switch does is tested
    // with LauncherController.
    private static void Switching(string game)
    {
        // A new installation gets no note, now or later.
        Forget(); File.Delete(LauncherSettings.WindowPath);
        var window = new ModernWindow(null, null, null) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000 };
        window.Show(); Settle();
        Check(!Find<Border>(window, "NewLauncher").IsVisible);
        window.Close();
        Check(LauncherSettings.LoadWindow() is { NoteSeen: true, Classic: false });

        LauncherSettings.Save(Race); LauncherSettings.SaveWindow(new LauncherWindow(1000, 700, AdvancedView: true));
        var settings = File.ReadAllBytes(LauncherSettings.SettingsPath);
        window = Open(game);
        try
        {
            window.Launcher.UseCatalog(Catalog); Settle();
            Check(Find<Border>(window, "NewLauncher").IsVisible && Find<TextBlock>(window, "NewLauncherNote").Text.Contains("Classic launcher: Settings → Launcher preferences"));
            // One panel at a time: what needs the player first goes before the note.
            window.ShowState(window.Launcher.Actions() with { Recover = true });
            Check(!Find<Border>(window, "NewLauncher").IsVisible && Find<Border>(window, "Attention").IsVisible);
            window.ShowState(window.Launcher.Actions());
            Press(Find<Button>(window, "NewLauncherSeen"));
            Check(!Find<Border>(window, "NewLauncher").IsVisible && LauncherSettings.LoadWindow() is { NoteSeen: true, Classic: false });

            List<string[]> started = [];
            window.Launcher.StartProcess = start => { started.Add([.. start.ArgumentList]); return Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c exit 0") { UseShellExecute = false, CreateNoWindow = true }); };
            Press(Find<CheckBox>(window, "LauncherDifficulty"));
            Go(window, "Settings");
            Press(Find<Button>(window, "UseClassic"));
            Check(Asked(window).Asked == 1 && window.IsVisible && started.Count == 0 && !LauncherSettings.LoadWindow().Classic, "Cancel stays");
            Asked(window).OnUnsaved = UnsavedAnswer.Discard;
            Press(Find<Button>(window, "UseClassic"));
            Check(!window.IsVisible && started.Single().SequenceEqual(["--game-dir", game]));
            Check(LauncherSettings.LoadWindow() == new LauncherWindow(1000, 700, AdvancedView: true, Wpf: new(1180, 780), Classic: true, NoteSeen: true), LauncherSettings.LoadWindow().ToString());
            Check(File.ReadAllBytes(LauncherSettings.SettingsPath).SequenceEqual(settings), "switching leaves the settings as they were saved");
        }
        finally { window.Close(); Forget(); File.Delete(LauncherSettings.WindowPath); }
    }

    // The keyboard and what a screen reader is told.
    private static void WithoutMouse(string game)
    {
        List<string> said = []; Action<string> hear = said.Add;
        LauncherSettings.Save(Race with { LauncherDifficulty = true });
        LauncherSettings.SaveWindow(new LauncherWindow(1000, 700, AdvancedView: true));
        Announcer.Announced += hear;
        var window = Open(game, height: 900);
        string Focused() => FocusManager.GetFocusedElement(window) switch
        {
            ListBoxItem item => ItemsControl.ItemsControlFromItemContainer(item).Name, FrameworkElement { Name: "PART_Slider" or "PART_Value", TemplatedParent: FrameworkElement editor } => editor.Name,
            FrameworkElement { Name.Length: > 0 } named => named.Name, ContentControl other => other.Content as string ?? "?", System.Windows.Documents.Hyperlink => "More", _ => "?",
        };
        try
        {
            window.Launcher.UseCatalog(Catalog); Ready(window); Settle();
            Check(said.Last() == "Ready. Connect your headset, then choose Launch VR.", string.Join(" | ", said));

            // Tab: as the window is read, once through each group of choices, and at the open page only in the rail.
            window.MoveFocus(new(FocusNavigationDirection.First));
            List<string> stops = [Focused()];
            while (stops.Count < 90 && ((dynamic)FocusManager.GetFocusedElement(window)).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)) && Focused() != stops[0]) stops.Add(Focused());
            var order = string.Join(" ", stops);
            Check(order.StartsWith("PageSession LauncherView HelpAbout NewLauncherSeen NewLauncherClassic LaunchMode More SessionCar SessionTrack Laps Opponents OpponentCars VrCockpit Difficulty LauncherDifficulty More Transmission AiDifficulty Damage Flashbacks Abs "), order);
            Check(order.EndsWith(" RefreshHeadset OpenLogs LaunchDesktop LaunchVr"), order);

            // What had the focus went away: Tab goes on after it, not at the top of the window.
            Find<Button>(window, "NewLauncherSeen").Focus();
            Press(Find<Button>(window, "NewLauncherSeen")); Settle();
            Check(Keyboard.FocusedElement == window, Keyboard.FocusedElement?.ToString());
            Check(Down(window, Key.Tab) && Focused() == "LaunchMode", Focused());

            // The rail: arrow keys, Home and End.
            var session = Rail(window, "PageSession"); session.Focus();
            foreach (var (key, now) in new[] { (Key.Up, "PageSession"), (Key.Down, "Session"), (Key.Down, "Difficulty"), (Key.End, "PageProfile"), (Key.Up, "PageSettings"), (Key.Home, "PageSession") })
            {
                Check(Down((UIElement)FocusManager.GetFocusedElement(window), key) && Focused() == now, $"{key}: {Focused()}");
                Check(Find<TextBlock>(window, "PageTitle").Text == "Session", "moving opens nothing");
            }
            Check(KeyboardNavigation.GetAcceptsReturn(session));
            Press(Descendants(window).OfType<Button>().Single(button => button.Content is "Difficulty" && button.Style == (Style)window.FindResource("PageSection")));
            Check(FocusManager.GetFocusedElement(window) is ToggleButton { Content: "Difficulty" }, "a section takes the focus: " + Focused());

            // Ctrl+Tab through the pages, and round.
            said.Clear();
            foreach (var (held, title) in new[] { (ModifierKeys.Control, "Graphics"), (ModifierKeys.Control, "Controls"), (ModifierKeys.Control | ModifierKeys.Shift, "Graphics"), (ModifierKeys.Control | ModifierKeys.Shift, "Session"), (ModifierKeys.Control | ModifierKeys.Shift, "Profile"), (ModifierKeys.Control, "Session") })
            {
                Check(window.Shortcut(Key.Tab, held) && Find<TextBlock>(window, "PageTitle").Text == title, title);
                Settle();
                Check(said.LastOrDefault() == title && Pages(window).Single(page => page.IsTabStop).Name == "Page" + title, $"{title}: {said.LastOrDefault()}");
            }
            Check(!window.Shortcut(Key.Tab, ModifierKeys.None) && !window.Shortcut(Key.Tab, ModifierKeys.Shift) && !window.Shortcut(Key.Tab, ModifierKeys.Alt) && !window.Shortcut(Key.A, ModifierKeys.Control));
            Check(window.Shortcut(Key.F1, ModifierKeys.None) && Asked(window).Question == "About");
            window.SelectView(false);
            Check(window.Shortcut(Key.Tab, ModifierKeys.Control) && Find<TextBlock>(window, "PageTitle").Text == "Quick start", "the Simple view has one page");
            window.SelectView(true);

            // Announced: what changed, once, and what the player has to do first.
            said.Clear();
            window.Notice = "One."; window.Notice = "Two."; Settle(); window.Notice = "Two."; Settle();
            Check(said.Count == 1 && said[0].EndsWith("Two."), string.Join(" | ", said));
            window.ShowState(window.Launcher.Actions() with { Recover = true }); Settle();
            Check(said.Last().StartsWith("GRID Autosport files still need restoring. The last VR session was interrupted."), said.Last());

            // Names: a check box by its row and its own words.
            string Name(string control) => UIElementAutomationPeer.CreatePeerForElement(Find<CheckBox>(window, control)).GetName();
            Check((Name("Abs"), Name("TractionControl"), Name("VrCockpit"), Name("LauncherDifficulty")) == ("Assists: ABS", "Traction control", "Camera: Start in the cockpit view", "Launcher difficulty"), Name("Abs") + ", " + Name("VrCockpit"));
            Go(window, "Settings"); Check((Name("DiagnosticLogging"), Name("PerformanceDisplay")) == ("Diagnostic logging", "Performance display: FPS + GPU usage (VR)"), Name("DiagnosticLogging") + ", " + Name("PerformanceDisplay"));
        }
        finally { Announcer.Announced -= hear; window.Close(); Forget(); File.Delete(LauncherSettings.WindowPath); }

        static RadioButton[] Pages(ModernWindow window) => [.. Find<StackPanel>(window, "Pages").Children.OfType<RadioButton>()];
    }

    // Opened on a screen with less room than the main one: 1920 × 1080 at 200%.
    private static void SmallScreen(string output, string game)
    {
        LauncherSettings.Save(Race); LauncherSettings.SaveWindow(new LauncherWindow(AdvancedView: true, NoteSeen: true));
        var scale = VisualTreeHelper.GetDpi(new Border()).DpiScaleX;
        Screens.Pretended = (new Rect(-30000, -30000, LittleRoom.Width * scale, LittleRoom.Height * scale), scale);
        var window = new ModernWindow(game, null, null) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000 };
        window.Dialogs = new Answers(window);
        try
        {
            Check(window.Width >= 1000, "as saved, before it knows its screen");
            window.Show(); window.Launcher.UseCatalog(Catalog); Ready(window); Settle();
            Check((window.ActualWidth, window.ActualHeight, window.MinHeight) == (LittleRoom.Width, LittleRoom.Height, LittleRoom.Height), $"{window.ActualWidth} x {window.ActualHeight}");
            Check(Math.Abs(window.Left * scale + 30000) < 2 && Math.Abs(window.Top * scale + 30000) < 2, $"in the middle of it: {window.Left}, {window.Top}");
            foreach (var page in AdvancedPages(window))
            {
                Go(window, page.Title); Ready(window); Settle();
                Check(Overflowing(window) is var cut && cut.Length == 0, page.Title + ": " + string.Join(", ", cut));
                var place = Rail(window, "Page" + page.Title).TranslatePoint(new Point(), Find<StackPanel>(window, "RailFoot")).Y;
                Check(place < -40 && place > -LittleRoom.Height, $"the rail shows the open page: {page.Title}, {place}");
                Picture(window, output, "screen-" + page.Title.ToLowerInvariant(), Palette.Dark);
            }
            window.Width = 560; Settle();
            Check(Overflowing(window) is var narrow && narrow.Length == 0, string.Join(", ", narrow));
            Picture(window, output, "screen-560", Palette.Dark);
            // What it opens fits there too.
            var dialog = new DrivingControlsWindow { ShowActivated = false };
            new Owning(window).Take(dialog);
            Check((dialog.MaxHeight, dialog.MinHeight) == (LittleRoom.Height, LittleRoom.Height));
            dialog.Close();
        }
        finally { Screens.Pretended = null; window.Close(); Forget(); File.Delete(LauncherSettings.WindowPath); }
    }
    private static readonly Size LittleRoom = new(960, 492); // Without the taskbar.
    private sealed class Owning(Window owner) : Dialogs(owner) { public void Take(DialogWindow window) => Own(window); }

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
        LauncherSettings.Save(Race); LauncherSettings.SaveWindow(new LauncherWindow(AdvancedView: true, NoteSeen: true));
        File.WriteAllText(VrPerformance.StorePath, JsonSerializer.Serialize(new VrPerformance(new DateTime(2026, 12, 20, 19, 0, 0, DateTimeKind.Utc), 90, 300, 88, 81, .09, BalancedQuality, "off", 100, 2457, 2611, 80, 80)));
        foreach (var width in new[] { 1180, 900, 600 })
        {
            var window = Open(game, width);
            window.Launcher.UseCatalog(Catalog); window.Launcher.UseHeadset(SelfTests.Quest3);
            Pick(window, "SessionCar", "sls");
            Ready(window);
            foreach (var palette in Enum.GetValues<Palette>()) Picture(window, output, "session-" + width, palette);
            DarkContrast(app); Picture(window, output, "session-" + width, null);
            var unscrolled = Find<ScrollViewer>(window, "PageScroll");
            Check(unscrolled.ScrollableWidth == 0 && Overflowing(window) is var cut && cut.Length == 0, $"at {width}: {string.Join(", ", Overflowing(window))}");
            unscrolled.ScrollToBottom(); Settle();
            Picture(window, output, "session-end-" + width, Palette.Dark);
            window.Close();
        }
        EveryPage(output, game);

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

    // Texts, buttons and editors that do not fit: past the window's edge (at its end only where nothing scrolls), or cut off by their own place.
    private static string[] Overflowing(Window window) =>
        [.. Descendants(window).OfType<FrameworkElement>().Where(element => element.IsVisible && element is TextBlock or ButtonBase or Selector or NumberEditor)
            .Where(element => element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize)) is var box && (box.Left < -1 || box.Right > window.ActualWidth + 1 || box.Bottom > window.ActualHeight + 1 && !Scrolls(element)) ||
                              element is not TextBlock { TextTrimming: not TextTrimming.None } && LayoutInformation.GetLayoutClip(element) is not null)
            .Select(element => element is TextBlock text ? text.Text : element.GetType().Name + " " + element.Name)];

    private static bool Scrolls(DependencyObject? element) =>
        element is not null && (element is ScrollViewer { VerticalScrollBarVisibility: ScrollBarVisibility.Auto or ScrollBarVisibility.Visible } || Scrolls(VisualTreeHelper.GetParent(element)));

    // One of Windows' dark contrast themes (Night sky), which this PC need not use: the system's colours replaced.
    private static void DarkContrast(System.Windows.Application app)
    {
        Themes.Show(app, Palette.HighContrast);
        Dictionary<object, string> night = new(ReferenceEqualityComparer.Instance)
        {
            [SystemColors.WindowBrush] = "#000000", [SystemColors.WindowTextBrush] = "#FFFFFF", [SystemColors.HighlightBrush] = "#D6B4FD", [SystemColors.HighlightTextBrush] = "#2B2B2B",
            [SystemColors.HotTrackBrush] = "#8080FF", [SystemColors.GrayTextBrush] = "#A6A6A6",
        };
        foreach (var key in app.Resources.Keys.Cast<object>().ToArray())
            if (app.Resources[key] is Brush brush && night.TryGetValue(brush, out var colour)) app.Resources[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour));
    }

    // Without a palette: as it is.
    private static void Picture(FrameworkElement element, string output, string name, Palette? palette)
    {
        if (palette is { } shown) Themes.Show(System.Windows.Application.Current, shown);
        Settle();
        Save([element], element.RenderSize, VisualTreeHelper.GetDpi(element).DpiScaleX, output, name, palette);
    }

    // At the screen's own scaling, which the layout is rounded to: at another one, thin strokes disappear.
    private static void Save(Visual[] visuals, Size size, double scale, string output, string name, Palette? palette)
    {
        var picture = new RenderTargetBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        foreach (var visual in visuals) picture.Render(visual);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(Path.Combine(output, $"modern-{name}-{palette?.ToString().ToLowerInvariant() ?? "darkcontrast"}.png"));
        encoder.Save(file);
    }

    // Every control style of the theme, enabled and disabled.
    private static void Controls(string output)
    {
        System.Windows.Style Named(string key) => (System.Windows.Style)System.Windows.Application.Current.FindResource(key);
        Choice[] three = [new("a", "Off"), new("b", "At night"), new("c", "Always")];
        FrameworkElement[] Rows(bool enabled)
        {
            return
            [
                new SettingRow { Label = "Buttons", IsEnabled = enabled, Content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { new Button { Content = "Refresh headset", VerticalAlignment = VerticalAlignment.Center }, new Button { Content = "Launch VR", Style = Named("LaunchVr"), Height = 74, Margin = new(20, 0, 0, 0) } } } },
                new SettingRow { Label = "Segments", IsEnabled = enabled, Content = new ListBox { Style = Named("Segments"), ItemsSource = three, SelectedIndex = 1 } },
                new SettingRow { Label = "List", IsEnabled = enabled, Content = new ComboBox { ItemsSource = three, SelectedIndex = 2 } },
                new SettingRow { Label = "Stepper", IsEnabled = enabled, Content = new Stepper { Value = 7 } },
                new SettingRow { Label = "Slider and number", IsEnabled = enabled, Content = new ValueSlider { Suffix = "%", Maximum = 200, Value = 135, Mark = 50, MarkText = "50% suggested minimum" } },
                new SettingRow { Label = "Key", IsEnabled = enabled, Content = new KeyButton { Label = "Ctrl + F9" } },
                new SettingRow { Label = "Nothing chosen", IsEnabled = enabled, Content = new ComboBox { ItemsSource = three, Tag = "The game's own presets" } },
                new SettingRow { Label = "Text", IsEnabled = enabled, Content = new TextBox { Text = "My second career" } },
                new SettingRow { Label = "Switches", IsEnabled = enabled, Content = new StackPanel { Children = { new CheckBox { Style = Named("Switch"), IsChecked = true, Content = "On" }, new CheckBox { Style = Named("Switch"), Content = "Off", Margin = new(0, 8, 0, 0) } } } },
                new SettingRow { Label = "Ticks", IsEnabled = enabled, Content = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { new CheckBox { IsChecked = true, Content = "Rev dial", Margin = new(0, 0, 20, 0) }, new CheckBox { Content = "Track map" } } } },
                new ListBox { Style = Named("Cards"), IsEnabled = enabled, SelectedIndex = 1, ItemsSource = new Choice[] { new("a", "Game settings", "The quality you chose in GRID Autosport"), new("b", "VR Balanced", "High quality, Medium crowd, VR anti-aliasing Off"), new("c", "Potato / Low-End", "Ultra Low, anti-aliasing Off, 70% render scale") } },
            ];
        }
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
