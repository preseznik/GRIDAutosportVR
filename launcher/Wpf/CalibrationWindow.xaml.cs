namespace GRIDAutosportVR.Wpf;

using System.Windows;

// The direction, deadzone and saturation of one binding's axis.
internal sealed partial class CalibrationWindow : DialogWindow
{
    private readonly DrivingBinding binding;

    public CalibrationWindow(DrivingBinding binding)
    {
        InitializeComponent();
        this.binding = binding;
        Title = "Calibration — " + binding.Action; Heading = "Calibrate " + binding.Action;
        Input.Text = DrivingInput.Description(binding);
        Direction.Fill(DrivingControls.Calibrations.Select(name => (name, name))); Direction.Pick(binding.Calibration);
        Deadzone.Range(0, DrivingCalibration.MaxDeadZone); Saturation.Range(DrivingCalibration.MinSaturation, 100);
        Deadzone.Value = binding.DeadZone * 100; Saturation.Value = binding.Saturation * 100;
        Help.Text = DrivingCalibration.Help(binding.Action);
        ResetCalibration.Click += (_, _) => { Deadzone.Value = 0; Saturation.Value = 100; };
        Apply.Click += (_, _) =>
        {
            if (DrivingCalibration.Problem(Calibrated) is not { } problem) { Accept(); return; }
            Problem.Text = problem; Problem.Visibility = Visibility.Visible;
        };
    }

    public DrivingBinding Calibrated => binding with { Calibration = Direction.Id(), DeadZone = Deadzone.Value / 100, Saturation = Saturation.Value / 100 };
}
