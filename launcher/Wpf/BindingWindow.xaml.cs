namespace GRIDAutosportVR.Wpf;

using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Threading;

// Binds one action, or the wizard's batches of them: shows DrivingBinder and hands it the keys.
internal sealed partial class BindingWindow : DialogWindow
{
    private readonly DrivingBinder binder;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(DrivingBinder.PollInterval) };
    private readonly bool buttonOnly;
    private readonly Announcer announcer;
    private bool filling;

    // As DrivingBinder's.
    public BindingWindow(string? action, bool keyboard, bool buttonOnly = false, bool allDevices = true)
    {
        InitializeComponent();
        this.buttonOnly = buttonOnly; announcer = new(this);
        binder = new(action, keyboard, buttonOnly, allDevices);
        Title = Branding.Title + " — Bind " + (buttonOnly ? action!.ToLowerInvariant() : "driving controls");
        InputMethod.SetIsInputMethodEnabled(this, false); // An input method would keep the keys for itself.
        Source.Fill([("devices", DrivingBinder.Sources[0]), ("keyboard", DrivingBinder.Sources[1])]); Source.Pick(binder.Keyboard ? "keyboard" : "devices");
        Filter.Fill(DrivingBinder.Filters.Select(filter => (filter, filter))); Filter.SelectedIndex = binder.Filter;
        AllDevices.Content = DrivingBinder.AllDevicesLabel; AllDevices.IsChecked = binder.AllDevices; AutomationProperties.SetName(AllDevices, DrivingBinder.AllDevicesLabel);
        SourceRow.Visibility = FilterRow.Visibility = buttonOnly ? Visibility.Collapsed : Visibility.Visible;
        Source.SelectionChanged += (_, _) => Listen(); Filter.SelectionChanged += (_, _) => Listen(); Devices.SelectionChanged += (_, _) => Listen();
        AllDevices.Checked += (_, _) => Listen(); AllDevices.Unchecked += (_, _) => { if (Devices.SelectedIndex < 0 && Devices.HasItems) Devices.SelectedIndex = 0; Listen(); };
        RefreshDevices.Click += (_, _) => FindDevices();
        SkipStep.Click += (_, _) => binder.Next(null);
        TryAgain.Click += (_, _) => binder.BeginStep();
        // Escape is a valid game binding: neither is a cancel button.
        CancelBinding.Click += (_, _) => binder.End(); Finish.Click += (_, _) => binder.End();
        BindBatch.Click += (_, _) => binder.AcceptBatch(); SkipBatch.Click += (_, _) => binder.SkipBatch();
        binder.Changed += Display; Display();
        timer.Tick += (_, _) => { if (IsActive) binder.Poll(); };
        Loaded += (_, _) => { FindDevices(); timer.Start(); };
        Deactivated += (_, _) => binder.BeginStep();
    }

    internal DrivingBinder Binder => binder;
    public IReadOnlyList<DrivingBinding> Bound => binder.Bindings;
    public bool ListensToAllDevices => binder.AllDevices;

    private void Listen()
    {
        if (!filling) binder.Listen(Source.Id() == "keyboard", AllDevices.IsChecked == true, AllDevices.IsChecked == true ? null : Devices.SelectedItem as DrivingInput.Device, Filter.SelectedIndex);
    }

    private void FindDevices()
    {
        filling = true;
        try { binder.Refresh(Handle); Devices.ItemsSource = binder.Devices; Devices.SelectedItem = binder.Device; }
        finally { filling = false; }
    }

    private void Display()
    {
        if (binder.Done) { Close(); return; }
        Heading = (buttonOnly ? "Bind " : "") + binder.Title + (binder.Asking ? "?" : "");
        Batch.Text = binder.Batch; Batch.Visibility = Shown(binder.Wizard);
        Steps.Visibility = Shown(binder.Steps > 1 && !binder.Asking);
        StepsDone.Cells = binder.Steps; StepsDone.Share = (double)binder.Step / binder.Steps; StepCount.Text = $"{binder.Step + 1} of {binder.Steps}";
        Instruction.Text = binder.Instruction;
        Status.Text = binder.Status;
        Capture.Visibility = CaptureButtons.Visibility = Shown(!binder.Asking);
        DeviceOptions.Visibility = Shown(!binder.Keyboard);
        Devices.Visibility = Shown(!binder.AllDevices);
        BatchButtons.Visibility = Shown(binder.Asking);
        BindBatch.Content = binder.Accept;
        if (binder.Asking) BindBatch.Focus();
        announcer.Say(Heading + ". " + binder.Instruction);
    }

    private static Visibility Shown(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    // Before any part of the window gets it: Space, Enter and the arrows are keys like any other now.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!e.Handled) e.Handled = e.IsRepeat ? binder.Keyboard && !binder.Asking && e.Pressed() != Key.Tab : binder.Press(e.Pressed().Code());
    }

    // Finished batches count, however the window closes.
    protected override void OnClosing(CancelEventArgs e) { Accepted = binder.Accepted; base.OnClosing(e); }
    protected override void OnClosed(EventArgs e) { timer.Stop(); binder.Changed -= Display; binder.Dispose(); base.OnClosed(e); }
}
