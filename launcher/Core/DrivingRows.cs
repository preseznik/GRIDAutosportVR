namespace GRIDAutosportVR;

// The bindings table and the calibration of one binding, as both launchers show them.

// One line: an action with one of its bindings, or with none.
internal sealed record DrivingRow(string Action, DrivingBinding? Binding)
{
    private bool Analog => Binding is { Keyboard: false };
    public string Device => Binding?.Device ?? "Use game binding";
    public string Input => Binding is null ? "—" : DrivingInput.InputDescription(Binding);
    public string DeadZone => Analog ? Binding!.DeadZone.ToString("P0") : "—";
    public string Saturation => Analog ? Binding!.Saturation.ToString("P0") : "—";
    public string Tip => Binding is null ? "No launcher override for this action." : DrivingInput.Description(Binding) + Environment.NewLine + Binding.DeviceId;
    public override string ToString() => $"{Action}: {(Binding is null ? Device : DrivingInput.Description(Binding))}"; // For screen readers.

    public static IReadOnlyList<DrivingRow> All(DrivingControls controls) =>
        [.. DrivingControls.Actions.SelectMany(action => controls.Bindings.Where(binding => binding.Action == action).OrderBy(binding => !binding.Keyboard)
            .Select(binding => (DrivingBinding?)binding).DefaultIfEmpty().Select(binding => new DrivingRow(action, binding)))];

    // The line to select after a change: the same action on the same device, else the action's first.
    public static DrivingRow Again(IReadOnlyList<DrivingRow> rows, DrivingRow? selected)
    {
        var action = selected?.Action ?? DrivingControls.Actions[0];
        return rows.LastOrDefault(row => row.Action == action && StringComparer.OrdinalIgnoreCase.Equals(row.Binding?.DeviceId, selected?.Binding?.DeviceId)) ?? rows.First(row => row.Action == action);
    }
}

internal static class DrivingCalibration
{
    public const decimal MaxDeadZone = 90, MinSaturation = 10; // Percent.

    public static string Help(string action) =>
        "Deadzone ignores input near rest. Saturation is the travel needed for full output: 100% uses all travel; lowering it makes the control more sensitive. Defaults are 0% and 100%. Deadzone must stay below saturation." +
        (action == "Clutch" ? "\n\nManual H-pattern + clutch treats the final 2% of calibrated travel as fully pressed." : "") +
        "\n\nbiDir uses half of a centered axis; uniDir uses the full travel of a pedal or lever.";

    // Why this calibration cannot be used, or null.
    public static string? Problem(DrivingBinding binding)
    {
        if (binding.DeadZone >= binding.Saturation) return "Deadzone must be below saturation.";
        var check = new DrivingControls { Bindings = [binding] };
        try { check.Validate(); } catch (IOException error) { return error.Message; }
        return check.Problems() is { Count: > 0 } problems ? string.Join(Environment.NewLine, problems) : null;
    }
}
