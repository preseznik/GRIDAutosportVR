using System.Diagnostics;

namespace GRIDAutosportVR;

internal enum LaunchOutcome { None, Finished, Failed }

// Launch, Launch VR, End session and Restore original files. The session itself runs in a supervisor
// (this launcher started again with --play-vr or --play-desktop), so closing the window strands nothing.
internal sealed partial class LauncherController
{
    private static readonly TimeSpan StatusInterval = TimeSpan.FromMilliseconds(500);
    private ILaunchProgress? progress;
    private (int Id, DateTime StartedUtc)? supervisor;

    // Tests start processes of their own.
    internal Func<ProcessStartInfo, Process?> StartProcess { get; set; } = Process.Start;

    public bool Supervising { get; private set; }
    public bool DesktopSession { get; private set; }   // The running session is a desktop Launch.
    public bool Ending { get; private set; }
    public bool Recovering { get; private set; }
    public string? RecoveryError { get; private set; }
    public VrLaunchStatus? LaunchStatus { get; private set; }
    public string? LaunchStage { get; private set; }   // The furthest stage of this launch, or of the last one.
    public LaunchOutcome Outcome { get; private set; } // Of the last session, until the player does something else.

    public Task LaunchVrAsync() => RunSessionAsync(desktop: false);

    public async Task LaunchDesktopAsync()
    {
        Outcome = LaunchOutcome.None;
        if (!SaveChoices(false)) return;
        if (!GameIdle() || !ApplyDesktopGraphics()) return;
        // Normal starts the unmodified game, unless a career profile is selected: its saves need the VR renderer.
        if (view.Choices.LaunchMode == "Normal" && !ProfileSelected()) StartUnmodifiedGame(); else await RunSessionAsync(desktop: true);
    }

    // desktop: Launch with Practice / Race, the same session on the desktop without the headset.
    private async Task RunSessionAsync(bool desktop)
    {
        if (Supervising || CheckingHeadset || GameFolder is null || !CheckDrivingDevices() || !SaveChoices(false)) return;
        using var pause = new DataCleanup.Pause();
        if (!desktop && view.Choices.NewCockpitTextures && CockpitTexturePack.Current is not null && !await EnsureCockpitTexturesAsync()) return;
        Supervising = true;
        DesktopSession = desktop;
        LaunchStatus = null; LaunchStage = null; Outcome = LaunchOutcome.None;
        progress = view.OpenLaunchProgress();
        progress.DisplayProgress(new(desktop ? "Preparing the game files…" : "Checking the headset…"));
        view.StateChanged();
        try
        {
            view.Notice = LaunchNotice(view.Choices, desktop);
            // An OpenXR add-on layer may block the headset check: name it, and with the player's
            // agreement launch again with it disabled for GRID Autosport VR only (VrApiLayers.cs).
            List<VrLayerBypass> approved = [], remember = [];
            for (var attempt = 0; ; ++attempt)
            {
                using var worker = StartProcess(desktop ? Installation.DesktopSessionStartInfo(GameFolder) : Installation.VrStartInfo(GameFolder, approved, remember))
                    ?? throw new IOException("The session supervisor did not start.");
                supervisor = (worker.Id, worker.StartTime.ToUniversalTime()); LaunchStatus = null; LaunchStage = null;
                var finished = FinishAsync(worker);
                while (await Task.WhenAny(finished, Task.Delay(StatusInterval)) != finished)
                    if (!view.IsClosed) ReadLaunchStatus();
                var detail = await finished;
                if (view.IsClosed) return;
                ReadLaunchStatus(); supervisor = null;
                if (worker.ExitCode == VrLayerBlockedException.ExitCode && attempt < 4 && VrApiLayers.ReadRecovery() is { } recovery)
                {
                    view.Notice = "Review the VR compatibility prompt to continue…";
                    progress.DisplayProgress(new("Review the VR compatibility prompt to continue…"));
                    var choice = view.ConfirmLayerRecovery(recovery);
                    if (view.IsClosed) return;
                    if (!choice.Retry) { view.Notice = "VR launch cancelled. No OpenXR layer was disabled."; progress.Close(); break; }
                    approved.AddRange(recovery.Layers);
                    if (choice.Remember) remember.AddRange(recovery.Layers);
                    view.Notice = "Checking the headset again with " + string.Join(", ", recovery.Layers.Select(layer => layer.DisplayName)) + " disabled for GRID Autosport VR…";
                    progress.DisplayProgress(new(view.Notice));
                    continue;
                }
                Outcome = worker.ExitCode == 0 ? LaunchOutcome.Finished : LaunchOutcome.Failed;
                view.Notice = worker.ExitCode == 0 ? (desktop ? "Session ended. Original game files restored." : "VR session ended. Original game files restored.")
                    : approved.Count > 0 && worker.ExitCode == VrLayerBlockedException.ExitCode ? $"VR still could not start after disabling {string.Join(", ", approved.Select(layer => layer.DisplayName))}. {detail}"
                    : detail.Length > 0 ? detail : (desktop ? "The session" : "VR session") + " exited with code " + worker.ExitCode + ".";
                if (worker.ExitCode == 0 || LaunchStatus?.Stage == VrLaunchStatus.Running) progress.Close();
                else progress.DisplayProgress(new(view.Notice, Failed: true));
                break;
            }
        }
        catch (Exception error) { Outcome = LaunchOutcome.Failed; if (!view.IsClosed) { view.Notice = error.Message; progress.DisplayProgress(new(error.Message, Failed: true)); } }
        finally
        {
            supervisor = null; LaunchStatus = null;
            Supervising = false; DesktopSession = false;
            if (!view.IsClosed) { view.SessionEnded(); RefreshInstallation(); }
        }
    }

