using System.Text.Json;
using System.Text.Json.Nodes;

namespace GRIDAutosportVR;

// Launcher choices saved by Save settings or a launch. Unknown keys are kept, so tools such as
// bridge/run.py can read hudFollowView from the same settings.json.
// RecenterKey is a Windows virtual-key code (121 = F10, as GRID2VR); RecenterModifiers: 1 Ctrl, 2 Alt, 4 Shift.
// FlatKey / FlatModifiers: the flat screen toggle the same way (117 = F6; 0 for no key), FlatDevice its button.
// LaunchMode Normal opens the game's menus; Practice and Race start the chosen car and track (RaceSession).
internal sealed record Choices(bool HudFollowView = false, bool ModernInterface = true, int VrRenderScale = 100,
    int RecenterKey = 121, int RecenterModifiers = 0, bool KeepHorizonLevel = true,
    string LaunchMode = "Normal", string Car = RaceSession.DefaultCar, string Track = RaceSession.DefaultTrack,
    int Laps = 3, int Opponents = 7, string OpponentCars = "same", bool VrCockpit = true,
    bool HudShow = true, bool HudDial = true, bool HudMinimap = true, bool HudCounters = true, bool HudPositions = true,
    decimal HudDistance = 1m, decimal ScreenDistance = 1.5m, bool Intro3D = false, DrivingBinding? RecenterDevice = null,
    bool NewCockpitTextures = false, string SeatKeys = GRIDAutosportVR.SeatKeys.Default, string Runtime = OpenXrRuntimes.Default,
    bool SkipIntro = false, bool ForceFeedbackOverride = false, int ForceFeedbackStrength = 100, int ForceFeedbackWeight = 100,
    int ForceFeedbackVibration = 100, string GraphicsQuality = "", string VrMsaa = GraphicsCatalog.GameSettings,
    bool DiagnosticLogging = false, bool PerformanceDisplay = false, bool ClassicColor = false,
    string TextureFiltering = TextureFilters.Sharp, string CockpitLight = CockpitLights.Always, string TimeOfDay = "day",
    bool LauncherDifficulty = false, string Transmission = "automatic", bool Abs = true, bool TractionControl = true,
    bool StabilityControl = false, bool CorneringAssist = false, bool SteeringAssist = false, bool FullDamage = true,
    int AiDifficulty = 2, int Flashbacks = 5,
    bool DesktopVSync = true, string DesktopMsaa = GraphicsCatalog.GameSettings, string DesktopDisplay = GraphicsCatalog.GameSettings,
    int HudSize = 100, int HudRight = 0, int HudUp = 0, int VrFieldOfView = 100, string VrFieldOfViewCrop = FieldOfView.All,
    string PanelPad = GRIDAutosportVR.PanelPad.Default, string PanelWheel = "",
    int FlatKey = FlatScreen.DefaultKey, int FlatModifiers = 0, DrivingBinding? FlatDevice = null,
    string CockpitWheel = CockpitWheels.Game, int WheelRotation = CockpitWheels.DefaultRotation, bool RemoveSteeringCorrections = true,
    int RumbleStrength = Choices.DefaultRumble, int EngineRumble = Choices.DefaultEngineRumble, int BrakeRumble = Choices.DefaultBrakeRumble)
{
    // Graphics -> VR rendering -> Field of view and Crop (FieldOfView): percent of the width and height each eye keeps.
    internal int FieldOfViewX => VrFieldOfViewCrop == FieldOfView.Vertical ? 100 : VrFieldOfView;
    internal int FieldOfViewY => VrFieldOfView;

    // Graphics -> VR HUD: the seated HUD's placement (HudPlacementFile.cs), with HudDistance.
    internal HudPlacement Hud => new(HudDistance, HudSize, HudRight, HudUp);
    internal Choices WithHud(HudPlacement hud) => this with { HudDistance = hud.Distance, HudSize = hud.Size, HudRight = hud.Right, HudUp = hud.Up };

    // Launcher force feedback (bridge/force_feedback.cpp): strength 0-100, wheel weight 1-100 and vibration 0-100 percent.
    internal const int FfbMinimumWeight = 1;
    internal bool ValidForceFeedback => ForceFeedbackStrength is >= 0 and <= 100 && ForceFeedbackWeight is >= FfbMinimumWeight and <= 100 &&
        ForceFeedbackVibration is >= 0 and <= 100;
    // The bridge's -gasvrffb argument, or null when the game's own force is used unchanged.
    internal string? ForceFeedbackArgument => ForceFeedbackOverride && ValidForceFeedback &&
        (ForceFeedbackStrength, ForceFeedbackWeight, ForceFeedbackVibration) != (100, 100, 100)
        ? $"-gasvrffb={ForceFeedbackStrength},{ForceFeedbackWeight},{ForceFeedbackVibration}" : null;

    // Controls -> Driving -> Controller rumble (bridge/game_device.cpp, -gasvrrumble): 100 is the game's
    // own rumble on an Xbox controller; above it weak rumble (kerbs, surfaces, scrapes) is about that
    // many times stronger and strong rumble eases towards full. Two players found the game's own too weak.
    internal const int MinRumble = 100, MaxRumble = 400, DefaultRumble = 300, RumbleStep = 10;
    internal static bool ValidRumble(int percent) => percent is >= MinRumble and <= MaxRumble && percent % RumbleStep == 0;
    internal string? RumbleArgument => ValidRumble(RumbleStrength) && RumbleStrength != MinRumble ? $"-gasvrrumble={RumbleStrength}" : null;
    // Controls -> Driving -> Engine and Braking rumble (bridge/rumble.cpp, -gasvrrumblefx): 0-100 percent,
    // made by the bridge from the game's motion telemetry, which the game has no rumble for.
    internal const int DefaultEngineRumble = 40, DefaultBrakeRumble = 60, EffectStep = 5;
    internal static bool ValidEffect(int percent) => percent is >= 0 and <= 100 && percent % EffectStep == 0;
    internal bool RumbleEffects => ValidEffect(EngineRumble) && ValidEffect(BrakeRumble) && (EngineRumble > 0 || BrakeRumble > 0);

    // The bridge's -gasvrhudparts mask: 1 entire HUD, 2 dial, 4 minimap, 8 counters, 16 position info.
    internal int HudParts => (HudShow ? 1 : 0) | (HudDial ? 2 : 0) | (HudMinimap ? 4 : 0) | (HudCounters ? 8 : 0) | (HudPositions ? 16 : 0);
}

