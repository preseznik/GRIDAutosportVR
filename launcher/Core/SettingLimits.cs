namespace GRIDAutosportVR;

// Graphics -> VR rendering -> VR render scale, percent of the headset's recommended eye size.
internal static class RenderScale
{
    internal const int Minimum = 50, Maximum = 300;
}

// Distances in metres: the VR HUD (0.15-20 m in 0.05 m steps) and the seated screen (1.5-6 m in 0.5 m steps).
internal static class Distances
{
    internal const decimal HudMinimum = HudPlacement.MinDistance, HudMaximum = HudPlacement.MaxDistance, ScreenMinimum = 1.5m, ScreenMaximum = 6m;
    internal const int HudSteps = 20, ScreenSteps = 2; // per metre
    internal static bool Valid(decimal metres, decimal minimum, decimal maximum, int stepsPerMetre) =>
        metres >= minimum && metres <= maximum && metres * stepsPerMetre == decimal.Truncate(metres * stepsPerMetre);
    internal static bool ValidHud(decimal metres) => Valid(metres, HudMinimum, HudMaximum, HudSteps);
    internal static bool ValidScreen(decimal metres) => Valid(metres, ScreenMinimum, ScreenMaximum, ScreenSteps);
}
