namespace GRIDAutosportVR.Wpf;

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;

// The windows the new launcher opens over its own: what the player does in them, through Dialogs, and
// pictures of them. They are shown off-screen without the focus, with devices that answer as told.
internal static partial class ModernWindowTests
{
    // Shows every window a window opens and does what Next says in it.
    private sealed class Player(Window owner) : Dialogs(owner)
    {
        public readonly Queue<Action<DialogWindow>> Next = [];
        public string? File;
        public string Told = "";
        protected override bool Show(DialogWindow window)
        {
            Place(window);
            if (window is MessageWindow && Next.Count == 0) Told = Find<TextBox>(window, "Words").Text; else Next.Dequeue()(window);
            window.Close(); Settle();
            return window.Accepted;
        }
        public override string? SaveBindings() => File;
        public override string? LoadBindings() => File;
    }

    private static T Place<T>(T window) where T : DialogWindow
    {
        window.ShowActivated = false; window.WindowStartupLocation = WindowStartupLocation.Manual; window.Left = window.Top = -30000;
        window.Show(); Settle();
        return window;
    }

    private static Player PlayerOf(DialogWindow window) { var player = new Player(window); window.Dialogs = player; return player; }

    // A wheel and an Xbox controller at rest, until a test moves them.
    private sealed class TestDevices : IDrivingDevices
    {
        public static readonly DrivingInput.Device Wheel = new(0, "{6F1D2B60-D5A0-11CF-BFC7-444553540000}", "Logitech G HUB G923 Racing Wheel for PlayStation 4 and PC USB", "{C266046D-0000-0000-0000-504944564944}"),
            Pad = new(1, "xinput:0", "Xbox controller 1", "xinput_pad");
        public readonly Dictionary<string, DrivingInput.Sample> Now = [];
        public DrivingInput.Device? Playing;
        public int Opened;
        public bool Gone;

        public TestDevices()
        {
            foreach (var device in new[] { Wheel, Pad }) Now[device.Id] = DrivingInput.Sample.Empty() with { Connected = 1, Axes = device.Xbox ? 0x3Fu : 0xFFu };
            Now[Wheel.Id].Values[1] = Now[Wheel.Id].Values[2] = 1; // Pedals rest at one end.
        }

        public IReadOnlyList<DrivingInput.Device> Devices => Gone ? [] : [Wheel, Pad];
        public DrivingInput.Sample Read(DrivingInput.Device device) => Now[device.Id].Copy();
        public bool FeedbackAvailable => true;
        public int Feedback(DrivingInput.Device device, uint milliseconds) { Playing = milliseconds > 0 && device.Xbox ? device : null; return device.Xbox ? 1 : -1; }
        public (uint Step, int Result)? FeedbackError() => null;
        public int[] FeedbackShapeResults() => [];
        public void Dispose() { }
    }

    private static void Dialogs(string output)
    {
        var open = DrivingInput.Open;
        var devices = new TestDevices();
        DrivingInput.Open = window => { ++devices.Opened; if (window == 0) throw new InvalidOperationException("DirectInput needs a window."); return devices; };
        try
        {
            Messages(output);
            Binding(output, devices);
            Bindings(output, devices);
            Inputs(output, devices);
            Layers(output);
            NewCareer(output);
            Textures(output);
            Help(output);
            Progress(output);
        }
        finally { DrivingInput.Open = open; File.Delete(GRIDAutosportVR.DrivingControls.SettingsPath); }
    }

    // In every palette, and nothing cut off: neither at its size nor at its smallest.
    private static void Pictures(DialogWindow window, string output, string name)
    {
        foreach (var palette in Enum.GetValues<Palette>()) Picture(window, output, "dialog-" + name, palette);
        Fits(window, name);
        foreach (var control in Descendants(window).OfType<Control>().Where(control => control.IsVisible && control is Selector or Stepper or CheckBox or TextBox or Button or Slider or ProgressBar or RadioButton))
            Check(UIElementAutomationPeer.CreatePeerForElement(control).GetName().Length > 0, $"{name}: {control.GetType().Name} {control.Name} has no name");
        Check(window is { Title.Length: > 0, Heading.Length: > 0, ShowInTaskbar: false });
        if (window.ResizeMode != ResizeMode.NoResize)
        {
            window.Width = window.MinWidth; window.Height = window.MinHeight; Settle();
            Picture(window, output, $"dialog-{name}-small", Palette.Dark);
            Fits(window, name + " at its smallest");
            window.Width = LittleRoom.Width; window.Height = LittleRoom.Height;
        }
        // The rest of the test goes on with a window that has little room.
        window.Fit(LittleRoom); Settle();
        Picture(window, output, $"dialog-{name}-screen", Palette.Dark);
        Fits(window, name + " on a small screen"); Check(window.ActualHeight <= LittleRoom.Height && window.ActualWidth <= LittleRoom.Width);
    }

    private static void Fits(DialogWindow window, string name) => Check(Overflowing(window) is var cut && cut.Length == 0, $"{name}: {string.Join(", ", cut)}");

