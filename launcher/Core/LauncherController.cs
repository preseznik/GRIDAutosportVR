namespace GRIDAutosportVR;

// The launcher without its window: the game folder, installed content and saved choices here;
// launching, ending and restoring sessions in LauncherController.Sessions.cs; the headset, controller,
// cockpit texture and update checks in LauncherController.Checks.cs. A window shows it through
// ILauncherView and calls it on its own thread, where awaits return.
internal sealed partial class LauncherController
{
    private const string Unsaved = "Unsaved changes. Save settings or launch to keep them.";
    private readonly ILauncherView view;
    private string? catalogFolder;
    private DateTime hudFileSeen;
    private CancellationTokenSource? cleanupLifetime;

    public LauncherController(ILauncherView view, string? gameFolder, string? probePath, string? rendererPath)
    {
        this.view = view; GameFolder = gameFolder; ProbePath = probePath; RendererPath = rendererPath;
        ProfileService.GameFolder = () => GameFolder;
    }

    public string? GameFolder { get; private set; }
    public string? ProbePath { get; }
    public string? RendererPath { get; }
    public Choices Saved { get; private set; } = new();
    public ContentCatalog Catalog { get; private set; } = ContentCatalog.Empty;
    public bool Busy => CheckingHeadset || Supervising || Recovering;

    public LauncherActions Actions() => LauncherActions.For(this, view.Choices, view.CapturingShortcut);

    // Shows the saved choices and the game's state, once the window's controls exist.
    public void Open() { LoadChoices(); RefreshInstallation(); }

    // Once the window is shown: a quiet update check, then clean-up of old data while the launcher stays open.
    public async Task StartAsync()
    {
        cleanupLifetime = new();
        var token = cleanupLifetime.Token;
        await CheckUpdatesAsync();
        if (!token.IsCancellationRequested && GameFolder is { } folder)
            _ = Task.Run(() => DataCleanup.WhileOpen(folder, token), token);
    }

    public void Stop() { cleanupLifetime?.Cancel(); cleanupLifetime?.Dispose(); cleanupLifetime = null; }

    public void ChooseGame(string folder)
    {
        if (!Installation.GameExists(folder)) { view.Notice = Installation.FolderProblem(folder); return; }
        cleanupLifetime?.Cancel();
        GameFolder = folder; Outcome = LaunchOutcome.None;
        view.Notice = Installation.UntestedNotice(folder) ?? "Game folder selected.";
        RefreshInstallation();
    }

    // Reads the installed content, and restores the files an interrupted session left.
    private void RefreshInstallation()
    {
        RecoveryError = null;
        LoadCatalog();
        var recovered = false;
        if (Installation.GameExists(GameFolder))
        {
            try { recovered = VrPlaySession.Recover(GameFolder); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { RecoveryError = error.Message; }
        }
        view.StateChanged();
        if (recovered) view.Notice = "Restored the game files from the interrupted VR session.";
        _ = RemoveLeftoversAsync(GameFolder);
    }

    // Session files Windows still had in use when the game files were restored (VrPlaySession.Leftovers.cs):
    // deleted as soon as they are released. Any left after half a minute go at the next start or session.
    private async Task RemoveLeftoversAsync(string? folder)
    {
        for (var attempt = 0; attempt < 30 && !view.IsClosed; ++attempt)
        {
            if (await Task.Run(() => VrPlaySession.RemoveLeftovers(folder)) == 0) return;
            await Task.Delay(TimeSpan.FromSeconds(1));
        }
    }

    private void LoadCatalog()
    {
        if (string.Equals(catalogFolder, GameFolder, StringComparison.OrdinalIgnoreCase) && Catalog.Cars.Count > 0) return;
        catalogFolder = GameFolder;
        try { UseCatalog(Installation.GameExists(GameFolder) ? RaceSession.Load(GameFolder!) : ContentCatalog.Empty); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            UseCatalog(ContentCatalog.Empty);
            view.Notice = "Could not read the installed cars and tracks. " + error.Message;
        }
    }

    internal void UseCatalog(ContentCatalog catalog) { Catalog = catalog; view.ShowCatalog(catalog); view.StateChanged(); }

    private void LoadChoices()
    {
        try { Saved = LauncherSettings.Load(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Saved = new();
            view.Notice = "Could not read the launcher settings; defaults are shown. " + error.Message;
        }
        view.ShowChoices(Saved);
        if (view.Notice == Unsaved && view.Choices == Saved) view.Notice = ""; // Classic's editors were filled one by one.
        hudFileSeen = HudPlacementFile.Written();
    }

    public bool SaveChoices(bool announce)
    {
        try
        {
            var choices = view.Choices;
            LauncherSettings.Save(choices);
            Saved = choices;
            hudFileSeen = HudPlacementFile.Written();
            if (announce) view.Notice = "Settings saved for the next launch.";
            view.StateChanged();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            view.Notice = "Could not save the launcher settings. " + error.Message;
            return false;
        }
    }

    public void RestoreDefaults()
    {
        view.ShowChoices(new());
        view.Notice = "Launcher defaults restored. Save settings or launch to keep them.";
    }

    // The other launcher window, now and at every later start. It is started while this one still has the
    // focus, so Windows brings it to the front, and only then does this one close.
    public void SwitchLauncher(bool classic)
    {
        if (!Actions().SwitchLauncher) return;
        if (view.Choices != Saved && view.AskAboutUnsaved() is var answer && (answer == UnsavedAnswer.Cancel || answer == UnsavedAnswer.Save && !SaveChoices(false))) return;
        var other = classic ? "Classic launcher" : "new launcher";
        var before = LauncherSettings.LoadWindow().Classic;
        try { view.RememberLauncher(classic); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { view.Notice = $"The {other} was not opened, because the choice could not be saved: {error.Message}"; return; }
        try { (StartProcess(Installation.LauncherStartInfo(GameFolder)) ?? throw new IOException("it did not start.")).Dispose(); }
        catch (Exception error)
        {
            view.Notice = $"The {other} could not be opened: {error.Message}";
            try { view.RememberLauncher(before); } catch (Exception again) when (again is IOException or UnauthorizedAccessException) { }
            return;
        }
        view.CloseForOther();
    }

    // After any edit in the window.
    public void ChoiceEdited()
    {
        Outcome = LaunchOutcome.None;
        if (view.Choices != Saved) view.Notice = Unsaved;
        else if (view.Notice == Unsaved) view.Notice = ""; // several choices applied one by one match again
        view.StateChanged();
    }

    // The seat panel's HUD page saved a new placement during a VR session: show it, unless the HUD
    // sliders have unsaved changes.
    public void ReloadHudPlacement()
    {
        var written = HudPlacementFile.Written();
        if (written == hudFileSeen) return;
        hudFileSeen = written;
        var choices = view.Choices;
        if (HudPlacementFile.Read() is not { } hud || hud == Saved.Hud || choices.Hud != Saved.Hud) return;
        var edited = choices != Saved;
        Saved = Saved.WithHud(hud);
        view.ShowHudPlacement(hud);
        if (!edited) view.Notice = "HUD placement from the cockpit loaded.";
    }
}
