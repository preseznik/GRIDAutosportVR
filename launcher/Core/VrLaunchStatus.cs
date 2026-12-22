using System.Text.Json;

namespace GRIDAutosportVR;

// Where a VR launch is, for the launcher's progress window and status line (GRID2VR's
// LaunchProgress). The session supervisor (--play-vr) writes vr-launch.json at each step and
// follows the VR renderer's bridge.log once the game runs; the launcher reads it while its
// supervisor runs, and only when it names that supervisor's process.
internal sealed record VrLaunchStatus(int SupervisorId, DateTime SupervisorStartedUtc, string Stage, string Message, string? SessionId = null)
{
    internal const string Checking = "checking", Preparing = "preparing", Steam = "steam", Loading = "loading", Headset = "headset",
        Running = "running", Failed = "failed";
    private static readonly string[] Stages = [Checking, Preparing, Steam, Loading, Headset, Running, Failed];

    internal static string StorePath => Path.Combine(LauncherSettings.DataDirectory, "vr-launch.json");

    internal bool Valid => Stages.Contains(Stage) && Message.Length is > 0 and <= 600 && (SessionId is null || SessionId.Length == 32 && SessionId.All(Uri.IsHexDigit));

    // Written by the supervisor; a failure to write never stops a launch.
    internal static void Report(string stage, string message, string? sessionId = null)
    {
        try
        {
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            var value = new VrLaunchStatus(Environment.ProcessId, self.StartTime.ToUniversalTime(), stage, message, sessionId);
            Directory.CreateDirectory(LauncherSettings.DataDirectory);
            var temporary = StorePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.WriteAllText(temporary, JsonSerializer.Serialize(value)); File.Move(temporary, StorePath, true); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    // Never use a path from the status file. A new headset check can have no session yet.
    internal static string? LastSessionId()
    {
        ProfileStore.NoLinks(StorePath);
        if (!File.Exists(StorePath)) return null;
        using var file = File.OpenRead(StorePath);
        if (file.Length > 4096) throw new IOException("Oversized launch status.");
        var id = JsonSerializer.Deserialize<VrLaunchStatus>(file)?.SessionId;
        if (id is null) return null;
        if (!Guid.TryParseExact(id, "N", out var guid) || guid.ToString("N") != id)
            throw new IOException("Invalid session identifier.");
        return id;
    }

    // The status of the supervisor process with this id and start time, or null.
    internal static VrLaunchStatus? Read(int supervisorId, DateTime supervisorStartedUtc)
    {
        try
        {
            if (!File.Exists(StorePath) || new FileInfo(StorePath).Length > 4096) return null;
            var value = JsonSerializer.Deserialize<VrLaunchStatus>(File.ReadAllText(StorePath));
            return value is { Valid: true } && value.SupervisorId == supervisorId &&
                Math.Abs((value.SupervisorStartedUtc - supervisorStartedUtc).TotalSeconds) < 1 ? value : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    // The step a VR renderer log shows, furthest first.
    internal static (string Stage, string Message) FromBridgeLog(IEnumerable<string> lines)
    {
        string? failure = null;
        bool renderer = false, runtime = false, waiting = false, focused = false;
        foreach (var line in lines)
        {
            if (line.Contains("] VR failed: ", StringComparison.Ordinal)) failure ??= line[(line.IndexOf("] VR failed: ", StringComparison.Ordinal) + 13)..].Trim();
            else if (line.Contains("XR session state=FOCUSED", StringComparison.Ordinal)) focused = true;
            else if (line.Contains("XR session state=", StringComparison.Ordinal) || line.Contains(": waiting_for_session_ready", StringComparison.Ordinal)) waiting = true;
            else if (line.Contains("] OpenXR runtime ", StringComparison.Ordinal)) runtime = true;
            else if (line.Contains("native renderer configured:", StringComparison.Ordinal)) renderer = true;
        }
        if (failure is not null)
            return (Failed, "VR could not start (" + (failure.Length > 200 ? failure[..200] : failure) + "). Quit the game, then open Logs for details.");
        if (focused) return (Running, "VR is running.");
        if (waiting) return (Headset, "Waiting for the headset. Put on your headset…");
        if (runtime) return (Headset, "Connecting to the headset…");
        if (renderer) return (Loading, "Starting the VR renderer…");
        return (Loading, "GRID Autosport is loading…");
    }
}

internal sealed record LaunchProgress(string Message, bool Finished = false, bool Failed = false);