    private static void Messages(string output)
    {
        var owner = new Window { ShowActivated = false, ShowInTaskbar = false, Left = -30000, Top = -30000, WindowStartupLocation = WindowStartupLocation.Manual }; owner.Show();
        try
        {
            var player = new Player(owner);
            player.Next.Enqueue(window =>
            {
                Check(window.Title == "Delete profile" && Find<TextBox>(window, "Words").Text == "Delete profile Second and its career saves? This cannot be undone.");
                Check(Find<Button>(window, "No") is { IsCancel: true, Content: "No" } && !Find<Button>(window, "Yes").IsDefault && FocusManager.GetFocusedElement(window) == Find<Button>(window, "No"), "No is what Enter and Escape choose");
                Pictures(window, output, "question");
            });
            Check(!player.Confirm("Delete profile Second and its career saves? This cannot be undone.", "Delete profile"), "closing a question is No");
            player.Next.Enqueue(window => Press(Find<Button>(window, "No"))); Check(!player.Confirm("?", "Question"));
            player.Next.Enqueue(window => Press(Find<Button>(window, "Yes"))); Check(player.Confirm("?", "Question"));
            player.Next.Enqueue(window => { Check(Find<Button>(window, "Yes").Content is "Switch" && Find<Button>(window, "No").Content is "Cancel"); Pictures(window, output, "advanced"); Press(Find<Button>(window, "Yes")); });
            Check(player.ShowAdvanced());
            player.Next.Enqueue(window => { Check(Find<Button>(window, "Instead").Content is "Discard" && FocusManager.GetFocusedElement(window) == Find<Button>(window, "Yes")); Pictures(window, output, "unsaved"); });
            Check(player.Unsaved() == UnsavedAnswer.Cancel, "closing it changes nothing");
            foreach (var (button, answer) in new[] { ("Yes", UnsavedAnswer.Save), ("Instead", UnsavedAnswer.Discard), ("No", UnsavedAnswer.Cancel) })
            {
                player.Next.Enqueue(window => Press(Find<Button>(window, button)));
                Check(player.Unsaved() == answer);
            }
            player.Next.Enqueue(window => { Check(!Find<Button>(window, "Yes").IsVisible && !Find<Button>(window, "Instead").IsVisible && Find<Button>(window, "No").Content is "OK"); Pictures(window, output, "message"); });
            player.Tell("driving-controls.json could not be written: access to the path is denied.", "Driving controls");
            player.Next.Enqueue(window =>
            {
                Check(window.ActualHeight <= SystemParameters.WorkArea.Height && Descendants(window).OfType<ScrollViewer>().Any(viewer => viewer.ScrollableHeight > 100), "a long message scrolls");
            });
            player.Tell(string.Join("\n", Enumerable.Range(1, 200)), "Long");
        }
        finally { owner.Close(); }
    }

