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
        seat.Controls.Add(TextLabel("In the cockpit, the open key or button (Tab, or the left stick click on an Xbox controller) opens the seat panel; the Seat / HUD page key or button (H, X) switches to placing the HUD (with Follow view off). Up and down move the seat or HUD up and down, back and forward move the seat back and forward or the HUD closer and further, sideways moves it left and right (on the keyboard also Shift with back and forward), and smaller / larger size the HUD; held, they repeat. Save and close keeps both, Cancel undoes, Reset clears the page shown. Keyboard, controller and wheel all work at once. While the panel is open the game sees neither its keys nor the Xbox controller; wheel buttons still reach the game, so bind ones the game does not use. Click a keyboard key, then press the new key (Backspace: none, for the optional ones; Escape cancels). Wheel D-pad to move binds the D-pad of a connected wheel to up, down, back and forward. Save settings or launch to keep changes."));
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
        try { panelWheel = PanelWheel.Parse(choices.PanelWheel); }
        catch (Exception error) when (error is System.Text.Json.JsonException or IOException) { panelWheel = new DrivingBinding?[PanelControls.Count]; }
        UpdatePanelWheel();
    }

    private string PanelPadChoice => PanelPad.Format(panelPadBoxes.Select(box => PanelPad.Buttons[Math.Max(0, box.SelectedIndex)].Name));
    private string PanelWheelChoice => PanelWheel.Format(panelWheel);

    // A controller button chosen for one action leaves any other action that had it.
    private void PanelPadEdited(int index)
    {
        if (applyingPanel) return;
        var chosen = panelPadBoxes[index].SelectedIndex;
        if (chosen > 0)
            for (var i = 0; i < PanelControls.Count; ++i)
                if (i != index && panelPadBoxes[i].SelectedIndex == chosen)
                {
                    applyingPanel = true;
                    try { panelPadBoxes[i].SelectedIndex = 0; }
                    finally { applyingPanel = false; }
                    notice.Text = $"{PanelPad.Buttons[chosen].Label} moved from {PanelControls.Actions[i]} to {PanelControls.Actions[index]}.";
                }
        ChoiceEdited();
    }

    private void BindPanelWheel(int index)
    {
        try
        {
            using var dialog = new DrivingBindingForm(PanelControls.Actions[index], false, deviceButtonOnly: true);
            if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Bindings.FirstOrDefault() is not { } binding) return;
            binding = binding with { Action = "Seat panel: " + PanelControls.Actions[index] };
            PanelWheel.Validate(binding);
            for (var i = 0; i < PanelControls.Count; ++i)
                if (i != index && panelWheel[i] is { } other && other.DeviceId == binding.DeviceId && other.Input == binding.Input) panelWheel[i] = null;
            panelWheel[index] = binding;
            UpdatePanelWheel(); ChoiceEdited();
            if (binding.DeviceType == "xinput_pad") notice.Text = "That is an Xbox controller button: the Xbox controller column already reads it, and wheel column buttons are not kept from the game.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { notice.Text = "Wheel button: " + error.Message; }
    }

    // The D-pad (hat) of the first connected wheel or other DirectInput controller: up, down, back, forward.
    private void BindWheelDpad()
    {
        try
        {
            using var input = new DrivingInput(Handle);
            var device = input.Devices.FirstOrDefault(d => !d.Xbox);
            if (device is null) { notice.Text = "No wheel is connected. Connect it, then try again."; return; }
            string[] directions = ["up", "down", "left", "right"];
            for (var i = 0; i < directions.Length; ++i)
            {
                var binding = new DrivingBinding
                {
                    Action = "Seat panel: " + PanelControls.Actions[1 + i], DeviceId = device.Id, Device = device.Name, DeviceType = device.Product,
                    Input = "di_dpad_0_" + directions[i],
                };
                PanelWheel.Validate(binding);
                panelWheel[1 + i] = binding;
            }
            UpdatePanelWheel(); ChoiceEdited();
            notice.Text = $"{device.Name}: its D-pad moves the seat and HUD. Bind open, save and cancel to spare buttons below, or use the keyboard or controller for them.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or DllNotFoundException) { notice.Text = "Wheel D-pad: " + error.Message; }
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
