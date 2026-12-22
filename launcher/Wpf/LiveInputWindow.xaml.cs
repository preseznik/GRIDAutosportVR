namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

// Every connected device as it is now (LiveInput), while this window has the focus.
internal sealed partial class LiveInputWindow : DialogWindow
{
    private readonly LiveInput live;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(LiveInput.PollInterval) }, testing = new() { Interval = TimeSpan.FromMilliseconds(LiveInput.TestTime) };
    private readonly List<DevicePanel> panels = [];
    private bool open;

    public LiveInputWindow(IReadOnlyList<DrivingBinding> bindings)
    {
        InitializeComponent();
        live = new(bindings);
        Introduction.Note = LiveInput.Introduction;
        RefreshDevices.Click += (_, _) => FindDevices();
        timer.Tick += (_, _) => Poll();
        testing.Tick += (_, _) => StopTest();
        Loaded += (_, _) => FindDevices();
        Activated += (_, _) => { if (open) { Poll(); timer.Start(); } };
        Deactivated += (_, _) => { StopTest(); timer.Stop(); Status.Text = LiveInput.Paused; };
    }

    private void FindDevices()
    {
        StopTest(); timer.Stop(); open = false; panels.Clear(); Devices.Children.Clear(); TestResult.Text = "";
        try
        {
            live.Open(Handle); open = true;
            foreach (var device in live.Devices)
            {
                var panel = new DevicePanel(device, live.TestAvailable); panels.Add(panel); Devices.Children.Add(panel);
                panel.Test.Click += (_, _) => Test(device);
            }
            foreach (var saved in live.Missing)
            {
                var note = new TextBlock { Text = LiveInput.MissingNote(saved), Margin = new(0, 4, 0, 14) };
                note.SetResourceReference(StyleProperty, "Hint"); Devices.Children.Add(note);
            }
            Poll(); timer.Start();
        }
        catch (Exception error) { Status.Text = error.Message; }
    }

    internal void Poll()
    {
        if (!open) return;
        Status.Text = live.Status(panels.Count(panel => { var sample = live.Read(panel.Device); panel.Show(sample); return sample.Connected != 0; }));
    }

    private void Test(DrivingInput.Device device)
    {
        testing.Stop();
        (TestResult.Text, var started) = live.Test(device);
        if (started) testing.Start();
    }

    private void StopTest() { testing.Stop(); live.StopTest(); }

    protected override void OnClosed(EventArgs e) { timer.Stop(); testing.Stop(); live.Dispose(); base.OnClosed(e); }
}

// One device: its axes as meters, its buttons and hats, and the rumble / force feedback test.
internal sealed class DevicePanel : StackPanel
{
    private readonly TextBlock connection = new(), buttons = new() { TextWrapping = TextWrapping.Wrap }, hats = new() { TextWrapping = TextWrapping.Wrap };
    private readonly List<(AxisMeter Meter, TextBlock Value)> axes = [];

    public DevicePanel(DrivingInput.Device device, bool canTest)
    {
        Device = device; Margin = new(0, 0, 0, 22);
        var name = new TextBlock { Text = device.Name, TextWrapping = TextWrapping.Wrap }; name.SetResourceReference(StyleProperty, "H3");
        connection.SetResourceReference(StyleProperty, "Hint"); connection.Margin = new(0, 0, 0, 10);
        var meters = new Columns { Narrowest = 330 };
        foreach (var (axis, i) in LiveInput.Axes(device).Select((axis, i) => (axis, i)))
        {
            var meter = new AxisMeter { Positive = device.Xbox && i >= 4 };
            var value = new TextBlock { TextAlignment = TextAlignment.Right };
            axes.Add((meter, value)); meters.Children.Add(Line(axis, 104, meter, value));
        }
        Test = new Button { Name = "TestFeedback", Content = LiveInput.TestLabel(device), IsEnabled = canTest, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 8, 0, 0) };
        foreach (var part in new UIElement[] { name, connection, meters, Line(LiveInput.ButtonsLabel(device), 160, buttons), Line(LiveInput.HatsLabel, 160, hats), Test }) Children.Add(part);
    }

    public DrivingInput.Device Device { get; }
    public Button Test { get; }

    // A name beside what it names, and a value at the end.
    private static Grid Line(string label, double width, UIElement content, TextBlock? value = null)
    {
        var line = new Grid { Margin = new(0, 0, 0, 7) };
        line.ColumnDefinitions.Add(new() { Width = new(width) }); line.ColumnDefinitions.Add(new()); line.ColumnDefinitions.Add(new() { Width = new(value is null ? 0 : 66) });
        line.Children.Add(new TextBlock { Text = label });
        Grid.SetColumn(content, 1); line.Children.Add(content);
        if (value is not null) { Grid.SetColumn(value, 2); line.Children.Add(value); }
        return line;
    }

    public void Show(DrivingInput.Sample sample)
    {
        connection.Text = LiveInput.Connection(Device, sample);
        for (var i = 0; i < axes.Count; ++i) { var value = LiveInput.Axis(sample, i); axes[i].Meter.Value = value; axes[i].Value.Text = LiveInput.AxisText(value); }
        buttons.Text = LiveInput.ButtonsText(Device, sample); hats.Text = LiveInput.HatsText(Device, sample);
    }
}
