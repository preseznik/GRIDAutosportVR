namespace GRIDAutosportVR.Wpf;

// The OpenXR runtime for the headset check and VR launches, and whether this PC has it.
internal sealed partial class RuntimeEditors : SettingsPart
{
    public RuntimeEditors()
    {
        InitializeComponent();
        Runtime.Fill(OpenXrRuntimes.Labels);
        RuntimeNote.Note = SettingHelp.RuntimeNotes;
        Join(Runtime, nameof(Choices.Runtime), c => c.Runtime, (c, value) => c with { Runtime = value });
        Runtime.SelectionChanged += (_, _) => Refresh();
    }

    public override void Refresh() => RuntimeStatus.Text = OpenXrRuntimes.Describe(Runtime.Id());
    public override void ShowState(LauncherActions can, Choices choices) => IsEnabled = can.Editable;
}