    // Binds as the wizard and for one action, by key and by device.
    private static void Binding(string output, TestDevices devices)
    {
        var now = 0L; var down = 0;
        void Pass(BindingWindow window, int milliseconds = 2000) { for (var end = now + milliseconds; now < end && !window.Binder.Done; now += DrivingBinder.PollInterval) window.Binder.Poll(now, key => key == down); }

        // One key. Escape, F10 and Space are keys like any other; Tab still moves through the window.
        foreach (var (key, code, system) in new[] { (Key.Escape, 0x1B, false), (Key.F10, 0x79, true), (Key.Space, 0x20, false), (Key.Return, 0x0D, false) })
        {
            var single = Place(new BindingWindow("Pause", keyboard: true));
            Check(single.Heading == "Pause" && !Find<FrameworkElement>(single, "Steps").IsVisible && !Find<FrameworkElement>(single, "Batch").IsVisible && !Find<ComboBox>(single, "Devices").IsVisible);
            Check(!Descendants(single).OfType<Button>().Any(button => button.IsCancel || button.IsDefault), "no button takes Escape or Enter");
            Check(!Down(Find<Button>(single, "TryAgain"), Key.Tab) && Down(Find<Button>(single, "TryAgain"), key, system));
            Check(Text(single, "Status").EndsWith("— release to continue."), Text(single, "Status"));
            down = code; Pass(single, 400); Check(single.IsVisible, "waits for the release");
            down = 0; Pass(single);
            Check(!single.IsVisible && single.Accepted && single.Bound.Single() is { Keyboard: true, Action: "Pause" } bound && bound.Input == GRIDAutosportVR.DrivingControls.KeyInput(code), key.ToString());
        }

        // The wizard: Essentials, then a question before each batch. Closing it keeps the finished ones.
        List<string> said = []; Action<string> hear = said.Add; Announcer.Announced += hear;
        var window = Place(new BindingWindow(null, keyboard: false));
        Check(window.Heading == "Steer Left" && Text(window, "Batch") == "Essentials — batch 1 of 6" && Text(window, "StepCount") == "1 of 11" && Find<RateBar>(window, "StepsDone") is { Cells: 11, Share: 0 });
        Pass(window); Check(Text(window, "Status") == "Ready — move an axis or press a button.", Text(window, "Status"));
        Pictures(window, output, "binding");
        devices.Now[TestDevices.Wheel.Id].Values[0] = -.9f; Pass(window, 400); Settle();
        Check(Text(window, "Status").Contains("release / return to rest"), Text(window, "Status"));
        devices.Now[TestDevices.Wheel.Id].Values[0] = 0; Pass(window, 400); Settle();
        Check(said.Count(words => words.StartsWith("Steer Left. ")) == 1 && said.Any(words => words.EndsWith("release / return to rest.")) && said.Last(words => words.StartsWith("Steer ")).StartsWith("Steer Right. "), string.Join(" | ", said));
        Announcer.Announced -= hear;
        Check(window.Heading == "Steer Right" && Text(window, "StepCount") == "2 of 11" && window.Binder.Bindings.Count == 0, "a batch counts once it is finished: " + window.Heading);
        for (var i = 0; i < 10; ++i) Press(Find<Button>(window, "SkipStep"));
        Check(window.Heading == "H-pattern shifter?" && Find<Button>(window, "BindBatch") is { IsVisible: true, Content: "Bind H-pattern shifter" } && !Find<Button>(window, "SkipStep").IsVisible && !Find<FrameworkElement>(window, "Capture").IsVisible);
        Pictures(window, output, "binding-question");
        Press(Find<Button>(window, "SkipBatch")); Check(window.Heading == "Team radio?");
        Press(Find<Button>(window, "BindBatch")); Check(window.Heading == "Radio Car Health" && Text(window, "Batch") == "Team radio — batch 3 of 6");
        Press(Find<Button>(window, "CancelBinding"));
        Check(!window.IsVisible && window.Accepted && window.Bound.Single() is { Action: "Steer Left", Device: var name } && name == TestDevices.Wheel.Name);
        var cancelled = Place(new BindingWindow(null, keyboard: false)); cancelled.Close();
        Check(!cancelled.Accepted && cancelled.Bound.Count == 0);

        // One device, another kind of input, and the keyboard instead.
        window = Place(new BindingWindow("Gear Up", keyboard: false, allDevices: false));
        Check(Find<ComboBox>(window, "Devices") is { IsVisible: true, SelectedIndex: 0 } && window.Binder.Device == TestDevices.Wheel && !window.ListensToAllDevices);
        Find<ComboBox>(window, "Devices").SelectedIndex = 1; Settle(); Check(window.Binder.Device == TestDevices.Pad);
        Find<ListBox>(window, "Filter").SelectedIndex = 2; Check(window.Binder.Filter == 2);
        Press(Find<CheckBox>(window, "AllDevices")); Check(window.ListensToAllDevices && !Find<ComboBox>(window, "Devices").IsVisible);
        Press(Find<CheckBox>(window, "AllDevices")); Check(!window.ListensToAllDevices && window.Binder.Device == TestDevices.Pad);
        Find<ListBox>(window, "Source").Pick("keyboard"); Settle(); Check(window.Binder.Keyboard && !Find<FrameworkElement>(window, "DeviceOptions").IsVisible);
        Find<ListBox>(window, "Source").Pick("devices"); Settle();
        var opened = devices.Opened; devices.Gone = true; Press(Find<Button>(window, "RefreshDevices")); Pass(window, 100);
        Check(devices.Opened == opened + 1 && Find<ComboBox>(window, "Devices").Items.Count == 0 && Text(window, "Status").StartsWith("Connect a device and Refresh"), Text(window, "Status"));
        devices.Gone = false; window.Close();
        Check(!window.Accepted);

        // A button for recentering: nothing but a device's buttons.
        window = Place(new BindingWindow("Recenter", keyboard: false, buttonOnly: true));
        Check(window.Heading == "Bind Recenter" && window.Title.EndsWith("Bind recenter") && !Find<FrameworkElement>(window, "SourceRow").IsVisible && !Find<FrameworkElement>(window, "FilterRow").IsVisible && Find<CheckBox>(window, "AllDevices").IsVisible);
        Check(!Down(window, Key.Escape), "a key is not taken");
        Pass(window); devices.Now[TestDevices.Pad.Id].Buttons[13] = 1; Pass(window, 400); devices.Now[TestDevices.Pad.Id].Buttons[13] = 0; Pass(window, 1000);
        Check(!window.IsVisible && window.Bound.Single() is { Input: "xinput_button_b", DeviceId: "xinput:0" });
    }

