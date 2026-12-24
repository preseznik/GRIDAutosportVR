namespace GRIDAutosportVR;

// The state at a glance. Green: ready or running. Yellow: something needs the player first. Red: the
// launch failed. Chequered: the session finished and the original files are back.
internal enum LauncherFlag { Green, Yellow, Red, Chequered }

// What a launcher window offers now, with its status line: from the launcher's state and the choices
// shown. Every window enables its controls from this record.
internal sealed record LauncherActions
{
    public bool Editable { get; init; }            // No session, recovery or headset check.
    public bool Idle { get; init; }                // Editable, and no shortcut waits for a key.
    public bool DrivingControls { get; init; }
    public bool LaunchDesktop { get; init; }
    public string DesktopDescription { get; init; } = "";
    public bool LaunchVr { get; init; }
    public string VrDescription { get; init; } = "";
    public bool Save { get; init; }
    public bool Recover { get; init; }
    public bool ChooseGame { get; init; }          // No usable game folder yet.
    public bool SessionRunning { get; init; }
    public bool EndSession { get; init; }
    public bool CheckHeadset { get; init; }
    public bool Event { get; init; }               // Car, track and laps: Practice and Race.
    public bool TimeOfDay { get; init; }
    public bool Camera { get; init; }
    public bool Opponents { get; init; }
    public bool Seat { get; init; }
    public bool InstallCockpitTextures { get; init; }
    public bool RemoveCockpitTextures { get; init; }
    public bool ChangeProfile { get; init; }
    public bool SwitchLauncher { get; init; }      // To the other launcher window.
    public string SessionSummary { get; init; } = "";
    public string Status { get; init; } = "";      // One line with everything.
    public LauncherFlag Flag { get; init; }        // Or in three parts: a flag, its headline and the detail.
    public string Headline { get; init; } = "";
    public string Detail { get; init; } = "";

    public static LauncherActions For(LauncherController launcher, Choices choices, bool capturingShortcut)
    {
        var (folder, catalog, mode) = (launcher.GameFolder, launcher.Catalog, choices.LaunchMode);
        var editable = !launcher.Busy;
        var idle = editable && !capturingShortcut;
        var valid = Installation.GameExists(folder);
        var pending = Installation.SessionPending(folder);
        var playLease = valid && File.Exists(Path.Combine(folder!, Installation.PlayLease));
        // Launch with Practice / Race stages the session as Launch VR does, without the headset check.
        var desktopProblem = mode == "Normal" ? null
            : Installation.VrLaunchProblem(folder, launcher.ProbePath, launcher.RendererPath, desktop: true) ?? SessionProblem(choices, catalog);
        var problem = launcher.RecoveryError ?? Installation.VrLaunchProblem(folder, launcher.ProbePath, launcher.RendererPath) ?? SessionProblem(choices, catalog);
        var textures = idle && !launcher.CockpitTextureBusy;
        var chosenEvent = idle && mode != "Normal" && catalog.Cars.Count > 0;
        var status = StatusText(launcher, choices, valid, playLease, pending, problem);
        var (flag, headline, detail) = Signal(launcher, status, valid, playLease, problem);
        return new()
        {
            Editable = editable,
            Idle = idle,
            DrivingControls = !launcher.Supervising && !launcher.Recovering,
            LaunchDesktop = idle && valid && launcher.RecoveryError is null && !pending && desktopProblem is null,
            DesktopDescription = desktopProblem ?? (mode == "Normal" ? "Start the unmodified game on the desktop." : $"Start the {mode} session on the desktop."),
            LaunchVr = idle && problem is null,
            VrDescription = problem ?? "Start GRID Autosport in VR.",
            Save = idle && choices != launcher.Saved,
            Recover = idle && playLease,
            ChooseGame = idle && !valid,
            SessionRunning = launcher.Supervising,
            EndSession = launcher.Supervising && !launcher.Ending,
            CheckHeadset = idle && File.Exists(launcher.ProbePath),
            Event = chosenEvent,
            TimeOfDay = chosenEvent && catalog.HasNight(choices.Track),
            Camera = idle && mode != "Normal",
            Opponents = chosenEvent && mode == "Race",
            Seat = editable && catalog.Cars.Count > 0,
            InstallCockpitTextures = textures && !launcher.CockpitTexturesInstalled,
            RemoveCockpitTextures = textures && launcher.CockpitTexturesInstalled,
            ChangeProfile = idle && !pending,
            SwitchLauncher = textures,
            SessionSummary = Summary(choices, catalog),
            Status = status,
            Flag = flag, Headline = headline, Detail = detail,
        };
    }

