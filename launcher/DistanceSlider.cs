// Ported from GRID2VR/launcher/HudDistanceSlider.cs (2026-11-12), with its range and step as parameters:
// a distance in metres (VR HUD 0.15–20 m in 0.05 m steps, seated screen 1.5–6 m in 0.5 m steps).
using System.ComponentModel;

namespace GRIDAutosportVR;

internal sealed class DistanceSlider : UserControl
{
    internal const decimal HudMinimum = HudPlacement.MinDistance, HudMaximum = HudPlacement.MaxDistance, ScreenMinimum = 1.5m, ScreenMaximum = 6m;
    internal const int HudSteps = 20, ScreenSteps = 2; // per metre
    private readonly decimal minimum, maximum;
    private readonly int steps;
    private readonly TrackBar track;
    private readonly Label valueText;
    public event EventHandler? ValueChanged;

    public DistanceSlider(string name, string label, decimal minimum, decimal maximum, decimal value, int stepsPerMetre)
    {
        this.minimum = minimum; this.maximum = maximum; steps = stepsPerMetre;
        track = new() { Name = name + "Slider", AccessibleName = label, Minimum = (int)(minimum * steps), Maximum = (int)(maximum * steps),
            Value = (int)(value * steps), SmallChange = 1, LargeChange = steps, TickFrequency = steps, Dock = DockStyle.Fill, AutoSize = false, Margin = Padding.Empty };
        valueText = new() { Name = name + "Value", AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(8, 0, 0, 0) };
        Name = name; AccessibleName = label; Dock = DockStyle.Top; Height = 42; Width = 280; MinimumSize = new Size(150, 42); TabStop = false;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100)); layout.ColumnStyles.Add(new(SizeType.AutoSize));
        layout.Controls.Add(track); layout.Controls.Add(valueText); Controls.Add(layout);
        track.ValueChanged += (_, _) => { RefreshValue(); ValueChanged?.Invoke(this, EventArgs.Empty); };
        RefreshValue();
    }

    internal static bool Valid(decimal metres, decimal minimum, decimal maximum, int stepsPerMetre) =>
        metres >= minimum && metres <= maximum && metres * stepsPerMetre == decimal.Truncate(metres * stepsPerMetre);
    internal static bool ValidHud(decimal metres) => Valid(metres, HudMinimum, HudMaximum, HudSteps);
    internal static bool ValidScreen(decimal metres) => Valid(metres, ScreenMinimum, ScreenMaximum, ScreenSteps);
    private string StepText => steps == HudSteps ? "0.05 m" : "0.5 m";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Value
    {
        get => track.Value / (decimal)steps;
        set
        {
            if (!Valid(value, minimum, maximum, steps)) throw new ArgumentOutOfRangeException(nameof(value), $"{minimum:0.#}–{maximum:0.#} m in {StepText} steps.");
            track.Value = (int)(value * steps);
        }
    }

    private void RefreshValue()
    {
        valueText.Text = $"{Value:0.##} m";
        track.AccessibleDescription = AccessibleDescription = $"{Value:0.##} metres; {minimum:0.##}–{maximum:0.#} metres in {StepText} steps";
    }
}