    // The table, against the settings file.
    private static void Bindings(string output, TestDevices devices)
    {
        File.Delete(GRIDAutosportVR.DrivingControls.SettingsPath);
        var window = Place(new DrivingControlsWindow()); var player = PlayerOf(window);
        var list = Find<ListBox>(window, "Bindings");
        IReadOnlyList<DrivingRow> Rows() => (IReadOnlyList<DrivingRow>)list.ItemsSource;
        void Select(string action) { list.SelectedItem = Rows().First(row => row.Action == action); Settle(); }
        Check(Rows().Count == GRIDAutosportVR.DrivingControls.Actions.Length && Rows().All(row => row.Binding is null) && Find<CheckBox>(window, "BindingsOn").IsChecked == false && Text(window, "SelectedAction") == "Steer Left");
        Check(!Find<Button>(window, "Calibrate").IsEnabled && !Find<Button>(window, "Remove").IsEnabled && !Find<Button>(window, "ResetAction").IsEnabled && Find<Button>(window, "BindKey").IsEnabled);

        Press(Find<Button>(window, "XboxPreset"));
        var expected = new GRIDAutosportVR.DrivingControls { Enabled = true }; expected.ApplyXboxPreset();
        Check(Find<CheckBox>(window, "BindingsOn").IsChecked == true && Rows().Count(row => row.Binding is not null) == expected.Bindings.Count);

        // A key for the selected action, and one that is cancelled.
        Select("Pause");
        player.Next.Enqueue(each => { Check(Down(each, Key.P)); ((BindingWindow)each).Binder.Poll(0, _ => false); ((BindingWindow)each).Binder.Poll(200, _ => false); });
        Press(Find<Button>(window, "BindKey"));
        expected.Assign(new() { Action = "Pause", Device = "Keyboard", DeviceType = "keyboard", DeviceId = "keyboard", Input = GRIDAutosportVR.DrivingControls.KeyInput(0x50)! });
        Check(Rows().Count(row => row.Action == "Pause" && row.Binding is { Keyboard: true }) == 1 && Text(window, "SelectedAction") == "Pause");
        player.Next.Enqueue(each => { Check(((BindingWindow)each).Binder is { Keyboard: false, Wizard: false, AllDevices: true }); Press(Find<CheckBox>(each, "AllDevices")); });
        Press(Find<Button>(window, "BindDevice"));

        // Calibration: only for an axis or button of a device.
        list.SelectedItem = Rows().Single(row => row.Action == "Pause" && row.Binding is { Keyboard: true }); Settle();
        Check(!Find<Button>(window, "Calibrate").IsEnabled && Find<Button>(window, "Remove").IsEnabled);
        Select("Accelerate"); Check(Find<Button>(window, "Calibrate").IsEnabled);
        player.Next.Enqueue(each =>
        {
            var calibration = (CalibrationWindow)each;
            Check(each.Heading == "Calibrate Accelerate" && Find<ListBox>(each, "Direction").Items.Count == 4 && Find<Button>(each, "Apply").IsDefault);
            var (dead, saturation) = (Find<ValueSlider>(each, "Deadzone"), Find<ValueSlider>(each, "Saturation"));
            dead.Value = 4.567m; Check(dead.Value == 4.57m, "hundredths can be typed: " + dead.Value);
            Pictures(each, output, "calibration");
            Find<ListBox>(each, "Direction").Pick("uniDirNeg"); Press(Find<Button>(each, "Apply"));
            Check(each.IsVisible && Text(each, "Problem") == "Accelerate: Xbox triggers must increase when pressed.", Text(each, "Problem"));
            Find<ListBox>(each, "Direction").Pick("uniDirPos");
            dead.Value = 50; saturation.Value = 40; Press(Find<Button>(each, "Apply"));
            Check(each.IsVisible && !each.Accepted && Text(each, "Problem") == "Deadzone must be below saturation."); Fits(each, "a refused calibration");
            Press(Find<Button>(each, "ResetCalibration")); Check(dead.Value == 0 && saturation.Value == 100);
            dead.Value = 5; saturation.Value = 90; Press(Find<Button>(each, "Apply"));
            Check(!each.IsVisible && calibration.Calibrated is { DeadZone: .05m, Saturation: .9m, Calibration: "uniDirPos" });
        });
        Press(Find<Button>(window, "Calibrate"));
        expected.Assign(expected.Bindings.Single(binding => binding.Action == "Accelerate") with { Calibration = "uniDirPos", DeadZone = .05m, Saturation = .9m });
        Check(list.SelectedItem is DrivingRow { Action: "Accelerate" } row && row.DeadZone == .05m.ToString("P0") && row.Saturation == .9m.ToString("P0"));

        // Remove takes one binding, Reset action every one of its action.
        Select("Look Back"); Press(Find<Button>(window, "Remove")); expected.Bindings.RemoveAll(binding => binding.Action == "Look Back");
        Check(list.SelectedItem is DrivingRow { Action: "Look Back", Binding: null } && !Find<Button>(window, "Remove").IsEnabled);
        Select("Pause"); Press(Find<Button>(window, "ResetAction")); expected.Bindings.RemoveAll(binding => binding.Action == "Pause");
        player.Next.Enqueue(each => Check(each is LiveInputWindow && Descendants(each).OfType<DevicePanel>().Count() == 2));
        Press(Find<Button>(window, "LiveInputs"));
        Check(player.Next.Count == 0 && player.Told.Length == 0, player.Told);
        Select("Accelerate"); list.ScrollIntoView(Rows()[0]); Pictures(window, output, "driving-controls");

        // Profiles: a file, loaded without being kept yet.
        player.File = Path.Combine(LauncherSettings.DataDirectory, "bindings-test.json");
        Press(Find<Button>(window, "SaveProfile")); var profile = File.ReadAllText(player.File);
        Press(Find<CheckBox>(window, "BindingsOn")); foreach (var action in new[] { "Brake", "Accelerate" }) { Select(action); Press(Find<Button>(window, "ResetAction")); }
        Press(Find<Button>(window, "LoadProfile")); Check(Find<CheckBox>(window, "BindingsOn").IsChecked == true && Rows().Any(each => each is { Action: "Brake", Binding: not null }));
        File.WriteAllText(player.File, "{"); Press(Find<Button>(window, "LoadProfile"));
        Check(player.Told.Length > 0 && Rows().Any(each => each is { Action: "Brake", Binding: not null }), "a damaged file is refused and changes nothing");
        File.Delete(player.File);

        // Save writes what Classic would.
        Check(!File.Exists(GRIDAutosportVR.DrivingControls.SettingsPath) && !window.Accepted);
        Directory.CreateDirectory(GRIDAutosportVR.DrivingControls.SettingsPath); player.Told = ""; // Nothing can be written over a folder.
        Press(Find<Button>(window, "Save")); Check(window.IsVisible && !window.Accepted && player.Told.Length > 0, "a file that cannot be written is told and keeps the window open");
        Directory.Delete(GRIDAutosportVR.DrivingControls.SettingsPath);
        Press(Find<Button>(window, "Save"));
        Check(!window.IsVisible && window.Accepted);
        var written = File.ReadAllText(GRIDAutosportVR.DrivingControls.SettingsPath);
        expected.SaveForNextLaunch();
        Check(written == File.ReadAllText(GRIDAutosportVR.DrivingControls.SettingsPath) && written == profile, "the saved bindings are not the ones made");

        // The wizard changes only what it bound, and Cancel nothing.
        window = Place(new DrivingControlsWindow()); player = PlayerOf(window);
        player.Next.Enqueue(each =>
        {
            var binder = ((BindingWindow)each).Binder; Check(binder.Wizard);
            binder.Next(new() { Action = "Steer Left", Device = TestDevices.Wheel.Name, DeviceId = TestDevices.Wheel.Id, DeviceType = TestDevices.Wheel.Product, Input = "di_x_axis", Calibration = "biDirLower" });
            while (!binder.Asking) binder.Next(null);
        });
        Press(Find<Button>(window, "Wizard"));
        list = Find<ListBox>(window, "Bindings"); Check(Rows().Count(each => each.Action == "Steer Left") == 2);
        window.Close();
        Check(!window.Accepted && File.ReadAllText(GRIDAutosportVR.DrivingControls.SettingsPath) == written);
    }