// Graphics -> VR rendering -> Cockpit light (bridge/cockpit_light.cpp, -gasvrnightcockpit): the game's
// helmet-camera cut that draws the car interior black where little light reaches it, eased.
internal static class CockpitLights
{
    public const string Off = "off", Night = "night", Always = "day-and-night";
    public static readonly string[] Ids = [Off, Night, Always];
    public static readonly (string Id, string Label)[] Labels = [(Off, "Off"), (Night, "At night"), (Always, "Always")];
    public static string? Argument(string id) => id switch { Night => "-gasvrnightcockpit=1", Always => "-gasvrnightcockpit=2", _ => null };
}

// Controls -> Driving -> Cockpit steering wheel (bridge/wheel_rotation.cpp): the game turns the cockpit
// wheel about 90 degrees each way at full lock, whatever the real wheel's rotation. Both other modes
// pass the real wheel's rotation lock to lock (-gasvrwheelrotation). Hide driver hides the driver in
// the cockpit view (-gasvrwheeldriver=hide) and turns the wheel as far as the real one; Follow keeps
// the driver and turns the wheel degree for degree up to the game's full lock, where it stays.
// Remove artificial corrections (-gasvrsteeringcorrections=off) drives the wheel's animation from the
// steering input alone: the game swaps in the car's own steer and adds up to half lock more as the car
// moves, which shakes the wheel and the driver's hands. On by default. Both game builds (Steam AVX and 2014); VR
// launches only.
internal static class CockpitWheels
{
    public const string Game = "game", HideDriver = "hide-driver", Follow = "follow";
    public const int MinRotation = 180, MaxRotation = 2520, DefaultRotation = 900;
    public static readonly string[] Ids = [Game, HideDriver, Follow];
    public static readonly (string Id, string Label)[] Labels = [(Game, "Default (game)"), (HideDriver, "Hide driver"), (Follow, "Follow")];
    public static bool ValidRotation(int degrees) => degrees is >= MinRotation and <= MaxRotation;
    public static string[] Arguments(Choices choices) => [.. choices.CockpitWheel switch
    {
        HideDriver => ["-gasvrwheelrotation=" + choices.WheelRotation, "-gasvrwheeldriver=hide"],
        Follow => ["-gasvrwheelrotation=" + choices.WheelRotation],
        _ => Array.Empty<string>(),
    }, .. choices.RemoveSteeringCorrections ? ["-gasvrsteeringcorrections=off"] : Array.Empty<string>()];
}

