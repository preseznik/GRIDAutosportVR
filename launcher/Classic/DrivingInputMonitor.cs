namespace GRIDAutosportVR;

// Every connected device as it is now (LiveInput).
internal sealed class DrivingInputMonitor : LauncherForm
{
    private readonly LiveInput live;
    private readonly Label status = new() { AutoSize = true, Dock = DockStyle.Fill, Tag = "hint" };
    private readonly TableLayoutPanel devices = new() { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1 };
    private readonly List<DeviceView> views = [];
    private readonly System.Windows.Forms.Timer timer = new() { Interval = LiveInput.PollInterval };
    private readonly System.Windows.Forms.Timer feedbackTimer = new() { Interval = LiveInput.TestTime };
    private readonly Label feedbackNote = new() { Name = "DrivingFeedbackStatus", AutoSize = true, MaximumSize = new(560, 0), Margin = new(12, 8, 0, 0), Tag = "hint" };
    private bool open;

    public DrivingInputMonitor(IReadOnlyList<DrivingBinding>? savedBindings = null)
    {
        live = new(savedBindings?.ToArray() ?? []);
        Text = Branding.Title + " — Live driving inputs"; ClientSize = new(900, 720); MinimumSize = new(660, 440);
        StartPosition = FormStartPosition.CenterParent; AutoScaleMode = AutoScaleMode.Dpi;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(16), ColumnCount = 1, RowCount = 4 };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize)); layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100)); layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = LiveInput.Introduction, AutoSize = true, MaximumSize = new(820, 0), Margin = new(0, 0, 0, 10) }, 0, 0);
        layout.Controls.Add(status, 0, 1);
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new(0, 10, 0, 10) };
        devices.ColumnStyles.Add(new(SizeType.Percent, 100)); scroll.Controls.Add(devices); layout.Controls.Add(scroll, 0, 2);
        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        var refresh = new Button { Text = "Refresh devices", AutoSize = true }; refresh.Click += (_, _) => RefreshDevices();
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.OK }; CancelButton = close;
        buttons.Controls.AddRange([refresh, close, feedbackNote]); layout.Controls.Add(buttons, 0, 3); Controls.Add(layout);
        timer.Tick += (_, _) => Poll(); Shown += (_, _) => RefreshDevices();
        feedbackTimer.Tick += (_, _) => StopFeedback();
    }

    private void TestFeedback(DrivingInput.Device device)
    {
        feedbackTimer.Stop();
        (feedbackNote.Text, var started) = live.Test(device);
        if (started) feedbackTimer.Start();
    }

    private void StopFeedback() { feedbackTimer.Stop(); live.StopTest(); }

    private void RefreshDevices()
    {
        StopFeedback(); timer.Stop(); open = false; views.Clear();
        devices.SuspendLayout();
        try
        {
            while (devices.Controls.Count > 0) { var control = devices.Controls[0]; devices.Controls.RemoveAt(0); control.Dispose(); }
            devices.RowStyles.Clear(); devices.RowCount = 0;
            live.Open(Handle); open = true;
            foreach (var device in live.Devices)
            {
                var view = new DeviceView(device); views.Add(view); Add(view.Panel);
                view.Test.Enabled = live.TestAvailable; view.Test.Click += (_, _) => TestFeedback(view.Device);
            }
            foreach (var saved in live.Missing)
                Add(new Label { Text = LiveInput.MissingNote(saved), AutoSize = true, Dock = DockStyle.Top, MaximumSize = new(800, 0), Padding = new(10), Margin = new(0, 0, 0, 12), Tag = "hint" });
            LauncherAppearance.Apply(devices);
            Poll(); timer.Start();
        }
        catch (Exception ex) { status.Text = ex.Message; }
        finally { devices.ResumeLayout(true); }
    }

    private void Add(Control control) { devices.RowStyles.Add(new(SizeType.AutoSize)); devices.Controls.Add(control, 0, devices.RowCount++); }

    private void Poll()
    {
        if (!open) return;
        var connected = 0;
        foreach (var view in views)
        {
            var sample = live.Read(view.Device); view.Update(sample);
            if (sample.Connected != 0) ++connected;
        }
        status.Text = live.Status(connected);
    }

    protected override void OnDeactivate(EventArgs e) { StopFeedback(); timer.Stop(); status.Text = LiveInput.Paused; base.OnDeactivate(e); }
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (open) { Poll(); timer.Start(); } }
    protected override void Dispose(bool disposing) { if (disposing) { timer.Dispose(); feedbackTimer.Dispose(); live.Dispose(); } base.Dispose(disposing); }

    private sealed class DeviceView
    {
        public DrivingInput.Device Device { get; }
        public GroupBox Panel { get; }
        public Button Test { get; }
        private readonly Label connection = new() { AutoSize = true };
        private readonly Label buttons = new() { AutoSize = true, MaximumSize = new(560, 0) };
        private readonly Label hats = new() { AutoSize = true };
        private readonly Label[] values = new Label[8];
        private readonly AxisMeter[] bars = new AxisMeter[8];

        public DeviceView(DrivingInput.Device device)
        {
            Device = device;
            Panel = new() { Text = device.Name, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Padding = new(10, 22, 10, 10), Margin = new(0, 0, 0, 12) };
            var layout = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 3 };
            layout.ColumnStyles.Add(new(SizeType.Absolute, 170)); layout.ColumnStyles.Add(new(SizeType.Percent, 100)); layout.ColumnStyles.Add(new(SizeType.Absolute, 100));
            connection.Text = device.Id; layout.Controls.Add(connection, 0, 0); layout.SetColumnSpan(connection, 3);
            string[] names = [.. LiveInput.Axes(device), .. Enumerable.Repeat("—", 8 - LiveInput.Axes(device).Count)];
            for (var i = 0; i < 8; ++i)
            {
                layout.Controls.Add(new Label { Text = names[i], AutoSize = true, Anchor = AnchorStyles.Left }, 0, i + 1);
                bars[i] = new(device.Xbox && i >= 4) { Dock = DockStyle.Fill, Height = 18, Margin = new(3, 6, 3, 6) }; layout.Controls.Add(bars[i], 1, i + 1);
                values[i] = new() { Text = "—", AutoSize = true, Anchor = AnchorStyles.Right }; layout.Controls.Add(values[i], 2, i + 1);
            }
            layout.Controls.Add(new Label { Text = LiveInput.ButtonsLabel(device), AutoSize = true, Anchor = AnchorStyles.Left }, 0, 9);
            layout.Controls.Add(buttons, 1, 9); layout.SetColumnSpan(buttons, 2);
            layout.Controls.Add(new Label { Text = LiveInput.HatsLabel, AutoSize = true, Anchor = AnchorStyles.Left }, 0, 10);
            layout.Controls.Add(hats, 1, 10); layout.SetColumnSpan(hats, 2);
            Test = new Button { Name = "DrivingFeedbackTest", Text = LiveInput.TestLabel(device), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new(3, 8, 3, 3) };
            layout.Controls.Add(Test, 0, 11); layout.SetColumnSpan(Test, 3);
            Panel.Controls.Add(layout);
        }

        public void Update(DrivingInput.Sample sample)
        {
            connection.Text = LiveInput.Connection(Device, sample);
            for (var i = 0; i < 8; ++i)
            {
                var value = LiveInput.Axis(sample, i);
                bars[i].Enabled = value is not null; bars[i].SetValue(value ?? 0);
                values[i].Text = LiveInput.AxisText(value);
            }
            buttons.Text = LiveInput.ButtonsText(Device, sample); hats.Text = LiveInput.HatsText(Device, sample);
        }
    }

    // Native progress bars animate toward their target, which lags a wheel's
    // live position. Paint the current sample directly, with a neutral marker.
    private sealed class AxisMeter(bool positive) : Control
    {
        private float value;
        public void SetValue(float sample) { if (value == sample) return; value = sample; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var bounds = new Rectangle(0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
            if (bounds.Width < 2 || bounds.Height < 2) return;
            var modern = LauncherAppearance.Modern && !SystemInformation.HighContrast;
            using var background = new SolidBrush(modern ? LauncherAppearance.Cell : SystemColors.ControlLight);
            using var line = new Pen(modern ? LauncherAppearance.Line : SystemColors.ControlDark);
            e.Graphics.FillRectangle(background, bounds); e.Graphics.DrawRectangle(line, bounds);
            var origin = positive ? 1 : bounds.Width / 2;
            if (!positive) e.Graphics.DrawLine(line, origin, 1, origin, bounds.Height - 1);
            if (!Enabled) return;
            var position = (int)Math.Round((positive ? Math.Max(0, value) : (value + 1) / 2) * (bounds.Width - 2)) + 1;
            using var fill = new SolidBrush(modern ? LauncherAppearance.Accent : SystemColors.Highlight);
            e.Graphics.FillRectangle(fill, Math.Min(origin, position), 2, Math.Max(1, Math.Abs(position - origin)), Math.Max(1, bounds.Height - 3));
        }
    }
}