    private static void Inputs(string output, TestDevices devices)
    {
        Check(AxisMeter.Filled(0, false, 100) == (50, 50) && AxisMeter.Filled(-1, false, 100) == (0, 50) && AxisMeter.Filled(.5, false, 100) == (50, 75) && AxisMeter.Filled(.5, true, 100) == (0, 50) && AxisMeter.Filled(-1, true, 100) == (0, 0));
        var window = Place(new LiveInputWindow([WheelButton with { Device = "A wheel that is not connected", DeviceId = "{00000000-0000-0000-0000-000000000001}" }]));
        var wheel = Descendants(window).OfType<DevicePanel>().First(); var pad = Descendants(window).OfType<DevicePanel>().Last();
        Check(Text(window, "Status") == "Live — 2 of 2 detected devices connected" && wheel.Device == TestDevices.Wheel && Descendants(wheel).OfType<AxisMeter>().Count() == 8 && Descendants(pad).OfType<AxisMeter>().Count() == 6, Text(window, "Status"));
        Check(Descendants(window).OfType<TextBlock>().Any(text => text.Text.StartsWith("Saved device not connected: A wheel that is not connected")));
        devices.Now[TestDevices.Wheel.Id].Values[0] = -.42f; devices.Now[TestDevices.Wheel.Id].Buttons[3] = 1; devices.Now[TestDevices.Wheel.Id].Pov[0] = 9000;
        devices.Now[TestDevices.Pad.Id].Values[4] = .75f; devices.Now[TestDevices.Pad.Id].Buttons[12] = 1;
        window.Poll(); Settle();
        string[] Words(DevicePanel panel) => [.. Descendants(panel).OfType<TextBlock>().Select(text => text.Text)];
        Check(Words(wheel).Contains(LiveInput.AxisText(-.42f)) && Words(wheel).Contains("3") && Words(wheel).Any(text => text.StartsWith("0: 90°")), string.Join(" | ", Words(wheel)));
        Check(Words(pad).Contains(LiveInput.AxisText(.75f)) && Words(pad).Contains("button a") && Words(pad).Contains("Shown under buttons"), string.Join(" | ", Words(pad)));
        Pictures(window, output, "live-input");
        Press(pad.Test); Check(devices.Playing == TestDevices.Pad && Text(window, "TestResult") == "Rumbling Xbox controller 1 for one second.");
        Check(WaitFor(() => devices.Playing is null, 5), "the test stops after a second");
        Press(wheel.Test); Check(Text(window, "TestResult").Contains("reports no force feedback"));
        devices.Now[TestDevices.Pad.Id] = devices.Now[TestDevices.Pad.Id] with { Connected = 0 }; window.Poll(); Settle();
        Check(Text(window, "Status") == "Live — 1 of 2 detected devices connected" && Words(pad).Contains("Disconnected · xinput:0"));
        devices.Gone = true; Press(Find<Button>(window, "RefreshDevices")); Check(Text(window, "Status").StartsWith("No controllers detected.") && !Descendants(window).OfType<DevicePanel>().Any());
        devices.Gone = false; Press(pad.Test); // A panel that is gone does nothing harmful.
        window.Close();
        foreach (var device in new TestDevices().Now) devices.Now[device.Key] = device.Value;
    }