// Graphics -> VR rendering -> Texture filtering (bridge/texture_filtering.cpp, -gasvrtexturefilter).
internal static class TextureFilters
{
    public const string Game = "game", Sharp = "16x", Steady = "16x-steady";
    public static readonly string[] Ids = [Game, Sharp, Steady];
    public static readonly (string Id, string Label)[] Labels =
        [(Game, "Game (mostly 4x anisotropic)"), (Sharp, "16x anisotropic"), (Steady, "16x and steadier distance")];
    // The bridge's argument, or null for the game's own filtering.
    public static string? Argument(string id) => id switch { Sharp => "-gasvrtexturefilter=1", Steady => "-gasvrtexturefilter=2", _ => null };
}

// Graphics -> VR rendering -> Field of view and Crop, as GRID2VR: each eye keeps the middle of its view
// (bridge -gasvrfov=X,Y), and the launcher renders a proportionally smaller eye (HeadsetResolution).
// All edges trims width and height alike; Top and bottom (helmet) keeps the full width.
internal static class FieldOfView
{
    public const int Minimum = 10, SuggestedMinimum = 50;
    public const string All = "all", Vertical = "vertical";
    public static readonly string[] Crops = [All, Vertical];
    public static readonly (string Id, string Label)[] Labels = [(All, "All edges (default)"), (Vertical, "Top and bottom (helmet)")];
    public static bool Valid(int percent, string crop) => percent is >= Minimum and <= 100 && Crops.Contains(crop);
    // The bridge's argument for the field of view a launch uses, or null for the full view.
    public static string? Argument(int x, int y) => x < 100 || y < 100 ? $"-gasvrfov={x},{y}" : null;
}

internal static class LauncherSettings
{
    private static string? dataOverride;
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // %LOCALAPPDATA%\GRIDAutosportVR, shared with the bridge's session folders.
    public static string DataDirectory
    {
        get
        {
            if (dataOverride is not null) return dataOverride;
            var userData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (string.IsNullOrWhiteSpace(userData)) userData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(userData, "GRIDAutosportVR");
        }
    }
    // Self-tests point every file at a temporary folder.
    internal static void UseDataDirectory(string? folder) => dataOverride = folder;

    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");
    public static string WindowPath => Path.Combine(DataDirectory, "launcher-window.json");
    public static bool HasSavedSettings => File.Exists(SettingsPath);