    // The supervisor's error output, once it has exited.
    private static async Task<string> FinishAsync(Process worker)
    {
        var errors = worker.StandardError.ReadToEndAsync();
        await worker.WaitForExitAsync();
        return (await errors).Trim();
    }

    private string LaunchNotice(Choices choices, bool desktop)
    {
        var normal = choices.LaunchMode == "Normal";
        if (desktop)
            return normal ? "The game starts on the desktop with your career profile. Exit the game as usual: the launcher then restores the original game files."
                : RaceSession.Summary(choices, Catalog) + " The game starts on the desktop. Finish with Quit in the game's pause menu: the launcher then restores the original game files.";
        return (normal ? "" : RaceSession.Summary(choices, Catalog) + " ") +
            $"Checking the headset before starting the game. Put on your headset. Press {RecenterShortcut.Label(choices.RecenterKey, choices.RecenterModifiers)} in the game to recenter" +
            (choices.FlatKey == 0 ? "." : $", {FlatScreen.Label(choices.FlatKey, choices.FlatModifiers)} for the flat screen and back.");
    }

    // The running supervisor's step: progress window and status line.
    private void ReadLaunchStatus()
    {
        if (supervisor is not { } current || VrLaunchStatus.Read(current.Id, current.StartedUtc) is not { } status || status == LaunchStatus) return;
        LaunchStatus = status;
        if (status.Stage != VrLaunchStatus.Failed) LaunchStage = status.Stage;
        progress?.DisplayProgress(new(status.Message, Finished: status.Stage == VrLaunchStatus.Running, Failed: status.Stage == VrLaunchStatus.Failed));
        if (status.Stage == VrLaunchStatus.Failed) view.Notice = status.Message;
        view.StateChanged();
    }

    public async Task EndSessionAsync()
    {
        if (!Supervising || Ending || GameFolder is not { } folder) return;
        Ending = true;
        view.StateChanged();
        try
        {
            view.Notice = "Closing GRID Autosport…";
            var closed = await Task.Run(() => VrPlaySession.EndSession(folder, TimeSpan.FromSeconds(15)));
            if (!view.IsClosed && Supervising)
                view.Notice = closed ? "GRID Autosport closed. Restoring the original game files…" : "GRID Autosport is not running yet. The session ends when the launch times out.";
        }
        catch (Exception error) { if (!view.IsClosed) view.Notice = error.Message; }
        finally
        {
            Ending = false;
            if (!view.IsClosed) view.StateChanged();
        }
    }

    public async Task RecoverAsync()
    {
        if (GameFolder is not { } folder) return;
        using var pause = new DataCleanup.Pause();
        Recovering = true; Outcome = LaunchOutcome.None;
        view.StateChanged();
        try
        {
            var restored = await Task.Run(() => VrPlaySession.Recover(folder));
            RecoveryError = null;
            view.Notice = restored ? "Original game files restored." : "No VR session needed restoring.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            RecoveryError = error.Message;
            view.Notice = error.Message;
        }
        finally
        {
            Recovering = false;
            view.StateChanged();
        }
    }

    // The game rewrites its graphics settings when it exits, so they are set only while it is closed.
    private bool GameIdle()
    {
        try { VrPlaySession.EnsureIdle(); return true; }
        catch (IOException error) { view.Notice = error.Message; return false; }
    }

    private bool ApplyDesktopGraphics()
    {
        try { GraphicsCatalog.SetDesktopGraphics(view.Choices); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            view.Notice = "Desktop graphics could not be set: " + error.Message;
            return false;
        }
    }

    private static bool ProfileSelected()
    {
        try { return ProfileService.Open().SelectedId() != ProfileStore.CurrentCareer; }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException) { return true; }
    }

    private void StartUnmodifiedGame()
    {
        if (!SaveChoices(false)) return;
        using var pause = new DataCleanup.Pause();
        try
        {
            StartProcess(Installation.DesktopStartInfo(GameFolder))?.Dispose();
            view.Notice = "Requested desktop launch.";
        }
        catch (Exception error) { view.Notice = error.Message; }
        view.StateChanged();
    }

    // The given log folder, or the latest session's.
    public void OpenLogs(string? folder = null)
    {
        try
        {
            folder ??= Installation.LatestLogs();
            ProfileStore.NoLinks(folder);
            Directory.CreateDirectory(folder);
            StartProcess(new(folder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error) { view.Notice = error.Message; }
    }
}