    private static void Layers(string output)
    {
        VrLayerBypass reshade = new("XR_APILAYER_reshade", @"C:\ReShade\reshade.json", new string('A', 64), @"C:\ReShade\ReShade64.dll", "DISABLE_XR_APILAYER_reshade"),
            obs = new("XR_APILAYER_NOVENDOR_OBSMirror", @"C:\OBS\obs-mirror.json", new string('B', 64), @"C:\OBS\obs-mirror.dll", "DISABLE_XR_APILAYER_NOVENDOR_OBSMirror");
        var recovery = new VrLayerRecovery("The headset check failed.", [reshade, obs], string.Join("\r\n", Enumerable.Repeat("XR_LOADER: could not load a layer.", 30)));
        var owner = new Window { ShowActivated = false, ShowInTaskbar = false, Left = -30000, Top = -30000, WindowStartupLocation = WindowStartupLocation.Manual }; owner.Show();
        try
        {
            var player = new Player(owner);
            player.Next.Enqueue(window =>
            {
                Check(Find<Button>(window, "CancelLayerRecovery").IsCancel && FocusManager.GetFocusedElement(window) == Find<Button>(window, "CancelLayerRecovery") && Find<CheckBox>(window, "RememberLayerBypass").IsChecked == false);
                Check(Text(window, "LayerConsequences").Contains("ReShade: ReShade OpenXR effects will be unavailable.") && !Find<TextBox>(window, "LayerFailureDetails").IsVisible);
                Pictures(window, output, "layer-recovery");
                Press(Find<Button>(window, "ShowLayerDetails")); Check(Find<TextBox>(window, "LayerFailureDetails") is { IsVisible: true, Text: var details } && details == recovery.Details && Find<Button>(window, "ShowLayerDetails").Content is "Hide details");
                Pictures(window, output, "layer-recovery-details");
                Press(Find<Button>(window, "ShowLayerDetails")); Check(!Find<TextBox>(window, "LayerFailureDetails").IsVisible);
            });
            Check(player.LayerRecovery(recovery) == new VrLayerRecoveryChoice(false, false));
            player.Next.Enqueue(window => { Press(Find<CheckBox>(window, "RememberLayerBypass")); Press(Find<Button>(window, "RetryWithoutLayers")); });
            Check(player.LayerRecovery(recovery) == new VrLayerRecoveryChoice(true, true));

            VrApiLayers.Remember([reshade, obs]);
            player.Next.Enqueue(window =>
            {
                var list = Find<ListBox>(window, "RememberedLayerBypasses");
                Check(list.Items.Count == 2 && list.SelectedIndex == 0 && Text(window, "LayerBypassSummary") == VrApiLayers.ListSummary(2));
                Pictures(window, output, "layers");
                var first = ((VrLayerBypass)list.SelectedItem).LayerName;
                Press(Find<Button>(window, "ReenableLayer")); Check(list.Items.Count == 1 && VrApiLayers.Remembered().Single().LayerName != first);
                Press(Find<Button>(window, "ReenableLayer")); Check(list.Items.Count == 0 && !Find<Button>(window, "ReenableLayer").IsEnabled && Text(window, "LayerBypassSummary").StartsWith("No OpenXR layers"));
            });
            player.LayerBypasses();
        }
        finally { owner.Close(); File.Delete(VrApiLayers.PreferencesPath); }
    }

    private static void NewCareer(string output)
    {
        var folder = Path.Combine(LauncherSettings.DataDirectory, "new-career"); Directory.CreateDirectory(folder);
        var problem = "";
        var store = new ProfileStore(folder, () => { if (problem.Length > 0) throw new IOException(problem); }, () => null, () => "1");
        var window = Place(new CreateCareerWindow(store));
        var (name, create) = (Find<TextBox>(window, "ProfileName"), Find<Button>(window, "Create"));
        var starts = Descendants(window).OfType<RadioButton>().ToArray();
        Check(!create.IsEnabled && create.IsDefault && starts is [{ IsChecked: true, Content: "Fresh career" }, { IsEnabled: true }, { IsEnabled: false, Content: "100% complete career" }]);
        foreach (var (text, valid) in new[] { ("My career", false), ("", false), ("Second", true), ("Zweite_1", false) }) { name.Text = text; Check(create.IsEnabled == valid, text); }
        name.Text = "Second"; Pictures(window, output, "new-career");
        problem = "Close GRID Autosport first."; Press(create);
        Check(window.IsVisible && !window.Accepted && Text(window, "Problem") == problem && create.IsEnabled && Mouse.OverrideCursor is null); Fits(window, "a refused career");
        problem = ""; Press(create);
        Check(!window.IsVisible && window.Accepted && store.SelectedName() == "Second");
        window = Place(new CreateCareerWindow(new ProfileStore(folder, () => { }, () => null, () => "1", _ => { }))); Check(Descendants(window).OfType<RadioButton>().Last().IsEnabled); window.Close();
        Directory.Delete(folder, true);
    }

