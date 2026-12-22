namespace GRIDAutosportVR.Wpf;

// The launcher's own driving bindings: what is bound, and the windows that change and test it.
internal sealed partial class DrivingEditors : SettingsPart
{
    public DrivingEditors()
    {
        InitializeComponent();
        OpenDrivingControls.Click += (_, _) =>
        {
            try { if (Host.Dialogs.DrivingControls()) Host.Notice = "Driving controls saved. They apply on the next VR launch."; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Host.Notice = "Driving controls: " + error.Message; }
            Refresh();
        };
        OpenLiveInput.Click += (_, _) =>
        {
            try { Host.Dialogs.LiveInput(DrivingControls.Load().Bindings); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Host.Notice = "Live input: " + error.Message; }
        };
    }

    public override void Refresh() => DrivingSummary.Text = DrivingControls.SavedSummary();
    public override void ShowState(LauncherActions can, Choices choices) => OpenDrivingControls.IsEnabled = can.DrivingControls;
}
