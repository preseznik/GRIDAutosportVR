namespace GRIDAutosportVR;

// Graphics → Desktop: VSync, anti-aliasing and the display mode for Launch on the desktop, as
// GRID2VR's Desktop graphics. VSync is on by default: without it the desktop game renders as fast as
// it can and tears. The launcher writes them into the game's own graphics settings just before a
// desktop Launch (GraphicsCatalog.SetDesktopGraphics), so they stay as if chosen in the game's menu. Launch VR
// stages its own copy with VSync off (the headset sets the frame rate) and restores the player's.
internal sealed partial class MainForm
{
    private readonly CheckBox desktopVSync = new() { Name = "DesktopVSync", AccessibleName = "Desktop VSync", Text = "On", AutoSize = true, Checked = true };
    private readonly ComboBox desktopMsaa = Choice("DesktopMsaa"), desktopDisplay = Choice("DesktopDisplay");

    private void InitializeDesktopGraphics(Control parent)
    {
        Section(parent, "Desktop");
        Field(parent, "VSync", desktopVSync);
        desktopMsaa.Items.AddRange(GraphicsCatalog.VrMsaa.Select(m => (object)new Option(m.Id, m.Label)).ToArray());
        Field(parent, "Anti-aliasing", desktopMsaa);
        desktopDisplay.Items.AddRange(GraphicsCatalog.Displays.Select(d => (object)new Option(d.Id, d.Label)).ToArray());
        Field(parent, "Display", desktopDisplay);
        parent.Controls.Add(TextLabel(SettingHelp.DesktopNotes));
        ShowDesktopGraphics(new Choices());
        desktopVSync.CheckedChanged += (_, _) => ChoiceEdited();
        foreach (var combo in new[] { desktopMsaa, desktopDisplay }) combo.SelectedIndexChanged += (_, _) => ChoiceEdited();
        tips.SetToolTip(desktopVSync, SettingHelp.For(nameof(Choices.DesktopVSync)));
        tips.SetToolTip(desktopMsaa, SettingHelp.For(nameof(Choices.DesktopMsaa)));
        tips.SetToolTip(desktopDisplay, SettingHelp.For(nameof(Choices.DesktopDisplay)));
    }

    private void ShowDesktopGraphics(Choices choices)
    {
        desktopVSync.Checked = choices.DesktopVSync;
        desktopMsaa.SelectedItem = desktopMsaa.Items.Cast<Option>().FirstOrDefault(o => o.Id == choices.DesktopMsaa) ?? desktopMsaa.Items[0];
        desktopDisplay.SelectedItem = desktopDisplay.Items.Cast<Option>().FirstOrDefault(o => o.Id == choices.DesktopDisplay) ?? desktopDisplay.Items[0];
    }

    private Choices WithDesktopGraphics(Choices choices) => choices with
    {
        DesktopVSync = desktopVSync.Checked,
        DesktopMsaa = (desktopMsaa.SelectedItem as Option)?.Id ?? GraphicsCatalog.GameSettings,
        DesktopDisplay = (desktopDisplay.SelectedItem as Option)?.Id ?? GraphicsCatalog.GameSettings,
    };
}
