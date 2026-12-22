using System.Diagnostics;

namespace GRIDAutosportVR;

internal enum LaunchStepState { Done, Current, Ahead, Failed }

internal sealed record LaunchStep(string Text, LaunchStepState State);

// A launch as a list of steps, from the supervisor's stage (VrLaunchStatus): what is done, what
// happens now in the supervisor's own words, and what is still to come.
internal static class LaunchSteps
{
    private static readonly (string Stage, string Ahead, string Done)[] Vr =
    [
        (VrLaunchStatus.Checking, "Check the headset", "Headset checked"),
        (VrLaunchStatus.Preparing, "Prepare the game files", "Game files prepared"),
        (VrLaunchStatus.Steam, "Start GRID Autosport", "GRID Autosport started"),
        (VrLaunchStatus.Loading, "Start the VR renderer", "VR renderer started"),
        (VrLaunchStatus.Headset, "Connect to the headset", "Headset connected"),
        (VrLaunchStatus.Running, "VR is running", "VR is running"),
    ];
    private static readonly (string Stage, string Ahead, string Done)[] Desktop =
    [
        (VrLaunchStatus.Preparing, "Prepare the game files", "Game files prepared"),
        (VrLaunchStatus.Steam, "Start GRID Autosport", "GRID Autosport started"),
        (VrLaunchStatus.Running, "The game is running", "The game is running"),
    ];

    // stage: the furthest one so far, or null before the supervisor's first report. message: its step now.
    public static IReadOnlyList<LaunchStep> For(string? stage, string message, bool desktop, bool failed = false)
    {
        var steps = desktop ? Desktop : Vr;
        var now = Math.Max(0, Array.FindIndex(steps, step => step.Stage == stage));
        return [new("Settings saved", LaunchStepState.Done), .. steps.Select((step, i) =>
            i < now ? new LaunchStep(step.Done, LaunchStepState.Done)
            : i > now ? new LaunchStep(step.Ahead, LaunchStepState.Ahead)
            : failed ? new LaunchStep(step.Ahead + ": failed", LaunchStepState.Failed)
            : stage == VrLaunchStatus.Running ? new LaunchStep(step.Done, LaunchStepState.Done)
            : new LaunchStep(message, LaunchStepState.Current))];
    }
}

// The launch progress window without its controls: the step now and the time so far. A failure stays
// until the player closes it.
internal sealed class LaunchProgressState
{
    private readonly Stopwatch watch = Stopwatch.StartNew();

    public string Step { get; private set; } = "Saving launch settings…";
    public bool Stopped { get; private set; }
    public bool Finished { get; private set; } // The window closes.
    public string Title => Stopped ? "GRID Autosport VR launch stopped" : "Launching GRID Autosport in VR";
    public string Hint => Stopped ? "Close this message to return to the launcher." : "This closes when VR starts. You can hide it and let loading continue.";
    public string Dismiss => Stopped ? "Close" : "Hide";
    public string Elapsed => $"Elapsed: {(int)watch.Elapsed.TotalMinutes}:{watch.Elapsed.Seconds:00}";

    public void Take(LaunchProgress update)
    {
        if (Stopped || Finished) return;
        if (update.Finished) { Finished = true; return; }
        Step = update.Message;
        if (!update.Failed) return;
        Stopped = true; watch.Stop();
    }
}