    // Why Launch VR cannot start the chosen Practice / Race event, if it cannot.
    internal static string? SessionProblem(Choices choices, ContentCatalog catalog)
    {
        if (choices.LaunchMode == "Normal") return null;
        if (catalog.Cars.Count == 0 || catalog.Tracks.Count == 0) return "No installed cars or tracks were found for Practice or Race.";
        if (!catalog.Cars.Any(c => c.Id == choices.Car)) return $"Choose a car: {choices.Car} is not installed.";
        if (!catalog.Tracks.Any(t => t.Id == choices.Track)) return $"Choose a track: {choices.Track} is not installed.";
        return null;
    }

    private static string Summary(Choices choices, ContentCatalog catalog)
    {
        var summary = RaceSession.Summary(choices, catalog);
        if (choices is not { LaunchMode: "Race", OpponentCars: "class" } || catalog.Cars.FirstOrDefault(c => c.Id == choices.Car) is not { } car) return summary;
        var shared = car.Class != "Other" && catalog.Cars.Any(other => other.Id != car.Id && other.Class == car.Class);
        return summary + $" Discipline: {car.Class}{(shared ? "" : "; no other installed car shares it, so opponents use your car")}.";
    }

    private static string StatusText(LauncherController launcher, Choices choices, bool valid, bool playLease, bool pending, string? problem)
    {
        if (launcher.Supervising)
        {
            if (launcher.LaunchStatus is { Stage: not VrLaunchStatus.Running } starting) return starting.Message;
            if (launcher.DesktopSession)
                return $"{choices.LaunchMode} in progress on the desktop. Pause in the game to restart or quit, or choose End session; the launcher then restores the original game files.";
            return (launcher.LaunchStatus is null ? "" : "VR active · " + (choices.Runtime == OpenXrRuntimes.Default ? OpenXrRuntimes.DefaultLabel : choices.Runtime) + ". ") +
                (choices.LaunchMode == "Normal"
                    ? "VR session in progress. Quit the game normally, or choose End session; the launcher then restores the original game files."
                    : $"{choices.LaunchMode} in progress. Pause in the game to restart or quit, or choose End session; the launcher then restores the original game files.");
        }
        if (launcher.RecoveryError is not null) return "Restore original files needs attention: " + launcher.RecoveryError;
        if (playLease) return "A VR session is active or was interrupted. After the game exits, choose Restore original files.";
        if (pending) return "A VR benchmark session is pending. Restore it with bridge/run.py --restore before launching.";
        if (!valid) return launcher.GameFolder is null ? "Choose your GRID Autosport folder in Settings → Paths and runtime." : Installation.FolderProblem(launcher.GameFolder);
        if (problem is not null) return problem;
        return Installation.UntestedNotice(launcher.GameFolder) is { } untested ? untested + " " + Connect : "Ready. " + Connect;
    }
    private const string Connect = "Connect your headset, then choose Launch VR.";

    private static (LauncherFlag Flag, string Headline, string Detail) Signal(LauncherController launcher, string status, bool valid, bool playLease, string? problem)
    {
        if (launcher.Supervising)
        {
            if (launcher.Ending) return (LauncherFlag.Green, "Ending the session", status);
            if (launcher.LaunchStatus is { Stage: VrLaunchStatus.Running }) return (LauncherFlag.Green, launcher.DesktopSession ? "The game is running" : "VR is running", status);
            return (LauncherFlag.Green, "Launching", launcher.LaunchStatus?.Message ?? (launcher.DesktopSession ? "Preparing the game files…" : "Checking the headset…"));
        }
        if (launcher.Recovering) return (LauncherFlag.Yellow, "Restoring the original files", "The launcher checks and restores each file it changed.");
        if (launcher.CheckingHeadset) return (LauncherFlag.Green, "Checking the headset", "Wait for the OpenXR check to finish.");
        if (launcher.RecoveryError is not null || playLease) return (LauncherFlag.Yellow, "Original files need restoring", status);
        if (!valid) return (LauncherFlag.Yellow, "Choose your game folder", status);
        if (problem is not null) return (LauncherFlag.Yellow, "Cannot launch VR yet", problem);
        return launcher.Outcome switch
        {
            LaunchOutcome.Finished => (LauncherFlag.Chequered, "Session finished", "The original game files are restored."),
            LaunchOutcome.Failed => (LauncherFlag.Red, launcher.LaunchStage == VrLaunchStatus.Running ? "The session ended with an error" : "The launch failed", "The original game files are restored."),
            _ => (LauncherFlag.Green, "Ready", status.StartsWith("Ready. ", StringComparison.Ordinal) ? Connect : status),
        };
    }
}
