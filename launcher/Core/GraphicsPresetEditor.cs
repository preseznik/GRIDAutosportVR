namespace GRIDAutosportVR;

// Graphics → Graphics preset, without its controls: choosing a preset or this PC's recommendation, the
// undo of either, and the texts. The preset is a view of three choices: quality, VR anti-aliasing and
// VR render scale.
internal sealed class GraphicsPresetEditor
{
    internal static readonly (string Id, string Label)[] Presets = [(GraphicsCatalog.GameSettings, "Game settings"), (GraphicsCatalog.Balanced, "VR Balanced"),
        (GraphicsCatalog.Potato, "Potato / Low-End"), .. GraphicsCatalog.Presets.Select(p => (p.Id, p.Label)), (GraphicsCatalog.Custom, "Custom")];

    private (string Quality, string Msaa, int Scale)? undo;
    private string? reason; // Why the recommendation just applied fits this PC.
    private GpuInfo? gpu;
    private bool gpuDetected;

    public bool CanUndo => undo is not null;
    // After a manual edit: an old whole-selection snapshot must never discard it.
    public void ForgetUndo() { undo = null; reason = null; }
    // One edit in a window: it forgets the undo when it touches what a preset sets.
    public void Edited(Choices before, Choices after) { if (Of(before) != Of(after)) ForgetUndo(); }

    private static (string Quality, string Msaa, int Scale) Of(Choices choices) => (choices.GraphicsQuality, choices.VrMsaa, choices.VrRenderScale);
    private static Choices With(Choices choices, (string Quality, string Msaa, int Scale) value) =>
        choices with { GraphicsQuality = value.Quality, VrMsaa = value.Msaa, VrRenderScale = value.Scale };

    public (Choices Choices, string Notice) Select(string id, Choices choices)
    {
        var previous = Of(choices);
        var next = GraphicsCatalog.ApplyPreset(id, choices.VrMsaa, choices.VrRenderScale);
        if (next != previous) undo = previous;
        reason = null;
        return (With(choices, next), id switch
        {
            GraphicsCatalog.GameSettings => "Game settings selected: VR uses the quality and anti-aliasing you chose in GRID Autosport. Save settings or launch to keep it.",
            GraphicsCatalog.Potato => "Potato selected: Ultra Low, VR anti-aliasing Off, 70% render scale. Save settings or launch to keep it.",
            GraphicsCatalog.Balanced => "VR Balanced selected: High quality, Medium crowd, VR anti-aliasing Off. Render scale is unchanged. Save settings or launch to keep it.",
            _ => "Graphics preset selected. Save settings or launch to keep it. Render scale and anti-aliasing are unchanged.",
        });
    }

    public (Choices Choices, string Notice) Recommend(Choices choices, HeadsetResolution? headset, VrPerformance? measured)
    {
        if (!gpuDetected) { gpu = GraphicsRecommendation.DetectGpu(); gpuDetected = true; }
        var recommendation = GraphicsRecommendation.Recommend(headset, gpu, measured, choices);
        var next = GraphicsRecommendation.Apply(choices, recommendation);
        var changed = Of(next) != Of(choices);
        if (changed) undo = Of(choices);
        reason = recommendation.Reason;
        var preset = recommendation.Preset switch { GraphicsCatalog.Potato => "Potato", GraphicsRecommendation.Keep => "your current quality", _ => "VR Balanced" };
        return (next, !changed ? "Your current graphics settings are already the recommendation."
            : $"Recommended {preset} at {next.VrRenderScale}% VR render scale. Save settings or launch to keep it, or select Undo preset.");
    }

    public (Choices Choices, string Notice)? Undo(Choices choices)
    {
        if (undo is not { } previous) return null;
        ForgetUndo();
        return (With(choices, previous), "Previous graphics restored. Save settings or launch to keep them.");
    }

    // The preset the choices match, and its explanation.
    public static string PresetId(Choices choices) => GraphicsCatalog.PresetId(choices.GraphicsQuality, choices.VrMsaa, choices.VrRenderScale);
    public static string PresetName(Choices choices) => Presets.First(preset => preset.Id == PresetId(choices)).Label;
    // For the player: why this was recommended, until the next change, or what the preset is.
    public string Explanation(Choices choices) => reason ?? Explain(PresetId(choices));
    public static string Explain(string presetId) => presetId switch
    {
        GraphicsCatalog.GameSettings => "The quality and anti-aliasing you chose in GRID Autosport. The launcher does not change them.",
        GraphicsCatalog.Potato => "Potato: Ultra Low quality · VR anti-aliasing Off · 70% VR render scale (49% of the pixels at 100%).",
        GraphicsCatalog.Balanced => "VR Balanced: High quality · Medium crowd · VR anti-aliasing Off. Recommend for this PC also picks a VR render scale.",
        GraphicsCatalog.Custom => "Custom quality settings for VR launches. Your settings in the game stay as they are.",
        _ => "The game's own quality preset, for VR launches. Render scale and anti-aliasing have their own controls.",
    };

    // The quality settings to show for a choice: its own, or the game's while Game settings is used.
    public static IReadOnlyDictionary<string, string> Shown(string quality) => GraphicsCatalog.Decode(quality) ?? GraphicsCatalog.GameQuality();
    // The choice for the settings shown (Custom); a setting the game's file did not match starts from the game's High.
    public static string Quality(IEnumerable<KeyValuePair<string, string?>> shown) =>
        GraphicsCatalog.Encode(shown.ToDictionary(p => p.Key, p => p.Value ?? GraphicsCatalog.Preset("high").Values[p.Key]));
}
