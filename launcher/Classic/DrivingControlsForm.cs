namespace GRIDAutosportVR;

internal sealed class DrivingControlsForm : LauncherForm
{
    private DrivingControls settings;
    private readonly CheckBox enabled = new() { Text = DrivingControls.SwitchLabel, AutoSize = true };
    private readonly ListView rows = new() { View = View.Details, FullRowSelect = true, MultiSelect = false, Dock = DockStyle.Fill, HideSelection = false, ShowItemToolTips = true };
    private readonly Button bindKeyboard, bindDevice, calibrate, removeBinding, resetAction;
    public DrivingControlsForm()
    {
        settings = DrivingControls.Load();
        Text = Branding.Title + " — Driving controls"; ClientSize = new(980, 740); MinimumSize = new(760, 580);
        StartPosition = FormStartPosition.CenterParent; AutoScaleMode = AutoScaleMode.Dpi;
        enabled.Checked = settings.Enabled;
        rows.Columns.Add("Action", 160); rows.Columns.Add("Device", 280); rows.Columns.Add("Input", 230);
        rows.Columns.Add("Deadzone", 100); rows.Columns.Add("Saturation", 110);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(16), RowCount = 6, ColumnCount = 1 };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (var i = 0; i < 6; ++i) layout.RowStyles.Add(new(i == 3 ? SizeType.Percent : SizeType.AutoSize, i == 3 ? 100 : 0));
        var options = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = Padding.Empty };
        options.Controls.Add(enabled);
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        header.ColumnStyles.Add(new(SizeType.Percent, 100));
        header.RowStyles.Add(new(SizeType.AutoSize)); header.RowStyles.Add(new(SizeType.AutoSize));
        header.Controls.Add(options);
        header.Controls.Add(new Label { Text = DrivingControls.SwitchNote, AutoSize = true, MaximumSize = new(900, 0), Tag = "hint" });
        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(new Label { Text = DrivingControls.RuntimeNotice, AutoSize = true, MaximumSize = new(900, 0), Margin = new(0, 8, 0, 12), Tag = "hint" }, 0, 1);
        Button AddButton(FlowLayoutPanel panel, string name, string label, Action action)
        {
            var button = new Button { Name = name, Text = label, AutoSize = true };
            button.Click += (_, _) => Guard(action); panel.Controls.Add(button); return button;
        }
        static (TableLayoutPanel Row, FlowLayoutPanel Actions) Toolbar(string name, string caption)
        {
            var row = new TableLayoutPanel { Name = name, Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            row.ColumnStyles.Add(new(SizeType.AutoSize)); row.ColumnStyles.Add(new(SizeType.Percent, 100));
            var actions = new FlowLayoutPanel { Name = name + "Actions", Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            row.Controls.Add(new Label { Text = caption, AutoSize = true, MinimumSize = new(80, 0), Anchor = AnchorStyles.Left, Margin = new(0, 0, 8, 0), Tag = "section" });
            row.Controls.Add(actions); return (row, actions);
        }
        var setup = Toolbar("DrivingSetup", "Setup");
        AddButton(setup.Actions, "DrivingWizard", "Binding wizard…", () => CaptureBinding(null, false));
        AddButton(setup.Actions, "DrivingXboxPreset", "Xbox preset", () => { settings.ApplyXboxPreset(); enabled.Checked = true; RefreshRows(); });
        AddButton(setup.Actions, "DrivingLiveInput", "Live input…", () => { using var monitor = new DrivingInputMonitor(settings.Bindings); monitor.ShowDialog(this); });
        setup.Row.Margin = new(0, 0, 0, 8); layout.Controls.Add(setup.Row, 0, 2);
        layout.Controls.Add(rows, 0, 3);
        var selected = Toolbar("DrivingSelection", "Selected");
        bindKeyboard = AddButton(selected.Actions, "DrivingBindKeyboard", "Key…", () => CaptureBinding(SelectedAction(), true));
        bindKeyboard.AccessibleName = "Bind keyboard key to selected action";
        bindDevice = AddButton(selected.Actions, "DrivingBindDevice", "Device…", () => CaptureBinding(SelectedAction(), false));
        calibrate = AddButton(selected.Actions, "DrivingCalibrate", "Calibrate…", Calibrate);
        removeBinding = AddButton(selected.Actions, "DrivingRemoveBinding", "Remove", () => { settings.Bindings.Remove(SelectedBinding()); RefreshRows(); });
        resetAction = AddButton(selected.Actions, "DrivingResetAction", "Reset action", () => { var action = SelectedAction(); settings.Bindings.RemoveAll(b => b.Action == action); RefreshRows(); });
        selected.Row.Margin = new(0, 8, 0, 0); layout.Controls.Add(selected.Row, 0, 4);
        var profiles = Toolbar("DrivingProfiles", "Profiles");
        AddButton(profiles.Actions, "DrivingSaveProfile", "Save…", SaveProfile);
        AddButton(profiles.Actions, "DrivingLoadProfile", "Load…", LoadProfile);
        var dialogButtons = new FlowLayoutPanel { Name = "DrivingDialogButtons", AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = Padding.Empty };
        AddButton(dialogButtons, "DrivingSave", "Save", Save);
        var cancel = new Button { Name = "DrivingCancel", Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        dialogButtons.Controls.Add(cancel); CancelButton = cancel;
        var footer = new TableLayoutPanel { Name = "DrivingFooter", Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new(0, 12, 0, 0) };
        footer.ColumnStyles.Add(new(SizeType.Percent, 100)); footer.ColumnStyles.Add(new(SizeType.AutoSize));
        footer.Controls.Add(profiles.Row); footer.Controls.Add(dialogButtons); layout.Controls.Add(footer, 0, 5);
        rows.SelectedIndexChanged += (_, _) => UpdateSelection();
        Controls.Add(layout); RefreshRows();
    }
    private void Guard(Action action) { try { action(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "Driving controls", MessageBoxButtons.OK, MessageBoxIcon.Warning); } }
    private DrivingRow? SelectedRow => rows.SelectedItems.Count == 1 ? (DrivingRow)rows.SelectedItems[0].Tag! : null;
    private string SelectedAction() => SelectedRow?.Action ?? throw new IOException("Select an action first.");
    private DrivingBinding SelectedBinding() => SelectedRow?.Binding ?? throw new IOException("Select a saved binding first.");
    private void RefreshRows()
    {
        var before = SelectedRow;
        var all = DrivingRow.All(settings); var selected = DrivingRow.Again(all, before);
        rows.BeginUpdate(); rows.Items.Clear();
        foreach (var row in all)
        {
            var item = new ListViewItem(row.Action) { Tag = row, ToolTipText = row.Tip };
            item.SubItems.AddRange([row.Device, row.Input, row.DeadZone, row.Saturation]);
            rows.Items.Add(item); item.Selected = ReferenceEquals(row, selected);
        }
        rows.EndUpdate();
        UpdateSelection();
    }
    private void UpdateSelection()
    {
        var selected = SelectedRow; var binding = selected?.Binding;
        bindKeyboard.Enabled = bindDevice.Enabled = selected is not null;
        calibrate.Enabled = binding is { Keyboard: false };
        removeBinding.Enabled = binding is not null;
        resetAction.Enabled = selected is not null && settings.Bindings.Any(b => b.Action == selected.Action);
    }
    private void CaptureBinding(string? action, bool keyboard)
    {
        using var dialog = new DrivingBindingForm(action, keyboard, listenAllDevices: settings.ListenAllDevices);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        settings.ListenAllDevices = dialog.ListenAllDevices;
        foreach (var binding in dialog.Bindings) settings.Assign(binding);
        if (dialog.Bindings.Count > 0) enabled.Checked = true;
        RefreshRows();
    }
    private void Calibrate()
    {
        var binding = SelectedBinding();
        if (binding.Keyboard) throw new IOException("Select a controller, wheel or pedal binding to calibrate.");
        using var dialog = new DrivingCalibrationForm(binding);
        if (dialog.ShowDialog(this) == DialogResult.OK) { settings.Assign(dialog.Binding); RefreshRows(); }
    }
    private void SaveProfile()
    {
        var directory = DrivingControls.ProfilesPath; Directory.CreateDirectory(directory);
        using var dialog = new SaveFileDialog { Title = "Save driving bindings profile", Filter = DrivingControls.ProfileFilter, DefaultExt = "json",
            AddExtension = true, InitialDirectory = directory, FileName = DrivingControls.ProfileName, OverwritePrompt = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        ReadOptions(); settings.SaveFile(dialog.FileName);
    }
    private void LoadProfile()
    {
        using var dialog = new OpenFileDialog { Title = "Load driving bindings profile", Filter = DrivingControls.ProfileFilter, InitialDirectory = DrivingControls.ProfilesPath };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var loaded = DrivingControls.LoadFile(dialog.FileName);
        settings = loaded; enabled.Checked = loaded.Enabled; RefreshRows();
    }
    private void ReadOptions()
    {
        settings.Enabled = enabled.Checked;
    }
    private void Save()
    {
        ReadOptions(); settings.SaveForNextLaunch(); DialogResult = DialogResult.OK; Close();
    }
}

internal sealed class DrivingCalibrationForm : LauncherForm
{
    private readonly DrivingBinding original;
    private readonly ComboBox calibration = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly NumericUpDown dead = new() { Name = "DeadzonePercent", AccessibleName = "Deadzone percent", Minimum = 0, Maximum = DrivingCalibration.MaxDeadZone, DecimalPlaces = 2, Width = 92, Anchor = AnchorStyles.Right };
    private readonly NumericUpDown saturation = new() { Name = "SaturationPercent", AccessibleName = "Sensitivity / saturation percent", Minimum = DrivingCalibration.MinSaturation, Maximum = 100, DecimalPlaces = 2, Width = 92, Anchor = AnchorStyles.Right };
    public DrivingBinding Binding => original with { Calibration = calibration.SelectedItem!.ToString()!, DeadZone = dead.Value / 100m, Saturation = saturation.Value / 100m };
    public DrivingCalibrationForm(DrivingBinding binding)
    {
        original = binding; Text = "Calibration — " + binding.Action; ClientSize = new(650, binding.Action == "Clutch" ? 470 : 420); MinimumSize = Size;
        StartPosition = FormStartPosition.CenterParent; AutoScaleMode = AutoScaleMode.Dpi;
        calibration.Items.AddRange(DrivingControls.Calibrations); calibration.SelectedItem = binding.Calibration;
        dead.Value = binding.DeadZone * 100m; saturation.Value = binding.Saturation * 100m;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(20), ColumnCount = 2, RowCount = 5 };
        layout.ColumnStyles.Add(new(SizeType.AutoSize)); layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (var i = 0; i < 5; ++i) layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Axis direction", AutoSize = true }, 0, 0); layout.Controls.Add(calibration, 1, 0);
        layout.Controls.Add(new Label { Text = "Deadzone (%)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1); layout.Controls.Add(Slider(dead, "Deadzone"), 1, 1);
        layout.Controls.Add(new Label { Text = "Sensitivity / saturation (%)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2); layout.Controls.Add(Slider(saturation, "Saturation"), 1, 2);
        var help = new Label { Text = DrivingCalibration.Help(binding.Action), AutoSize = true, MaximumSize = new(600, 0), Margin = new(3, 10, 3, 12), Tag = "hint" };
        layout.Controls.Add(help, 0, 3); layout.SetColumnSpan(help, 2);
        var ok = new Button { Text = "Apply", AutoSize = true }; ok.Click += (_, _) =>
        {
            if (DrivingCalibration.Problem(Binding) is { } problem) { MessageBox.Show(this, problem); return; }
            DialogResult = DialogResult.OK; Close();
        };
        var reset = new Button { Text = "Reset to 0% / 100%", AutoSize = true }; reset.Click += (_, _) => { dead.Value = 0; saturation.Value = 100; };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel }; CancelButton = cancel;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        buttons.Controls.AddRange([ok, reset, cancel]); layout.Controls.Add(buttons, 0, 4); layout.SetColumnSpan(buttons, 2); Controls.Add(layout);
    }
    private static Control Slider(NumericUpDown number, string name)
    {
        var track = new TrackBar { Name = name + "Slider", AccessibleName = number.AccessibleName,
            Minimum = (int)number.Minimum, Maximum = (int)number.Maximum, Value = (int)Math.Round(number.Value),
            SmallChange = 1, LargeChange = 10, TickStyle = TickStyle.None, AutoSize = false, Dock = DockStyle.Fill, Margin = Padding.Empty };
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, Height = 38, MinimumSize = new(240, 38), ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        panel.ColumnStyles.Add(new(SizeType.Percent, 100)); panel.ColumnStyles.Add(new(SizeType.AutoSize));
        panel.RowStyles.Add(new(SizeType.Percent, 100));
        panel.Controls.Add(track); panel.Controls.Add(number);
        var synchronizing = false;
        track.ValueChanged += (_, _) => { if (synchronizing) return; number.Value = track.Value; };
        number.ValueChanged += (_, _) =>
        {
            synchronizing = true;
            try { track.Value = (int)Math.Round(number.Value); }
            finally { synchronizing = false; }
        };
        return panel;
    }
}

// Shows DrivingBinder and hands it the keys.
internal sealed class DrivingBindingForm : LauncherForm
{
    private readonly DrivingBinder binder;
    private readonly Label batch = new() { AutoSize = true, MaximumSize = new(620, 0), Tag = "hint" };
    private readonly Label heading = new() { AutoSize = true, Font = new((SystemFonts.MessageBoxFont ?? SystemFonts.DefaultFont).FontFamily, 22, FontStyle.Bold) };
    private readonly Label instruction = new() { AutoSize = true, MaximumSize = new(620, 0) };
    private readonly Label status = new() { AutoSize = true, MaximumSize = new(620, 0), Tag = "hint" };
    private readonly ComboBox source = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250 };
    private readonly ComboBox devices = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 500 };
    private readonly CheckBox allDevices = new() { Text = DrivingBinder.AllDevicesLabel, Checked = true, AutoSize = true };
    private readonly ComboBox filter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly Button refresh = new() { Text = "Refresh devices", AutoSize = true };
    private readonly FlowLayoutPanel captureButtons = new() { Name = "WizardCaptureButtons", AutoSize = true };
    private readonly FlowLayoutPanel batchButtons = new() { Name = "WizardBatchButtons", AutoSize = true, Visible = false };
    private readonly Button bindBatch = new() { Name = "WizardBindBatch", AutoSize = true };
    private readonly System.Windows.Forms.Timer timer = new() { Interval = DrivingBinder.PollInterval };
    private bool updating;
    public IReadOnlyList<DrivingBinding> Bindings => binder.Bindings;
    public bool ListenAllDevices => allDevices.Checked;
    public DrivingBindingForm(string? action, bool keyboard, bool deviceButtonOnly = false, bool listenAllDevices = true)
    {
        binder = new(action, keyboard, deviceButtonOnly, listenAllDevices);
        batch.Visible = binder.Wizard;
        allDevices.Checked = listenAllDevices;
        Text = Branding.Title + " — Bind driving controls"; ClientSize = new(680, 470); MinimumSize = new(600, 470);
        StartPosition = FormStartPosition.CenterParent; AutoScaleMode = AutoScaleMode.Dpi;
        source.Items.AddRange(DrivingBinder.Sources); source.SelectedIndex = binder.Keyboard ? 1 : 0;
        filter.Items.AddRange(DrivingBinder.Filters); filter.SelectedIndex = binder.Filter;
        if (deviceButtonOnly) { source.Visible = false; filter.Visible = false; Text = Branding.Title + " — Bind " + (action ?? "recenter").ToLowerInvariant(); }
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new(20) };
        refresh.Click += (_, _) => RefreshDevices();
        var skip = new Button { Text = "Skip / keep current", AutoSize = true }; skip.Click += (_, _) => Next(null);
        var retry = new Button { Text = "Try again", AutoSize = true }; retry.Click += (_, _) => binder.BeginStep();
        // Escape is a valid game binding. Do not assign Form.CancelButton.
        var cancel = new Button { Text = "Cancel", AutoSize = true }; cancel.Click += (_, _) => binder.End();
        captureButtons.Controls.AddRange([skip, retry, cancel]);
        bindBatch.Click += (_, _) => binder.AcceptBatch();
        var skipBatch = new Button { Name = "WizardSkipBatch", Text = "Skip batch", AutoSize = true };
        skipBatch.Click += (_, _) => binder.SkipBatch();
        var finish = new Button { Name = "WizardFinish", Text = "Finish", AutoSize = true }; finish.Click += (_, _) => binder.End();
        batchButtons.Controls.AddRange([bindBatch, skipBatch, finish]);
        panel.Controls.AddRange([batch, heading, source, allDevices, devices, filter, refresh, instruction, status, captureButtons, batchButtons]); Controls.Add(panel);
        source.SelectedIndexChanged += (_, _) => Listen(); devices.SelectedIndexChanged += (_, _) =>
        {
            if (updating) return;
            if (devices.SelectedIndex == 0 && !allDevices.Checked) allDevices.Checked = true;
            else Listen();
        };
        allDevices.CheckedChanged += (_, _) =>
        {
            updating = true;
            if (allDevices.Checked && devices.Items.Count > 0) devices.SelectedIndex = 0;
            else if (devices.SelectedIndex <= 0 && devices.Items.Count > 1) devices.SelectedIndex = 1;
            updating = false; Listen();
        };
        filter.SelectedIndexChanged += (_, _) => Listen(); timer.Tick += (_, _) => { if (ContainsFocus) binder.Poll(); };
        binder.Changed += Display;
        Shown += (_, _) => RefreshDevices(); Display();
    }
    private void Listen() => binder.Listen(source.SelectedIndex == 1, allDevices.Checked, allDevices.Checked ? null : devices.SelectedItem as DrivingInput.Device, filter.SelectedIndex);
    private void RefreshDevices()
    {
        timer.Stop(); updating = true;
        binder.Refresh(Handle);
        devices.Items.Clear(); devices.Items.Add("All connected devices"); devices.Items.AddRange([.. binder.Devices]);
        devices.SelectedIndex = !allDevices.Checked && devices.Items.Count > 1 ? 1 : 0;
        updating = false; timer.Start();
    }
    private void Display()
    {
        if (binder.Done) { DialogResult = binder.Accepted ? DialogResult.OK : DialogResult.Cancel; Close(); return; }
        if (binder.Wizard)
        {
            foreach (var control in new Control[] { source, allDevices, devices, filter, refresh, status, captureButtons }) control.Visible = !binder.Asking;
            batchButtons.Visible = binder.Asking;
            batch.Text = binder.Batch;
        }
        heading.Text = binder.Title.ToUpperInvariant() + (binder.Asking ? "?" : binder.Steps > 1 ? $"  ({binder.Step + 1}/{binder.Steps})" : "");
        instruction.Text = binder.Instruction;
        if (binder.Asking) { bindBatch.Text = binder.Accept; bindBatch.Focus(); return; }
        filter.Enabled = allDevices.Enabled = !binder.Keyboard;
        devices.Enabled = !binder.Keyboard && !allDevices.Checked;
        status.Text = binder.Status;
    }
    private void Next(DrivingBinding? binding) => binder.Next(binding);
    protected override bool ProcessCmdKey(ref Message message, Keys keyData) => binder.Press((int)(keyData & Keys.KeyCode)) || base.ProcessCmdKey(ref message, keyData);
    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); binder.BeginStep(); }
    protected override void Dispose(bool disposing) { if (disposing) { timer.Dispose(); binder.Dispose(); } base.Dispose(disposing); }
}
