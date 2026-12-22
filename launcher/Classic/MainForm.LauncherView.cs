namespace GRIDAutosportVR;

// What LauncherController sees of the Classic window.
internal sealed partial class MainForm
{
    Choices ILauncherView.Choices => Current;
    string ILauncherView.Notice { get => notice.Text; set => notice.Text = value; }
    bool ILauncherView.CapturingShortcut => capturingRecenter || capturingFlat;
    bool ILauncherView.IsClosed => IsDisposed;
    nint ILauncherView.WindowHandle => Handle;

    void ILauncherView.StateChanged() => EnableActions();
    void ILauncherView.ShowChoices(Choices choices) => ApplyChoices(choices);
    void ILauncherView.ShowCatalog(ContentCatalog catalog) => ShowCatalog(catalog);
    void ILauncherView.ShowHudPlacement(HudPlacement hud) => ShowHudPlacement(hud);
    void ILauncherView.ShowDeviceButtons(DrivingBinding? recenter, DrivingBinding? flatScreen)
    {
        recenterDevice = recenter; UpdateDeviceRecenter();
        flatDevice = flatScreen; UpdateDeviceFlat();
    }
    void ILauncherView.ShowHeadset() => UpdateVrSummary();
    void ILauncherView.SessionEnded() { UpdateLastPerformance(); UpdateLayerBypassSummary(); }

    ILaunchProgress ILauncherView.OpenLaunchProgress()
    {
        launchProgress?.Dispose();
        launchProgress = new LaunchProgressForm();
        launchProgress.Show(this);
        return launchProgress;
    }

    bool ILauncherView.ConfirmMissingControllers(string question) =>
        MessageBox.Show(this, question, "Driving controls", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    VrLayerRecoveryChoice ILauncherView.ConfirmLayerRecovery(VrLayerRecovery recovery) => VrLayerRecoveryForm.Confirm(this, recovery);

    TexturePackResult ILauncherView.InstallCockpitTextures(CockpitPackCatalog pack, string? localZip)
    {
        using var dialog = new CockpitTextureForm(pack, localZip);
        return new(dialog.ShowDialog(this) == DialogResult.Cancel, dialog.Failure?.Message);
    }
}
