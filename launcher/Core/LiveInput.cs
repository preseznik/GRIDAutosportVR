namespace GRIDAutosportVR;

// The live input window without its controls: every device as it is now, without assigning bindings or
// synthesizing input, and the one-second rumble / force feedback test. Raw axis values intentionally
// show the rest endpoint before any binding calibration.
internal sealed class LiveInput(IReadOnlyList<DrivingBinding> bindings) : IDisposable
{
    public const int PollInterval = 50, TestTime = 1000; // Milliseconds.
    private static readonly string[] XboxAxes = ["Left stick X", "Left stick Y", "Right stick X", "Right stick Y", "Left trigger", "Right trigger"],
        DirectAxes = ["X axis", "Y axis", "Z axis", "X rotation", "Y rotation", "Z rotation", "Slider 0", "Slider 1"];
    private IDrivingDevices? input;
    private DrivingInput.Device? playing;

    public IReadOnlyList<DrivingInput.Device> Devices => input?.Devices ?? [];
    public IReadOnlyList<DrivingBinding> Missing => MissingDevices(bindings, Devices);
    public bool TestAvailable => input?.FeedbackAvailable == true;

    // Finds the devices connected now. DirectInput needs a window.
    public void Open(nint window) { Close(); input = DrivingInput.Open(window); }
    public DrivingInput.Sample Read(DrivingInput.Device device) => input is null ? DrivingInput.Sample.Empty() : input.Read(device);

    // Started: true for a test that plays now, until StopTest.
    public (string Message, bool Started) Test(DrivingInput.Device device)
    {
        if (input is null) return ("", false);
        StopTest();
        var result = input.Feedback(device, TestTime);
        if (result == 1) playing = device;
        return (DrivingInput.FeedbackMessage(device, result, result < 0 ? input.FeedbackError() : null, input.FeedbackShapeResults()), result == 1);
    }
    public void StopTest() { if (playing is { } device) input?.Feedback(device, 0); playing = null; }

    private void Close() { StopTest(); input?.Dispose(); input = null; }
    public void Dispose() => Close();

    // ==== In words ====

    public string Status(int connected) => Devices.Count == 0 ? "No controllers detected. Connect a device, then refresh." : $"Live — {connected} of {Devices.Count} detected devices connected";
    public const string Introduction = "All devices are shown together. Move the wheel, pedals, shifter or controller to see their Windows inputs. Axis values are before calibration; a released pedal may read −100% or +100%. Refresh after connecting a new device.";
    public const string HatsLabel = "Hats (zero based)";
    public static string ButtonsLabel(DrivingInput.Device device) => device.Xbox ? "Buttons" : "Buttons (zero based)";
    public const string Paused = "Paused while this window is inactive.";
    public static string Connection(DrivingInput.Device device, DrivingInput.Sample sample) => (sample.Connected != 0 ? "Connected · " : "Disconnected · ") + device.Id;
    public static IReadOnlyList<string> Axes(DrivingInput.Device device) => device.Xbox ? XboxAxes : DirectAxes;
    // -1 to 1, or null for an axis this device does not have.
    public static float? Axis(DrivingInput.Sample sample, int axis) =>
        sample.Connected != 0 && (sample.Axes & (1u << axis)) != 0 && float.IsFinite(sample.Values[axis]) ? Math.Clamp(sample.Values[axis], -1, 1) : null;
    public static string AxisText(float? value) => value?.ToString("+0.0%;−0.0%;0.0%") ?? "—";
    public static string TestLabel(DrivingInput.Device device) => device.Xbox ? "Test rumble" : "Test force feedback";
    public static string MissingNote(DrivingBinding saved) =>
        $"Saved device not connected: {saved.Device}\n{saved.DeviceId}\nReconnect it and refresh. Changing a wheel's compatibility mode may change its identity.";

    internal static IReadOnlyList<DrivingBinding> MissingDevices(IEnumerable<DrivingBinding> saved, IEnumerable<DrivingInput.Device> detected) =>
        saved.Where(b => !b.Keyboard && !detected.Any(d => string.Equals(d.Id, b.DeviceId, StringComparison.OrdinalIgnoreCase) && string.Equals(d.Product, b.DeviceType, StringComparison.OrdinalIgnoreCase)))
            .DistinctBy(b => (b.DeviceId.ToUpperInvariant(), b.DeviceType.ToUpperInvariant())).ToArray();

    internal static string ButtonsText(DrivingInput.Device device, DrivingInput.Sample sample)
    {
        if (sample.Connected == 0) return "Disconnected";
        var pressed = new List<string>();
        for (var i = 0; i < 128; ++i)
            if (sample.Buttons[i] != 0)
            {
                if (device.Xbox)
                {
                    if (i < DrivingControls.XboxButtons.Length && DrivingControls.XboxButtons[i].Length != 0)
                        pressed.Add(DrivingControls.XboxButtons[i].Replace("xinput_", "").Replace('_', ' '));
                }
                else pressed.Add(i.ToString());
            }
        return pressed.Count == 0 ? "None" : string.Join(", ", pressed);
    }

    internal static string HatsText(DrivingInput.Device device, DrivingInput.Sample sample)
    {
        if (device.Xbox) return "Shown under buttons";
        if (sample.Connected == 0) return "Disconnected";
        return string.Join("   ", Enumerable.Range(0, 4).Select(i => $"{i}: " + (DrivingInput.PovNeutral(sample.Pov[i]) ? "center" : (sample.Pov[i] / 100m).ToString("0.##") + "°")));
    }
}
