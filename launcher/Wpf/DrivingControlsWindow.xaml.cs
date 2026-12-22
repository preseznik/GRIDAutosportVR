namespace GRIDAutosportVR.Wpf;

using System.Windows.Controls;

// The launcher's own driving bindings: a table of every action, the wizard and calibration, saved
// profiles. Nothing is kept before Save.
internal sealed partial class DrivingControlsWindow : DialogWindow
{
    private DrivingControls settings = DrivingControls.Load();

    public DrivingControlsWindow()
    {
        InitializeComponent();
        BindingsOn.Content = DrivingControls.SwitchLabel; BindingsOn.IsChecked = settings.Enabled;
        SwitchNote.Text = DrivingControls.SwitchNote; RuntimeNote.Note = DrivingControls.RuntimeNotice;
        On(Wizard, () => Bind(null, false));
        On(XboxPreset, () => { settings.ApplyXboxPreset(); BindingsOn.IsChecked = true; ShowRows(); });
        On(LiveInputs, () => Dialogs.LiveInput(settings.Bindings));
        On(BindKey, () => Bind(Selected.Action, true));
        On(BindDevice, () => Bind(Selected.Action, false));
        On(Calibrate, () => { if (Selected.Binding is { } binding && Dialogs.Calibrate(binding) is { } calibrated) { settings.Assign(calibrated); ShowRows(); } });
        On(Remove, () => { if (Selected.Binding is { } binding) settings.Bindings.Remove(binding); ShowRows(); });
        On(ResetAction, () => { var action = Selected.Action; settings.Bindings.RemoveAll(binding => binding.Action == action); ShowRows(); });
        On(SaveProfile, () => { if (Dialogs.SaveBindings() is { } file) { settings.Enabled = BindingsOn.IsChecked == true; settings.SaveFile(file); } });
        On(LoadProfile, () => { if (Dialogs.LoadBindings() is { } file) { settings = DrivingControls.LoadFile(file); BindingsOn.IsChecked = settings.Enabled; ShowRows(); } });
        On(Save, () => { settings.Enabled = BindingsOn.IsChecked == true; settings.SaveForNextLaunch(); Accept(); });
        Bindings.SelectionChanged += (_, _) => ShowSelection();
        ShowRows();
    }

    private DrivingRow Selected => (DrivingRow)Bindings.SelectedItem; // There always is one.

    private void On(Button button, Action action) => button.Click += (_, _) =>
    {
        try { action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException) { Dialogs.Tell(error.Message, "Driving controls"); }
    };

    private void ShowRows()
    {
        var rows = DrivingRow.All(settings);
        var selected = DrivingRow.Again(rows, Bindings.SelectedItem as DrivingRow);
        Bindings.ItemsSource = rows; Bindings.SelectedItem = selected;
        Bindings.ScrollIntoView(selected);
    }

    private void ShowSelection()
    {
        if (Bindings.SelectedItem is not DrivingRow row) return; // Between two lists.
        SelectedAction.Text = row.Action;
        Calibrate.IsEnabled = row.Binding is { Keyboard: false };
        Remove.IsEnabled = row.Binding is not null;
        ResetAction.IsEnabled = settings.Bindings.Any(binding => binding.Action == row.Action);
    }

    private void Bind(string? action, bool keyboard)
    {
        if (Dialogs.Bind(action, keyboard, settings.ListenAllDevices) is not { } bound) return;
        settings.ListenAllDevices = bound.AllDevices;
        foreach (var binding in bound.Bindings) settings.Assign(binding);
        if (bound.Bindings.Count > 0) BindingsOn.IsChecked = true;
        ShowRows();
    }
}