    private static JsonObject ReadDocument(string fileName)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(fileName)) as JsonObject ?? throw new JsonException("Expected a JSON object in " + fileName);
        }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
    }

    private static bool ReadFlag(JsonObject document, string key, bool fallback, string fileName)
    {
        if (!document.TryGetPropertyValue(key, out var node)) return fallback;
        if (node is JsonValue value && value.TryGetValue(out bool flag)) return flag;
        throw new JsonException(key + " must be true or false in " + fileName);
    }

    private static int ReadScale(JsonObject document, string key, int fallback, string fileName)
    {
        if (!document.TryGetPropertyValue(key, out var node)) return fallback;
        if (node is JsonValue value && value.TryGetValue(out int scale) && scale is >= RenderScaleSlider.MinimumScale and <= RenderScaleSlider.MaximumScale) return scale;
        throw new JsonException($"{key} must be a whole number from {RenderScaleSlider.MinimumScale} to {RenderScaleSlider.MaximumScale} in {fileName}");
    }

    private static (int Key, int Modifiers) ReadShortcut(JsonObject document, string fileName)
    {
        int Read(string key, int fallback)
        {
            if (!document.TryGetPropertyValue(key, out var node)) return fallback;
            if (node is JsonValue value && value.TryGetValue(out int number)) return number;
            throw new JsonException(key + " must be a whole number in " + fileName);
        }
        var shortcut = (Read("recenterKey", 121), Read("recenterModifiers", 0));
        if (!RecenterShortcut.Valid(shortcut.Item1, shortcut.Item2)) throw new JsonException("recenterKey/recenterModifiers is not an allowed recenter shortcut in " + fileName);
        return shortcut;
    }

    // Controls -> VR -> Flat screen: absent keys keep F6, unless F6 is already the recenter shortcut.
    private static (int Key, int Modifiers) ReadFlatShortcut(JsonObject document, (int Key, int Modifiers) recenter, string fileName)
    {
        int Read(string key, int fallback)
        {
            if (!document.TryGetPropertyValue(key, out var node)) return fallback;
            if (node is JsonValue value && value.TryGetValue(out int number)) return number;
            throw new JsonException(key + " must be a whole number in " + fileName);
        }
        var fallback = recenter == (FlatScreen.DefaultKey, 0) ? 0 : FlatScreen.DefaultKey;
        var shortcut = (Read("flatScreenKey", fallback), Read("flatScreenModifiers", 0));
        if (!FlatScreen.Valid(shortcut.Item1, shortcut.Item2, recenter.Key, recenter.Modifiers))
            throw new JsonException("flatScreenKey/flatScreenModifiers is not an allowed flat screen shortcut, or is the recenter shortcut, in " + fileName);
        return shortcut;
    }

    private static string ReadText(JsonObject document, string key, string fallback, Func<string, bool> valid, string fileName)
    {
        if (!document.TryGetPropertyValue(key, out var node)) return fallback;
        if (node is JsonValue value && value.TryGetValue(out string? text) && valid(text)) return text;
        throw new JsonException(key + " has an unsupported value in " + fileName);
    }

    // cockpitLight; settings from 0.2.8 and earlier have the nightCockpitLight flag: on (their default)
    // becomes Always, the new default, and off stays off.
    private static string ReadCockpitLight(JsonObject document, string fileName) => document.ContainsKey("cockpitLight")
        ? ReadText(document, "cockpitLight", CockpitLights.Always, CockpitLights.Ids.Contains, fileName)
        : ReadFlag(document, "nightCockpitLight", true, fileName) ? CockpitLights.Always : CockpitLights.Off;

    private static int ReadCount(JsonObject document, string key, int fallback, int maximum, string fileName)
    {
        if (!document.TryGetPropertyValue(key, out var node)) return fallback;
        if (node is JsonValue value && value.TryGetValue(out int number) && number >= 1 && number <= maximum) return number;
        throw new JsonException($"{key} must be a whole number from 1 to {maximum} in {fileName}");
    }

    private static int ReadNumber(JsonObject document, string key, int fallback, int maximum, string fileName)
    {
        if (!document.TryGetPropertyValue(key, out var node)) return fallback;
        if (node is JsonValue value && value.TryGetValue(out int number) && number >= 0 && number <= maximum) return number;
        throw new JsonException($"{key} must be a whole number from 0 to {maximum} in {fileName}");
    }

    private static int ReadRumble(JsonObject document, string fileName)
    {
        if (!document.TryGetPropertyValue("rumbleStrength", out var node)) return Choices.DefaultRumble;
        if (node is JsonValue value && value.TryGetValue(out int percent) && Choices.ValidRumble(percent)) return percent;
        throw new JsonException($"rumbleStrength must be {Choices.MinRumble}-{Choices.MaxRumble} in steps of {Choices.RumbleStep} in {fileName}");
    }

    private static int ReadEffect(JsonObject document, string key, int fallback, string fileName)
    {
        if (!document.TryGetPropertyValue(key, out var node)) return fallback;
        if (node is JsonValue value && value.TryGetValue(out int percent) && Choices.ValidEffect(percent)) return percent;
        throw new JsonException($"{key} must be 0-100 in steps of {Choices.EffectStep} in {fileName}");
    }

    private static int ReadPercent(JsonObject document, string key, int minimum, string fileName)
    {
        if (!document.TryGetPropertyValue(key, out var node)) return 100;
        if (node is JsonValue value && value.TryGetValue(out int percent) && percent >= minimum && percent <= 100) return percent;
        throw new JsonException($"{key} must be a whole number from {minimum} to 100 in {fileName}");
    }

    private static decimal ReadDistance(JsonObject document, string key, decimal fallback, decimal minimum, decimal maximum, string fileName)
    {
        if (!document.TryGetPropertyValue(key, out var node)) return fallback;
        var steps = minimum == DistanceSlider.HudMinimum ? DistanceSlider.HudSteps : DistanceSlider.ScreenSteps;
        if (node is JsonValue value && value.TryGetValue(out decimal metres) && DistanceSlider.Valid(metres, minimum, maximum, steps)) return metres;
        throw new JsonException($"{key} must be {minimum:0.##}–{maximum:0.#} metres in {(steps == DistanceSlider.HudSteps ? "0.05" : "0.5")} m steps in {fileName}");
    }

    private static int ReadRange(JsonObject document, string key, int fallback, int minimum, int maximum, string fileName)
    {
        if (!document.TryGetPropertyValue(key, out var node)) return fallback;
        if (node is JsonValue value && value.TryGetValue(out int number) && number >= minimum && number <= maximum) return number;
        throw new JsonException($"{key} must be a whole number from {minimum} to {maximum} in {fileName}");
    }

    // A controller or wheel button that recenters too, or switches the flat screen (DeviceRecenter); absent or null for none.
    private static DrivingBinding? ReadDeviceButton(JsonObject document, string key, string action, string fileName)
    {
        if (!document.TryGetPropertyValue(key, out var node) || node is null) return null;
        if (node is not JsonObject) throw new JsonException(key + " must be an object in " + fileName);
        try { return DeviceRecenter.FromJson(node.ToJsonString(), action, key); }
        catch (JsonException error) { throw new JsonException(error.Message + " in " + fileName, error); }
    }

    // Graphics → Graphics preset: {"Shadows": "ultra", …} for every quality category; absent for Game settings.
    private static string ReadQuality(JsonObject document, string fileName)
    {
        if (!document.TryGetPropertyValue("graphicsQuality", out var node) || node is null) return "";
        try
        {
            if (node is not JsonObject values) throw new ArgumentException("not an object");
            return GraphicsCatalog.Encode(values.ToDictionary(p => p.Key, p => p.Value is JsonValue v && v.TryGetValue(out string? text) ? text : ""));
        }
        catch (ArgumentException) { throw new JsonException("graphicsQuality must list a supported choice for every graphics setting in " + fileName); }
    }

    internal static bool ValidCar(string text) => System.Text.RegularExpressions.Regex.IsMatch(text, @"\A[a-z0-9_]{1,32}\z");
    internal static bool ValidTrack(string text) => System.Text.RegularExpressions.Regex.IsMatch(text, @"\A(circuits|cities)/[a-z0-9_]{1,40}/route_\d{1,2}\z");

    // The launcher's own settings (no file name) take the HUD placement from hud-placement.txt when it
    // has one: the in-game seat panel saves there.
    public static Choices Load(string? fileName = null)
    {
        var choices = Read(fileName ?? SettingsPath);
        return fileName is null && HudPlacementFile.Read() is { } hud ? choices.WithHud(hud) : choices;
    }

    private static Choices Read(string fileName)
    {
        var document = ReadDocument(fileName);
        // Settings saved before the Modern interface existed keep the look their users chose.
        var modernFallback = !File.Exists(fileName);
        var (key, modifiers) = ReadShortcut(document, fileName);
        var flat = ReadFlatShortcut(document, (key, modifiers), fileName);
        return new Choices(ReadFlag(document, "hudFollowView", false, fileName), ReadFlag(document, "modernInterface", modernFallback, fileName),
            ReadScale(document, "vrRenderScale", 100, fileName), key, modifiers, ReadFlag(document, "keepHorizonLevel", true, fileName),
            ReadText(document, "launchMode", "Normal", RaceSession.Modes.Contains, fileName),
            ReadText(document, "car", RaceSession.DefaultCar, ValidCar, fileName),
            ReadText(document, "track", RaceSession.DefaultTrack, ValidTrack, fileName),
            ReadCount(document, "laps", 3, RaceSession.MaxLaps, fileName),
            ReadCount(document, "opponents", 7, RaceSession.MaxOpponents, fileName),
            ReadText(document, "opponentCars", "same", RaceSession.OpponentChoices.Contains, fileName),
            ReadFlag(document, "vrCockpit", true, fileName),
            ReadFlag(document, "hudShow", true, fileName), ReadFlag(document, "hudDial", true, fileName),
            ReadFlag(document, "hudMinimap", true, fileName), ReadFlag(document, "hudCounters", true, fileName),
            ReadFlag(document, "hudPositions", true, fileName),
            ReadDistance(document, "hudDistance", 1m, DistanceSlider.HudMinimum, DistanceSlider.HudMaximum, fileName),
            ReadDistance(document, "screenDistance", 1.5m, DistanceSlider.ScreenMinimum, DistanceSlider.ScreenMaximum, fileName),
            ReadFlag(document, "intro3d", false, fileName), ReadDeviceButton(document, "recenterDevice", "Recenter", fileName),
            ReadFlag(document, "newCockpitTextures", false, fileName),
            SeatKeys.Format(SeatKeys.Parse(ReadText(document, "seatKeys", SeatKeys.Default, value => SeatKeys.TryParse(value, out _), fileName))),
            ReadText(document, "openXrRuntime", OpenXrRuntimes.Default, OpenXrRuntimes.Valid, fileName),
            ReadFlag(document, "skipIntro", false, fileName),
            ReadFlag(document, "forceFeedbackOverride", false, fileName),
            ReadPercent(document, "forceFeedbackStrength", 0, fileName),
            ReadPercent(document, "forceFeedbackWeight", Choices.FfbMinimumWeight, fileName),
            ReadPercent(document, "forceFeedbackVibration", 0, fileName),
            ReadQuality(document, fileName),
            ReadText(document, "vrMsaa", GraphicsCatalog.GameSettings, GraphicsCatalog.ValidMsaa, fileName),
            ReadFlag(document, "diagnosticLogging", false, fileName), ReadFlag(document, "performanceDisplay", false, fileName),
            ReadFlag(document, "classicColor", false, fileName),
            ReadText(document, "textureFiltering", TextureFilters.Sharp, TextureFilters.Ids.Contains, fileName),
            ReadCockpitLight(document, fileName),
            ReadText(document, "timeOfDay", "day", RaceSession.Times.Contains, fileName),
            ReadFlag(document, "launcherDifficulty", false, fileName),
            ReadText(document, "transmission", "automatic", Difficulty.ValidTransmission, fileName),
            ReadFlag(document, "abs", true, fileName), ReadFlag(document, "tractionControl", true, fileName),
            ReadFlag(document, "stabilityControl", false, fileName), ReadFlag(document, "corneringAssist", false, fileName),
            ReadFlag(document, "steeringAssist", false, fileName), ReadFlag(document, "fullDamage", true, fileName),
            ReadNumber(document, "aiDifficulty", 2, Difficulty.MaxAi, fileName),
            ReadNumber(document, "flashbacks", 5, Difficulty.MaxFlashbacks, fileName),
            ReadFlag(document, "desktopVSync", true, fileName),
            ReadText(document, "desktopMsaa", GraphicsCatalog.GameSettings, GraphicsCatalog.ValidMsaa, fileName),
            ReadText(document, "desktopDisplay", GraphicsCatalog.GameSettings, GraphicsCatalog.ValidDisplay, fileName),
            ReadRange(document, "hudSize", 100, HudPlacement.MinSize, HudPlacement.MaxSize, fileName),
            ReadRange(document, "hudRight", 0, -HudPlacement.MaxRight, HudPlacement.MaxRight, fileName),
            ReadRange(document, "hudUp", 0, HudPlacement.MinUp, HudPlacement.MaxUp, fileName),
            ReadRange(document, "vrFieldOfView", 100, FieldOfView.Minimum, 100, fileName),
            ReadText(document, "vrFieldOfViewCrop", FieldOfView.All, FieldOfView.Crops.Contains, fileName),
            ReadText(document, "panelPad", PanelPad.Default, value => PanelPad.TryParse(value, out _), fileName),
            ReadPanelWheel(document, fileName), flat.Key, flat.Modifiers,
            ReadDeviceButton(document, "flatScreenDevice", FlatScreen.Action, fileName),
            ReadText(document, "cockpitWheel", CockpitWheels.Game, CockpitWheels.Ids.Contains, fileName),
            ReadRange(document, "wheelRotation", CockpitWheels.DefaultRotation, CockpitWheels.MinRotation, CockpitWheels.MaxRotation, fileName),
            ReadFlag(document, "removeSteeringCorrections", true, fileName),
            ReadRumble(document, fileName),
            ReadEffect(document, "engineRumble", Choices.DefaultEngineRumble, fileName),
            ReadEffect(document, "brakeRumble", Choices.DefaultBrakeRumble, fileName));
    }

    // panelWheel: an array of one wheel binding (or null) per seat panel action; absent or null for none.
    private static string ReadPanelWheel(JsonObject document, string fileName)
    {
        if (!document.TryGetPropertyValue("panelWheel", out var node) || node is null) return "";
        try { return PanelWheel.Format(PanelWheel.Parse(node.ToJsonString())); }
        catch (Exception error) when (error is JsonException or IOException) { throw new JsonException("panelWheel is not usable in " + fileName + ": " + error.Message); }
    }

    public static void Save(Choices choices, string? fileName = null)
    {
        var own = fileName is null;
        fileName ??= SettingsPath;
        var document = ReadDocument(fileName);
        document["hudFollowView"] = choices.HudFollowView;
        document["modernInterface"] = choices.ModernInterface;
        document["vrRenderScale"] = choices.VrRenderScale;
        if (!FieldOfView.Valid(choices.VrFieldOfView, choices.VrFieldOfViewCrop)) throw new ArgumentException("Unsupported VR field of view.");
        document["vrFieldOfView"] = choices.VrFieldOfView;
        document["vrFieldOfViewCrop"] = choices.VrFieldOfViewCrop;
        document["recenterKey"] = choices.RecenterKey;
        document["recenterModifiers"] = choices.RecenterModifiers;
        document["keepHorizonLevel"] = choices.KeepHorizonLevel;
        if (!FlatScreen.Valid(choices.FlatKey, choices.FlatModifiers, choices.RecenterKey, choices.RecenterModifiers)) throw new ArgumentException("Unsupported flat screen shortcut.");
        document["flatScreenKey"] = choices.FlatKey;
        document["flatScreenModifiers"] = choices.FlatModifiers;
        if (!RaceSession.Modes.Contains(choices.LaunchMode) || !ValidCar(choices.Car) || !ValidTrack(choices.Track) ||
            choices.Laps is < 1 or > RaceSession.MaxLaps || choices.Opponents is < 1 or > RaceSession.MaxOpponents ||
            !RaceSession.OpponentChoices.Contains(choices.OpponentCars) || !RaceSession.Times.Contains(choices.TimeOfDay)) throw new ArgumentException("Unsupported session choice.");
        document["launchMode"] = choices.LaunchMode;
        document["car"] = choices.Car;
        document["track"] = choices.Track;
        document["laps"] = choices.Laps;
        document["opponents"] = choices.Opponents;
        document["opponentCars"] = choices.OpponentCars;
        document["timeOfDay"] = choices.TimeOfDay;
        if (!Difficulty.Valid(choices)) throw new ArgumentException("Unsupported difficulty choice.");
        document["launcherDifficulty"] = choices.LauncherDifficulty;
        document["transmission"] = choices.Transmission;
        document["abs"] = choices.Abs;
        document["tractionControl"] = choices.TractionControl;
        document["stabilityControl"] = choices.StabilityControl;
        document["corneringAssist"] = choices.CorneringAssist;
        document["steeringAssist"] = choices.SteeringAssist;
        document["fullDamage"] = choices.FullDamage;
        document["aiDifficulty"] = choices.AiDifficulty;
        document["flashbacks"] = choices.Flashbacks;
        document["vrCockpit"] = choices.VrCockpit;
        if (!choices.Hud.Valid) throw new ArgumentException("Unsupported HUD placement.");
        document["hudShow"] = choices.HudShow;
        document["hudDial"] = choices.HudDial;
        document["hudMinimap"] = choices.HudMinimap;
        document["hudCounters"] = choices.HudCounters;
        document["hudPositions"] = choices.HudPositions;
        document["hudDistance"] = choices.HudDistance;
        document["hudSize"] = choices.HudSize;
        document["hudRight"] = choices.HudRight;
        document["hudUp"] = choices.HudUp;
        if (!DistanceSlider.ValidScreen(choices.ScreenDistance)) throw new ArgumentException("Unsupported screen distance.");
        document["screenDistance"] = choices.ScreenDistance;
        document["intro3d"] = choices.Intro3D;
        document["newCockpitTextures"] = choices.NewCockpitTextures;
        if (!SeatKeys.TryParse(choices.SeatKeys, out _)) throw new ArgumentException("Unsupported seat keys.");
        document["seatKeys"] = choices.SeatKeys;
        if (!PanelPad.TryParse(choices.PanelPad, out _)) throw new ArgumentException("Unsupported seat panel controller buttons.");
        document["panelPad"] = choices.PanelPad;
        try { PanelWheel.Parse(choices.PanelWheel); }
        catch (Exception error) when (error is JsonException or IOException) { throw new ArgumentException("Unsupported seat panel wheel buttons.", error); }
        if (choices.PanelWheel.Length == 0) document.Remove("panelWheel");
        else document["panelWheel"] = JsonNode.Parse(choices.PanelWheel);
        if (!OpenXrRuntimes.Valid(choices.Runtime)) throw new ArgumentException("Unsupported VR runtime.");
        document["openXrRuntime"] = choices.Runtime;
        document["skipIntro"] = choices.SkipIntro;
        if (!choices.ValidForceFeedback) throw new ArgumentException("Unsupported force feedback setting.");
        document["forceFeedbackOverride"] = choices.ForceFeedbackOverride;
        document["forceFeedbackStrength"] = choices.ForceFeedbackStrength;
        document["forceFeedbackWeight"] = choices.ForceFeedbackWeight;
        document["forceFeedbackVibration"] = choices.ForceFeedbackVibration;
        if (!GraphicsCatalog.ValidQuality(choices.GraphicsQuality) || !GraphicsCatalog.ValidMsaa(choices.VrMsaa)) throw new ArgumentException("Unsupported graphics setting.");
        if (choices.GraphicsQuality.Length == 0) document.Remove("graphicsQuality");
        else document["graphicsQuality"] = new JsonObject(GraphicsCatalog.Decode(choices.GraphicsQuality)!.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Value)));
        document["vrMsaa"] = choices.VrMsaa;
        document["diagnosticLogging"] = choices.DiagnosticLogging;
        document["performanceDisplay"] = choices.PerformanceDisplay;
        document["classicColor"] = choices.ClassicColor;
        if (!TextureFilters.Ids.Contains(choices.TextureFiltering)) throw new ArgumentException("Unsupported texture filtering.");
        document["textureFiltering"] = choices.TextureFiltering;
        if (!CockpitLights.Ids.Contains(choices.CockpitLight)) throw new ArgumentException("Unsupported cockpit light.");
        document["cockpitLight"] = choices.CockpitLight;
        document["nightCockpitLight"] = choices.CockpitLight != CockpitLights.Off; // read by 0.2.8 and earlier
        if (!CockpitWheels.Ids.Contains(choices.CockpitWheel) || !CockpitWheels.ValidRotation(choices.WheelRotation))
            throw new ArgumentException("Unsupported cockpit steering wheel setting.");
        document["cockpitWheel"] = choices.CockpitWheel;
        document["wheelRotation"] = choices.WheelRotation;
        document["removeSteeringCorrections"] = choices.RemoveSteeringCorrections;
        if (!Choices.ValidRumble(choices.RumbleStrength)) throw new ArgumentException("Unsupported controller rumble strength.");
        document["rumbleStrength"] = choices.RumbleStrength;
        if (!Choices.ValidEffect(choices.EngineRumble) || !Choices.ValidEffect(choices.BrakeRumble)) throw new ArgumentException("Unsupported engine or braking rumble.");
        document["engineRumble"] = choices.EngineRumble;
        document["brakeRumble"] = choices.BrakeRumble;
        if (!GraphicsCatalog.ValidMsaa(choices.DesktopMsaa) || !GraphicsCatalog.ValidDisplay(choices.DesktopDisplay)) throw new ArgumentException("Unsupported desktop graphics setting.");
        document["desktopVSync"] = choices.DesktopVSync;
        document["desktopMsaa"] = choices.DesktopMsaa;
        document["desktopDisplay"] = choices.DesktopDisplay;
        if (choices.RecenterDevice is null) document.Remove("recenterDevice");
        else document["recenterDevice"] = JsonNode.Parse(DeviceRecenter.ToJson(choices.RecenterDevice));
        if (choices.FlatDevice is null) document.Remove("flatScreenDevice");
        else document["flatScreenDevice"] = JsonNode.Parse(DeviceRecenter.ToJson(choices.FlatDevice, FlatScreen.Action));
        WriteAtomically(fileName, document.ToJsonString(Indented) + Environment.NewLine);
        if (own) HudPlacementFile.Write(choices.Hud);
    }

    public static LauncherWindow LoadWindow()
    {
        try
        {
            if (!File.Exists(WindowPath) || new FileInfo(WindowPath).Length > 4096) return new();
            var value = JsonSerializer.Deserialize<LauncherWindow>(File.ReadAllText(WindowPath));
            return value is { Valid: true } ? value : new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public static void SaveWindow(LauncherWindow value)
    {
        if (!value.Valid) return;
        WriteAtomically(WindowPath, JsonSerializer.Serialize(value, Indented));
    }

    internal static void WriteAtomically(string fileName, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(fileName)!);
        var temporary = fileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, text);
            File.Move(temporary, fileName, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
