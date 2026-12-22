namespace GRIDAutosportVR.Wpf;

using System.Windows;
using FormsResult = System.Windows.Forms.DialogResult;

// The windows the launcher opens over its own. All but the file pickers and questions are still
// Classic's. The self-test answers them itself.
internal class Dialogs(Window owner)
{
    private LaunchProgressForm? progress;
    private FormsOwner Owner => new(owner);

    public virtual void About(string? gameFolder, bool canUpdate) { using var about = new AboutForm(gameFolder, canUpdate); about.ShowDialog(Owner); }

    public virtual string? GameFolder(string? current)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Select your GRID Autosport folder" };
        if (current is not null) dialog.InitialDirectory = current;
        return dialog.ShowDialog(owner) == true ? dialog.FolderName : null;
    }

    public virtual string? TexturePack(string asset)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Cockpit texture pack", Filter = $"{asset}|{asset}|ZIP files (*.zip)|*.zip" };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public virtual bool Confirm(string question, string title) =>
        MessageBox.Show(owner, question, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    public virtual bool ShowAdvanced()
    {
        using var dialog = new AdvancedViewConfirmationForm();
        LauncherAppearance.Apply(dialog);
        return dialog.ShowDialog(Owner) == FormsResult.OK;
    }

    // True when the bindings were saved.
    public virtual bool DrivingControls() { using var dialog = new DrivingControlsForm(); return dialog.ShowDialog(Owner) == FormsResult.OK; }
    public virtual void LiveInput() { using var monitor = new DrivingInputMonitor(GRIDAutosportVR.DrivingControls.Load().Bindings); monitor.ShowDialog(Owner); }

    // A controller or wheel button for one action, or null.
    public virtual DrivingBinding? Button(string action)
    {
        using var dialog = new DrivingBindingForm(action, false, deviceButtonOnly: true);
        return dialog.ShowDialog(Owner) == FormsResult.OK ? dialog.Bindings.FirstOrDefault() : null;
    }

    public virtual void LayerBypasses() { using var dialog = new VrCompatibilityForm(); dialog.ShowDialog(Owner); }
    public virtual VrLayerRecoveryChoice LayerRecovery(VrLayerRecovery recovery) => VrLayerRecoveryForm.Confirm(Owner, recovery);
    public virtual bool CreateCareer(ProfileStore store) { using var dialog = new CreateProfileForm(store); return dialog.ShowDialog(Owner) == FormsResult.OK; }

    public virtual TexturePackResult InstallTextures(CockpitPackCatalog pack, string? localZip)
    {
        using var dialog = new CockpitTextureForm(pack, localZip);
        return new(dialog.ShowDialog(Owner) == FormsResult.Cancel, dialog.Failure?.Message);
    }

    public virtual ILaunchProgress LaunchProgress()
    {
        progress?.Dispose();
        progress = new LaunchProgressForm();
        progress.Show(Owner);
        return progress;
    }

    public void Close() => progress?.Dispose();
}
