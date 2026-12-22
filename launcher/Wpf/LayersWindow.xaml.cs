namespace GRIDAutosportVR.Wpf;

// The add-on layers the player chose to keep off for this launcher's VR sessions.
internal sealed partial class LayersWindow : DialogWindow
{
    public LayersWindow()
    {
        InitializeComponent();
        Title = Heading = VrApiLayers.WindowTitle; Note.Text = VrApiLayers.ListNote;
        RememberedLayerBypasses.SelectionChanged += (_, _) => ReenableLayer.IsEnabled = RememberedLayerBypasses.SelectedItem is not null;
        ReenableLayer.Click += (_, _) =>
        {
            if (RememberedLayerBypasses.SelectedItem is not VrLayerBypass selected) return;
            try { VrApiLayers.Reenable(selected.LayerName); ShowLayers(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Dialogs.Tell(error.Message, VrApiLayers.WindowTitle); }
        };
        ShowLayers();
    }

    private void ShowLayers()
    {
        var layers = VrApiLayers.Remembered();
        RememberedLayerBypasses.ItemsSource = layers;
        LayerBypassSummary.Text = VrApiLayers.ListSummary(layers.Count);
        RememberedLayerBypasses.SelectedIndex = layers.Count > 0 ? 0 : -1;
        ReenableLayer.IsEnabled = layers.Count > 0;
    }
}
