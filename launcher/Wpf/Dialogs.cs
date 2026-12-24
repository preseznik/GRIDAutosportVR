namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

// The windows a window opens over its own, and what the player decided there. The self-test answers
// them itself.
internal class Dialogs(Window owner)
{
    private LaunchProgressWindow? progress;

    // Shows a window until it closes. True: the player accepted what it asked or offered.
    protected virtual bool Show(DialogWindow window)
    {
        Own(window); window.ShowDialog();
        return window.Accepted;
    }

    // A window that is closed already, or not shown yet, cannot be an owner.
    protected void Own(DialogWindow window)
    {
        if (new WindowInteropHelper(owner).Handle != 0) { window.Owner = owner; window.Fit(Screens.Room(owner)); }
        else window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
    }

    // ==== Questions, messages and files ====

    public virtual bool Confirm(string question, string title) => Show(new MessageWindow(title, question, "Yes", "No"));
    public virtual void Tell(string message, string title) => Show(new MessageWindow(title, message, null, "OK", LauncherFlag.Red));
    public virtual bool ShowAdvanced() => Show(new MessageWindow(SettingHelp.AdvancedTitle, SettingHelp.AdvancedQuestion, "Switch", "Cancel", LauncherFlag.Green));

    public virtual UnsavedAnswer Unsaved()
    {
        var window = new MessageWindow(SettingHelp.UnsavedTitle, SettingHelp.UnsavedQuestion, "Save", "Cancel", other: "Discard");
        return Show(window) ? UnsavedAnswer.Save : window.Other ? UnsavedAnswer.Discard : UnsavedAnswer.Cancel;
    }

    public virtual string? GameFolder(string? current)
    {
        var dialog = new OpenFolderDialog { Title = "Select your GRID Autosport folder" };
        if (current is not null) dialog.InitialDirectory = current;
        return dialog.ShowDialog(owner) == true ? dialog.FolderName : null;
    }

    public virtual string? TexturePack(string asset)
    {
        var dialog = new OpenFileDialog { Title = "Cockpit texture pack", Filter = $"{asset}|{asset}|ZIP files (*.zip)|*.zip" };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    // ==== Driving ====

    // True when the bindings were saved.
    public virtual bool DrivingControls() => Show(new DrivingControlsWindow());
    public virtual void LiveInput(IReadOnlyList<DrivingBinding> bindings) => Show(new LiveInputWindow(bindings));

    // action: the only one to bind, or null for the wizard. Null: cancelled before a batch was finished.
    public virtual (IReadOnlyList<DrivingBinding> Bindings, bool AllDevices)? Bind(string? action, bool keyboard, bool allDevices)
    {
        var window = new BindingWindow(action, keyboard, allDevices: allDevices);
        return Show(window) ? (window.Bound, window.ListensToAllDevices) : null;
    }

    // A controller or wheel button for one action, or null.
    public virtual DrivingBinding? Button(string action)
    {
        var window = new BindingWindow(action, false, buttonOnly: true);
        return Show(window) ? window.Bound.FirstOrDefault() : null;
    }

    public virtual DrivingBinding? Calibrate(DrivingBinding binding)
    {
        var window = new CalibrationWindow(binding);
        return Show(window) ? window.Calibrated : null;
    }

    public virtual string? SaveBindings()
    {
        Directory.CreateDirectory(GRIDAutosportVR.DrivingControls.ProfilesPath);
        var dialog = new SaveFileDialog { Title = "Save driving bindings profile", Filter = GRIDAutosportVR.DrivingControls.ProfileFilter, DefaultExt = "json",
            InitialDirectory = GRIDAutosportVR.DrivingControls.ProfilesPath, FileName = GRIDAutosportVR.DrivingControls.ProfileName };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public virtual string? LoadBindings()
    {
        var dialog = new OpenFileDialog { Title = "Load driving bindings profile", Filter = GRIDAutosportVR.DrivingControls.ProfileFilter, InitialDirectory = GRIDAutosportVR.DrivingControls.ProfilesPath };
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    // ==== The rest ====

    public virtual void About(string? gameFolder, bool canUpdate) => Show(new AboutWindow(gameFolder, canUpdate));
    public virtual void LayerBypasses() => Show(new LayersWindow());
    public virtual bool CreateCareer(ProfileStore store) => Show(new CreateCareerWindow(store));

    public virtual VrLayerRecoveryChoice LayerRecovery(VrLayerRecovery recovery)
    {
        var window = new LayerRecoveryWindow(recovery);
        Show(window);
        return window.Choice;
    }

    public virtual TexturePackResult InstallTextures(CockpitPackCatalog pack, string? localZip)
    {
        var window = new TextureWindow(new(pack, localZip));
        Show(window);
        return window.Result;
    }

    public virtual ILaunchProgress LaunchProgress()
    {
        Close();
        progress = new(); Own(progress);
        progress.Show();
        return progress;
    }

    // With the window: also a failure's message.
    public void Close() => progress?.Close();
}