    // A tiny pack, from a file; another file is refused.
    private static void Textures(string output)
    {
        const string version = "9.9.9-test.2";
        var zip = Path.Combine(LauncherSettings.DataDirectory, "pack-window-test.zip");
        var files = new[] { "abc.dds", "catalog.txt", "README.txt" }.ToDictionary(name => name, name => System.Text.Encoding.ASCII.GetBytes("not a real pack: " + name));
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (var (name, bytes) in files) { using var entry = archive.CreateEntry($"cockpit-textures/{version}/{name}").Open(); entry.Write(bytes); }
        var pack = CockpitPackCatalog.Parse(JsonSerializer.Serialize(new
        {
            schema = 1, version, asset = $"GRIDAutosportVR-CockpitTextures-{version}.zip", zipBytes = new FileInfo(zip).Length, zipSha256 = CockpitTexturePack.Sha256(zip), installedBytes = files.Values.Sum(bytes => (long)bytes.Length), cars = 1,
            files = files.ToDictionary(file => file.Key, file => Convert.ToHexStringLower(SHA256.HashData(file.Value))),
        }));
        var window = Place(new TextureWindow(new(pack, zip)));
        Check(WaitFor(() => !window.IsVisible) && window.Result == new TexturePackResult(false) && CockpitTexturePack.Installed(pack), window.Result.ToString());
        CockpitTexturePack.Remove(pack);
        File.AppendAllText(zip, "x"); window = Place(new TextureWindow(new(pack, zip)));
        Check(WaitFor(() => !window.IsVisible) && window.Result is { Cancelled: false, Failure.Length: > 0 });
        File.Delete(zip);

        // While it runs: closing asks it to stop, and it closes once it has.
        IProgress<TexturePackProgress>? progress = null;
        window = Place(new TextureWindow(new(async (reports, token) => { progress = reports; await Task.Delay(-1, token); })));
        List<string> said = []; Action<string> hear = said.Add; Announcer.Announced += hear;
        for (var percent = 39; percent < 53; ++percent) { progress!.Report(new($"Downloading cockpit textures… {percent}% of 998 MB", percent)); Settle(); }
        Announcer.Announced -= hear; Check(said.SequenceEqual(["Downloading cockpit textures… 50% of 998 MB"]), "not every percent is said: " + string.Join(" | ", said));
        progress!.Report(new("Downloading cockpit textures… 412 of 998 MB", 41)); Settle();
        Check(Text(window, "Message").StartsWith("Downloading") && Find<ProgressBar>(window, "Progress") is { Value: 41, IsIndeterminate: false } && Find<Button>(window, "Cancel").IsEnabled);
        Pictures(window, output, "textures");
        window.Close();
        Check(window.IsVisible && Text(window, "Message") == "Cancelling download…" && !Find<Button>(window, "Cancel").IsEnabled, "it stays until the download has stopped");
        Check(WaitFor(() => !window.IsVisible) && window.Result == new TexturePackResult(true));

        // Once the files are put in place, nothing stops it.
        var done = new TaskCompletionSource();
        window = Place(new TextureWindow(new((reports, _) => { progress = reports; return done.Task; })));
        progress.Report(new("Installing cockpit textures…", 100, CanCancel: false)); Settle();
        Check(Find<ProgressBar>(window, "Progress").IsIndeterminate && !Find<Button>(window, "Cancel").IsEnabled);
        Pictures(window, output, "textures-installing");
        window.Close(); Check(Down(window, Key.Escape) && window.IsVisible && Text(window, "Message").StartsWith("Installing"));
        done.SetResult(); Check(WaitFor(() => !window.IsVisible) && window.Result == new TexturePackResult(false));
    }

