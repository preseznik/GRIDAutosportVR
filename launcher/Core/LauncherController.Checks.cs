using System.Net.Http;

namespace GRIDAutosportVR;

// The headset check, connected controllers, cockpit textures and the update check at startup.
internal sealed partial class LauncherController
{
    private const string CheckingTextures = "Checking the installed cockpit textures…";

    public bool CheckingHeadset { get; private set; }   // The window stays open until it finishes.
    public HeadsetResolution? Headset { get; private set; } = HeadsetResolution.Load();
    public bool CockpitTexturesInstalled { get; private set; }
    public bool CockpitTextureBusy { get; private set; }
    public string CockpitTextureStatus { get; private set; } = "";

    internal void UseHeadset(HeadsetResolution? headset) { Headset = headset; view.ShowHeadset(); }

    // stereo: a marker in each eye for up to 20 seconds, instead of the runtime query alone.
    public async Task CheckHeadsetAsync(bool stereo)
    {
        if (CheckingHeadset) return;
        CheckingHeadset = true; Outcome = LaunchOutcome.None;
        view.StateChanged();
        try
        {
            Directory.CreateDirectory(Installation.LogDirectory);
            var logFile = Path.Combine(Installation.LogDirectory, (stereo ? "eye-test-" : "openxr-") + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".log");
            view.Notice = stereo ? "Running the headset eye test…" : "Checking the 32-bit OpenXR runtime…";
            // Remembered OpenXR layer bypasses apply; new ones need the Launch VR prompt.
            var installed = await Task.Run(VrApiLayers.Catalog);
            var layers = VrApiLayers.Select(VrApiLayers.Remembered(), installed);
            using var worker = StartProcess(Installation.ProbeStartInfo(ProbePath, stereo, logFile, view.Choices.Runtime, layers)) ?? throw new IOException("The OpenXR probe did not start.");
            await worker.WaitForExitAsync();
            var failure = Installation.ProbeError(worker.ExitCode);
            if (failure is not null && File.Exists(logFile) && VrApiLayers.Failures(await File.ReadAllTextAsync(logFile)) is { Count: > 0 } blocked)
                failure = VrApiLayers.Describe(blocked) + (VrApiLayers.Recovery(await File.ReadAllTextAsync(logFile), installed, layers) is not null
                    ? " Launch VR offers to disable it for GRID Autosport VR only." : " No supported automatic layer bypass is available; disable or repair that OpenXR add-on.");
            if (failure is null && File.Exists(logFile) && HeadsetResolution.FromProbeLog(File.ReadLines(logFile)) is { } headset)
            {
                try { headset.Save(); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                UseHeadset(headset);
            }
            view.Notice = (failure ?? (stereo ? "The probe showed its test pattern." : "Runtime check passed; headset resolution refreshed.")) +
                (File.Exists(logFile) ? Environment.NewLine + logFile : " The probe did not create its log.");
        }
        catch (Exception error) { view.Notice = error.Message; }
        finally
        {
            CheckingHeadset = false;
            view.StateChanged();
        }
    }

    // Bound wheels must be the connected ones (DrivingControls.ResolveDevices): a wheel Windows
    // re-registered keeps its bindings and its recenter button; a missing one, or one that now
    // reports another product, is named before the game starts without it.
    private bool CheckDrivingDevices()
    {
        DrivingControls controls;
        try { controls = DrivingControls.Load(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return true; } // The session reports it.
        static bool Direct(DrivingBinding? binding) => binding is { Keyboard: false } && binding.DeviceType != "xinput_pad";
        var (recenter, flatScreen) = (view.Choices.RecenterDevice, view.Choices.FlatDevice);
        var bound = controls.Enabled && controls.Bindings.Any(Direct);
        if (!bound && !Direct(recenter) && !Direct(flatScreen)) return true;
        List<(string Id, string Product, string Name)> connected;
        try { using var input = new DrivingInput(view.WindowHandle); connected = input.Devices.Where(d => !d.Xbox).Select(d => (d.Id, d.Product, d.Name)).ToList(); }
        catch (Exception error) when (error is IOException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return true; }
        List<string> moved = [], missing = [];
        if (bound)
        {
            (moved, missing) = controls.ResolveDevices(connected);
            if (moved.Count != 0)
                try { controls.Save(); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { view.Notice = "Driving controls: " + error.Message; return false; }
        }
        var before = (recenter, flatScreen);
        recenter = Follow(recenter, "recenter button");
        flatScreen = Follow(flatScreen, "flat screen button");
        if ((recenter, flatScreen) != before) view.ShowDeviceButtons(recenter, flatScreen);
        if (moved.Count != 0)
            view.Notice = "Driving controls now use " + string.Join(", ", moved.Distinct()) + ": Windows re-registered it since your bindings were made.";
        if (missing.Count == 0) return true;
        if (view.ConfirmMissingControllers("These controllers from Driving controls are not connected: " + string.Join(", ", missing.Distinct()) + "." + Environment.NewLine + Environment.NewLine +
            "Their bindings will not work in this session. A wheel switched to another compatibility mode counts as another controller: switch it back, or bind it again in Driving controls." +
            Environment.NewLine + Environment.NewLine + "Connect them and launch again, or launch anyway?")) return true;
        view.Notice = "Launch cancelled. Connect the controller, then launch again.";
        return false;

        // The button on its wheel's new registration, or as it was.
        DrivingBinding? Follow(DrivingBinding? button, string use)
        {
            if (!Direct(button)) return button;
            var single = new DrivingControls { Bindings = [button!] };
            if (single.ResolveDevices(connected).Retargeted.Count == 0) return button;
            moved.Add($"{single.Bindings[0].Device} ({use})");
            return single.Bindings[0];
        }
    }

    // Reads whether the pack is installed (hashing it) off the window's thread at startup.
    public async Task RefreshCockpitTexturesAsync()
    {
        if (CockpitTexturePack.Current is not { } pack) return;
        CockpitTextureStatus = CheckingTextures;
        view.StateChanged();
        await ReadCockpitTexturesAsync(pack);
        if (!view.IsClosed) view.StateChanged();
    }

    // Downloads and installs the pack if it is missing. False when it is not installed afterwards.
    public async Task<bool> EnsureCockpitTexturesAsync(string? localZip = null)
    {
        if (CockpitTexturePack.Current is not { } pack || CockpitTextureBusy) return false;
        CockpitTextureBusy = true;
        CockpitTextureStatus = CheckingTextures;
        view.StateChanged();
        try
        {
            CockpitTexturesInstalled = await Task.Run(() => CockpitTexturePack.Installed(pack));
            if (CockpitTexturesInstalled) return true;
            var result = view.InstallCockpitTextures(pack, localZip);
            CockpitTexturesInstalled = await Task.Run(() => CockpitTexturePack.Installed(pack));
            if (!view.IsClosed)
                view.Notice = CockpitTexturesInstalled ? "Cockpit textures installed."
                    : result.Cancelled ? "Cockpit texture download cancelled. Launch again to retry, or untick Use redrawn cockpit textures to launch with the originals."
                    : "Cockpit textures: " + (result.Failure ?? "not installed.") + " Untick Use redrawn cockpit textures to launch with the originals.";
            return CockpitTexturesInstalled;
        }
        finally
        {
            CockpitTextureBusy = false;
            CockpitTextureStatus = pack.Status(CockpitTexturesInstalled);
            if (!view.IsClosed) view.StateChanged();
        }
    }

    public async Task RemoveCockpitTexturesAsync()
    {
        if (CockpitTexturePack.Current is not { } pack || CockpitTextureBusy) return;
        CockpitTextureBusy = true;
        view.StateChanged();
        try
        {
            await Task.Run(() => CockpitTexturePack.Remove(pack));
            view.Notice = "Cockpit textures removed. VR launches use the original textures" + (view.Choices.NewCockpitTextures ? " until they are downloaded again." : ".");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { view.Notice = "Cockpit textures: " + error.Message; }
        finally
        {
            await ReadCockpitTexturesAsync(pack);
            CockpitTextureBusy = false;
            if (!view.IsClosed) view.StateChanged();
        }
    }

    private async Task ReadCockpitTexturesAsync(CockpitPackCatalog pack)
    {
        CockpitTexturesInstalled = await Task.Run(() => CockpitTexturePack.Installed(pack));
        CockpitTextureStatus = pack.Status(CockpitTexturesInstalled);
    }

    // At startup (Help / About → Check for updates at startup): a quiet check that only reports a
    // newer release. Failures, including the release list not being public, are not shown.
    private async Task CheckUpdatesAsync()
    {
        try
        {
            var prefs = UpdatePreferences.Load();
            if (!prefs.CheckAtStartup) return;
            using var http = Updates.CreateClient();
            var release = await new Updates(http).Check(prefs.Experimental, CancellationToken.None);
            if (release is not null && !view.IsClosed && !Supervising)
            {
                // After what the launcher said when it opened, such as why this is the Classic window.
                var update = $"Update available: {release.Tag}. Open Help / About (? or F1) to download and install it.";
                view.Notice = view.Notice is "" or Unsaved ? update : view.Notice + Environment.NewLine + update;
            }
        }
        catch (Exception error) when (error is IOException or HttpRequestException or System.Text.Json.JsonException or TaskCanceledException
                                          or KeyNotFoundException or InvalidOperationException or UnauthorizedAccessException) { }
    }
}
