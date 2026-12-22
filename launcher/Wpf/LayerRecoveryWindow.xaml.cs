namespace GRIDAutosportVR.Wpf;

using System.Windows;

// Add-on layers that stop VR from starting: names what stops working, defaults to Cancel, and
// remembers only by choice. See VrApiLayers.cs.
internal sealed partial class LayerRecoveryWindow : DialogWindow
{
    public LayerRecoveryWindow(VrLayerRecovery recovery)
    {
        InitializeComponent();
        Title = VrApiLayers.WindowTitle; Heading = VrLayerRecovery.Heading;
        LayerConsequences.Text = recovery.Consequences; Question.Text = VrLayerRecovery.Question;
        RememberLayerBypass.Content = VrLayerRecovery.RememberLabel; RememberNote.Text = VrLayerRecovery.RememberNote;
        LayerFailureDetails.Text = recovery.Details;
        ShowLayerDetails.Click += (_, _) =>
        {
            var show = LayerFailureDetails.Visibility != Visibility.Visible;
            LayerFailureDetails.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            ShowLayerDetails.Content = show ? "Hide details" : "Show details";
        };
        RetryWithoutLayers.Click += (_, _) => Accept();
        Loaded += (_, _) => CancelLayerRecovery.Focus();
    }

    public VrLayerRecoveryChoice Choice => new(Accepted, RememberLayerBypass.IsChecked == true);
}