    private static void Help(string output)
    {
        // What the README uses becomes a document; what it does not use stays as written.
        List<string> opened = [];
        var document = Markdown.Document("# Title\r\n\r\nOne **bold `code`** line\r\nand [a link](https://example.com/a).\r\n\r\n1. First\r\n\r\n2. Second\r\n- Bullet *as is*\r\n\r\n## Part\r\nSee https://example.com/b.", opened.Add);
        string Words(TextElement element) => new TextRange(element.ContentStart, element.ContentEnd).Text;
        var blocks = document.Blocks.ToArray();
        Check(blocks.Length == 6 && blocks[0] is Paragraph { FontSize: 26 } title && Words(title) == "Title" && AutomationProperties.GetHeadingLevel(title) == AutomationHeadingLevel.Level1, blocks.Length.ToString());
        Check(blocks[1] is Paragraph body && Words(body) == "One bold code line and a link." && body.Inlines.OfType<Bold>().Single().Inlines.Count == 2);
        Check(blocks[2] is List { MarkerStyle: TextMarkerStyle.Decimal, ListItems.Count: 2 } && blocks[3] is List { ListItems.Count: 1 } bullets && Words(bullets).Contains("Bullet *as is*") && blocks[4] is Paragraph { FontSize: 20 });
        foreach (var paragraph in blocks.OfType<Paragraph>()) foreach (var link in paragraph.Inlines.OfType<Hyperlink>()) link.DoClick();
        Check(opened.SequenceEqual(["https://example.com/a", "https://example.com/b"]), string.Join(", ", opened));

        var release = new AppRelease("v9.0.0", ReleaseVersion.Parse("v9.0.0")!, new(Branding.Repository + "/releases/tag/v9.0.0"), null);
        List<bool> checks = [];
        AppRelease? found = release;
        var window = Place(new AboutWindow(null, true, (experimental, _) => { checks.Add(experimental); return Task.FromResult<AppRelease?>(found); }));
        Check(WaitFor(() => window.AvailableUpdate is not null) && Text(window, "UpdateStatus").StartsWith("Update available: v9.0.0. No verified installer is attached") && !Find<Button>(window, "InstallUpdate").IsEnabled && Find<Button>(window, "ReleaseNotes").IsEnabled, Text(window, "UpdateStatus"));
        Check(Find<TextBox>(window, "BuildVersion").Text == BuildInfo.VersionLine && Find<Button>(window, "ReturnToStable").IsVisible == LauncherUpdates.OffersStable && !Find<Button>(window, "CancelDownload").IsVisible && !Find<ProgressBar>(window, "DownloadProgress").IsVisible);
        Check(Find<WrapPanel>(window, "Links").Children.OfType<Button>().Select(button => button.Tag as string).SequenceEqual([null, .. Branding.Pages.Select(page => page.Address)]));
        Pictures(window, output, "about");
        // The two choices are saved at once; the second one asks GitHub again.
        var before = UpdatePreferences.Load();
        Press(Find<CheckBox>(window, "CheckUpdatesAtStartup")); Check(UpdatePreferences.Load() == before with { CheckAtStartup = !before.CheckAtStartup });
        found = null; Press(Find<CheckBox>(window, "IncludeExperimental"));
        Check(WaitFor(() => checks.Count == 2) && checks[1] == !before.Experimental && UpdatePreferences.Load().Experimental == !before.Experimental && Text(window, "UpdateStatus") == "You have the latest available release.");
        before.Save();
        Press(Find<Button>(window, "ShowInstructions")); Check(Find<TabControl>(window, "HelpTabs").SelectedIndex == 1 && Find<FlowDocumentScrollViewer>(window, "InstructionText").IsVisible);
        window.Width = 820; window.Height = 720;
        Find<FlowDocumentScrollViewer>(window, "InstructionText").Document = Markdown.Document("# GRID Autosport VR\n\nPlay GRID Autosport in native stereo VR with head tracking.\n\n## Get started\n\n1. Download `GRIDAutosportVR-<version>-Setup.exe` from [Releases](https://github.com/preseznik/GRIDAutosportVR/releases). Close GRID Autosport, run the installer and choose your GRID Autosport folder.\n2. Open **GRID Autosport VR** from the Start menu.\n\n## While playing\n\n- **Settings → Paths and runtime → VR runtime** picks **OpenXR (system Default)** (your PC's 32-bit OpenXR runtime), **VDXR** (Virtual Desktop; keep SteamVR closed) or **SteamVR**, for the next VR launch only.\n- Press **F10** to recenter.\n" + string.Concat(Enumerable.Repeat("\nMore text, so that the page scrolls.\n", 30)), opened.Add);
        Pictures(window, output, "instructions");
        Check(Descendants(Find<FlowDocumentScrollViewer>(window, "InstructionText")).OfType<ScrollViewer>().First() is { ScrollableWidth: 0, ScrollableHeight: > 100, ComputedHorizontalScrollBarVisibility: not Visibility.Visible });
        window.Close();
        // During a session nothing can be installed.
        window = Place(new AboutWindow(null, false, (_, _) => Task.FromResult<AppRelease?>(release with { Installer = new("Setup.exe", new("https://example.com/"), 1, "") }))); Check(WaitFor(() => window.AvailableUpdate is not null) && !Find<Button>(window, "InstallUpdate").IsEnabled && !Find<Button>(window, "ReturnToStable").IsEnabled);
        window.Close();
        window = Place(new AboutWindow(null, true, (_, _) => throw new IOException("GitHub did not answer."))); Check(WaitFor(() => Text(window, "UpdateStatus") == "Update check failed: GitHub did not answer.") && Find<Button>(window, "CheckUpdates").IsEnabled, Text(window, "UpdateStatus"));
        window.Close();
    }

    private static void Progress(string output)
    {
        var window = Place(new LaunchProgressWindow());
        string Step() => Find<TextBox>(window, "LaunchStep").Text;
        Check(!window.ShowActivated && Step() == "Saving launch settings…" && Text(window, "LaunchElapsed") == "Elapsed: 0:00" && Find<Button>(window, "HideLaunchProgress") is { Content: "Hide", IsCancel: true } && Find<ProgressBar>(window, "LaunchProgressBar").IsIndeterminate);
        window.DisplayProgress(new("Steam is starting GRID Autosport…")); Check(Step() == "Steam is starting GRID Autosport…");
        Check(WaitFor(() => Text(window, "LaunchElapsed") != "Elapsed: 0:00", 5), "the time runs");
        Pictures(window, output, "launch-progress");
        window.DisplayProgress(new("The headset did not answer. Start Virtual Desktop and connect the headset, then launch again.", Failed: true)); Settle();
        Check(window.Title == "GRID Autosport VR launch stopped" && Find<Button>(window, "HideLaunchProgress").Content is "Close" && !Find<ProgressBar>(window, "LaunchProgressBar").IsVisible && Find<FlagMark>(window, "Flag").Flag == LauncherFlag.Red);
        window.DisplayProgress(new("Too late.")); window.DisplayProgress(new("", Finished: true)); Check(window.IsVisible && Step().StartsWith("The headset did not answer."), "a failure stays until it is closed");
        Pictures(window, output, "launch-stopped");
        Press(Find<Button>(window, "HideLaunchProgress")); Check(!window.IsVisible);
        window.DisplayProgress(new("After it is closed.")); ((ILaunchProgress)window).Close();
        window = Place(new LaunchProgressWindow()); window.DisplayProgress(new("VR is running.", Finished: true)); Check(!window.IsVisible, "it closes when VR runs");
    }
}
