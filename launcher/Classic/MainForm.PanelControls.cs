// Controls -> Seat -> Panel controls: the in-game seat / HUD panel's keyboard keys (seatKeyButtons,
// captured as before), Xbox controller buttons (a list per action) and wheel buttons (bound with the
// driving controls' capture dialog), one row per PanelControls action. All three work at once.
namespace GRIDAutosportVR;

internal sealed partial class MainForm
{
    private readonly ComboBox[] panelPadBoxes = Enumerable.Range(0, PanelControls.Count).Select(i => new ComboBox
    {
        Name = "PanelPad" + i, AccessibleName = PanelControls.Actions[i] + " controller button", DropDownStyle = ComboBoxStyle.DropDownList, Width = 150,
    }).ToArray();
    private readonly Button[] panelWheelButtons = Enumerable.Range(0, PanelControls.Count).Select(i => Button("Bind…", "PanelWheel" + i)).ToArray();
    private readonly Button[] panelWheelClear = Enumerable.Range(0, PanelControls.Count).Select(i => Button("Clear", "PanelWheelClear" + i)).ToArray();
    private readonly Button wheelDpad = Button("Wheel D-pad to move", "PanelWheelDpad");
    private DrivingBinding?[] panelWheel = new DrivingBinding?[PanelControls.Count];
    private bool applyingPanel;

    private void InitializePanelControls(Control seat)
    {
        Section(seat, "Panel controls");
        var table = new TableLayoutPanel { Name = "PanelControls", AutoSize = true, ColumnCount = 5, Margin = new Padding(0, 0, 0, 8) };
        foreach (var header in new[] { "Action", "Keyboard", "Xbox controller", "Wheel", "" })
            table.Controls.Add(new Label { Text = header, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 6, 3, 3) });
        for (var i = 0; i < PanelControls.Count; ++i)
        {
            var index = i;
            table.Controls.Add(new Label { Text = PanelControls.Actions[i], AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 3) });
            if (i < SeatKeys.Count) table.Controls.Add(seatKeyButtons[i]);
            else table.Controls.Add(new Label { Text = PanelControls.FixedKeys[i - SeatKeys.Count], AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 3) });
            foreach (var (_, label, _) in PanelPad.Buttons) panelPadBoxes[i].Items.Add(label);
            panelPadBoxes[i].SelectedIndexChanged += (_, _) => PanelPadEdited(index);
            table.Controls.Add(panelPadBoxes[i]);
            panelWheelButtons[i].AutoSize = true; panelWheelButtons[i].MaximumSize = new Size(260, 0);
            panelWheelButtons[i].Click += (_, _) => BindPanelWheel(index);
            panelWheelClear[i].Click += (_, _) => { panelWheel[index] = null; UpdatePanelWheel(); ChoiceEdited(); };
            table.Controls.Add(panelWheelButtons[i]);
            table.Controls.Add(panelWheelClear[i]);
        }
        seat.Controls.Add(table);
        var actions = new FlowLayoutPanel { Name = "PanelControlActions", AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 8) };
        defaultSeatKeys.Text = "Default keys and controller";
        actions.Controls.AddRange([defaultSeatKeys, wheelDpad]);
        seat.Controls.Add(actions);
        wheelDpad.Click += (_, _) => BindWheelDpad();
        seat.Controls.Add(TextLabel(SettingHelp.PanelNotes));
    }

    private void ShowPanelControls(Choices choices)
    {
        applyingPanel = true;
        try
        {
            var names = PanelPad.TryParse(choices.PanelPad, out var parsed) ? parsed : PanelPad.Parse(PanelPad.Default);
            for (var i = 0; i < PanelControls.Count; ++i) panelPadBoxes[i].SelectedIndex = Array.FindIndex(PanelPad.Buttons, b => b.Name == names[i]);
        }
        finally { applyingPanel = false; }
        panelWheel = PanelWheel.Shown(choices.PanelWheel);
        UpdatePanelWheel();
    }

    private string PanelPadChoice => PanelPad.Format(panelPadBoxes.Select(box => PanelPad.Buttons[Math.Max(0, box.SelectedIndex)].Name));

    private void PanelPadEdited(int index)
    {
        if (applyingPanel) return;
        var chosen = PanelPad.Buttons[Math.Max(0, panelPadBoxes[index].SelectedIndex)];
        if (PanelPad.Assign(PanelPadChoice.Split(','), index, chosen.Name).MovedFrom is >= 0 and var from)
        {
            applyingPanel = true;
            try { panelPadBoxes[from].SelectedIndex = 0; }
            finally { applyingPanel = false; }
            notice.Text = PanelControls.MovedNotice(chosen.Label, from, index);
        }
        ChoiceEdited();
    }

    private void BindPanelWheel(int index)
    {
        try
        {
            using var dialog = new DrivingBindingForm(PanelControls.Actions[index], false, deviceButtonOnly: true);
            if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Bindings.FirstOrDefault() is not { } binding) return;
            panelWheel = PanelWheel.Bind(panelWheel, index, binding);
            UpdatePanelWheel(); ChoiceEdited();
            if (binding.DeviceType == "xinput_pad") notice.Text = PanelControls.XboxOnWheelNotice;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { notice.Text = "Wheel button: " + error.Message; }
    }

    private void BindWheelDpad()
    {
        var (bindings, message) = PanelWheel.BindConnectedDpad(panelWheel, Handle);
        if (bindings is not null) { panelWheel = bindings; UpdatePanelWheel(); ChoiceEdited(); }
        notice.Text = message;
    }

    private void UpdatePanelWheel()
    {
        for (var i = 0; i < PanelControls.Count; ++i)
        {
            panelWheelButtons[i].Text = panelWheel[i] is { } binding ? DrivingInput.Description(binding) : "Bind…";
            panelWheelClear[i].Enabled = panelWheelButtons[i].Enabled && panelWheel[i] is not null;
        }
    }

    private void EnablePanelControls(bool enabled)
    {
        foreach (var box in panelPadBoxes) box.Enabled = enabled;
        foreach (var button in panelWheelButtons) button.Enabled = enabled;
        wheelDpad.Enabled = enabled;
        for (var i = 0; i < PanelControls.Count; ++i) panelWheelClear[i].Enabled = enabled && panelWheel[i] is not null;
    }
}
