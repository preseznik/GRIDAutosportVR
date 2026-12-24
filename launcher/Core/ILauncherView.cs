namespace GRIDAutosportVR;

// A launcher window as LauncherController sees it. Every member is used on the window's own thread.
internal interface ILauncherView
{
    Choices Choices { get; }             // As the window shows them now, saved or not.
    string Notice { get; set; }          // The message line.
    bool CapturingShortcut { get; }      // The recenter or flat screen key waits for a key press.
    bool IsClosed { get; }
    nint WindowHandle { get; }           // DirectInput needs one.

    void StateChanged();                 // LauncherController.Actions() may differ now.
    void ShowChoices(Choices choices);   // Replaces everything shown: loaded settings or the defaults.
    void ShowCatalog(ContentCatalog catalog);
    void ShowHudPlacement(HudPlacement hud);
    void ShowDeviceButtons(DrivingBinding? recenter, DrivingBinding? flatScreen);
    void ShowHeadset();                  // LauncherController.Headset changed.
    void SessionEnded();                 // The last VR session and remembered layer bypasses may have changed.

    ILaunchProgress OpenLaunchProgress();
    bool ConfirmMissingControllers(string question);
    VrLayerRecoveryChoice ConfirmLayerRecovery(VrLayerRecovery recovery);
    // Installs the pack in a progress window, from localZip or the download.
    TexturePackResult InstallCockpitTextures(CockpitPackCatalog pack, string? localZip);

    // LauncherController.SwitchLauncher: what to do with unsaved choices, the launcher window to open from
    // now on (kept with this window's own preferences), and closing for it.
    UnsavedAnswer AskAboutUnsaved();
    void RememberLauncher(bool classic);
    void CloseForOther();
}

internal enum UnsavedAnswer { Cancel, Discard, Save }

// The launch progress window. The player may have closed it already: then both do nothing.
internal interface ILaunchProgress
{
    void DisplayProgress(LaunchProgress update);
    void Close();
}

internal sealed record TexturePackResult(bool Cancelled, string? Failure = null);
