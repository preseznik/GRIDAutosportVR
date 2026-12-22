using System.Net.Http;
using System.Text.Json;

namespace GRIDAutosportVR;

// Help / About's updates without their controls: the two choices, the check, the download and its
// installation, and the way back to the Stable release.
internal sealed class LauncherUpdates : IDisposable
{
    public const string StartupLabel = "Check for updates at startup", ExperimentalLabel = "Include experimental releases";

    private readonly HttpClient http = Updates.CreateClient();
    private readonly Func<bool, CancellationToken, Task<AppRelease?>> checkForRelease;
    private readonly string? gameFolder;
    private readonly bool idle; // No session runs: installing closes the launcher.
    private CancellationTokenSource? operation;
    private UpdatePreferences choices = new();
    private AppRelease? release;
    private bool returningStable, closed;

    public LauncherUpdates(string? gameFolder, bool idle, Func<bool, CancellationToken, Task<AppRelease?>>? releaseCheck = null)
    {
        (this.gameFolder, this.idle) = (gameFolder, idle);
        checkForRelease = releaseCheck ?? ((experimental, token) => new Updates(http).Check(experimental, token));
    }

    public string Status { get; private set; } = "Check GitHub Releases for a newer version. No GitHub account is needed.\nClose the game before updating. Your settings are kept.";
    public AppRelease? Available => returningStable ? null : release;
    public bool CheckAtStartup => choices.CheckAtStartup;
    public bool Experimental => choices.Experimental;
    public bool CanCheck => operation is null;
    public bool CanReadNotes => operation is null && release is not null;
    public bool CanInstall => idle && operation is null && release?.Installer is not null;
    public static bool OffersStable => BuildInfo.Channel == "Experimental";
    public bool CanReturnToStable => idle && operation is null;
    public bool Downloading { get; private set; }
    public int Percent { get; private set; }

    public event Action? Changed; // Any of these.
    public Func<string, string, bool> Confirm { get; set; } = (_, _) => false; // Asks a question under a title.
    public Action CloseLauncher { get; set; } = () => { };

    private void Say(string? status = null)
    {
        if (closed) return;
        if (status is not null) Status = status;
        Changed?.Invoke();
    }

    public async Task StartAsync(bool check)
    {
        try { choices = UpdatePreferences.Load(); Say(); }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException) { Say(error.Message); return; }
        if (check) await CheckAsync();
    }

    public void AtStartup(bool value) => Save(choices with { CheckAtStartup = value });

    public async Task IncludeExperimentalAsync(bool value)
    {
        Found(null); Save(choices with { Experimental = value });
        await CheckAsync();
    }

    private void Save(UpdatePreferences next)
    {
        choices = next;
        try { next.Save(); Say(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Say(error.Message); }
    }

    private void Found(AppRelease? value)
    {
        release = value; returningStable = false;
        Say(value is null ? "You have the latest available release."
            : $"Update available: {value.Tag}" + (value.Installer is null ? ". No verified installer is attached; open GitHub Releases." : ". Ready to download."));
    }

    private static bool Expected(Exception error) =>
        error is IOException or HttpRequestException or JsonException or OperationCanceledException or KeyNotFoundException or InvalidOperationException;

    public async Task CheckAsync()
    {
        if (closed || operation is not null) return;
        operation = new(); returningStable = false; Say("Checking GitHub…");
        var token = operation.Token;
        try { var found = await checkForRelease(Experimental, token); if (!token.IsCancellationRequested) Found(found); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (Expected(error)) { Found(null); Say("Update check failed: " + error.Message); }
        finally { Finish(); }
    }

    public async Task ReturnToStableAsync()
    {
        if (closed || !CanReturnToStable) return;
        operation = new(); Say("Finding the latest Stable release…");
        try
        {
            var stable = await new Updates(http).Check(false, operation.Token, allowOlder: true);
            if (closed) return;
            if (stable?.Installer is null) throw new IOException("No verified Stable installer is available yet.");
            if (!Confirm($"Install Stable {stable.Tag}? This may be an older version. Your settings are kept.", "Return to stable")) { Say("The installed version is kept."); return; }
            release = stable; returningStable = true; Say("Stable release selected. Choose Download and install to continue.");
        }
        catch (Exception error) when (Expected(error)) { Say(error.Message); }
        finally { Finish(); }
    }

    public async Task InstallAsync()
    {
        if (closed || !CanInstall || release?.Installer is not { } asset) return;
        using var pause = new DataCleanup.Pause(); // Includes the handoff to Setup.
        operation = new(); Percent = 0; Downloading = true; Say("Downloading " + release.Tag + "…");
        var token = operation.Token;
        try
        {
            var reporting = new Progress<int>(percent => { Percent = Math.Clamp(percent, 0, 100); Say(); });
            var file = await Task.Run(() => new Updates(http).Download(asset, reporting, token), token);
            if (closed || token.IsCancellationRequested) return;
            var previous = UpdatePreferences.Load();
            if (returningStable) (previous with { Experimental = false }).Save();
            try { Updates.Install(file, asset, gameFolder); }
            catch { if (returningStable) previous.Save(); throw; }
            // The installer replaces the launcher; closing it releases its files (the installer waits for it).
            CloseLauncher();
        }
        catch (OperationCanceledException) { Say("Download cancelled."); }
        catch (Exception error) when (error is IOException or HttpRequestException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { Say(error.Message); }
        finally { Downloading = false; Finish(); }
    }

    public void CancelDownload() => operation?.Cancel();

    // The release's page on GitHub.
    public void OpenNotes() { if (release is not null && Branding.OpenPage(release.Page.AbsoluteUri) is { } problem) Say(problem); }

    private void Finish() { operation?.Dispose(); operation = null; Say(); }

    public void Dispose() { closed = true; operation?.Cancel(); http.Dispose(); }
}
