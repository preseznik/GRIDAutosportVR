namespace GRIDAutosportVR;

// Graphics → Graphics preset and Quality settings, ported from GRID2VR's MainForm.Graphics.cs; the
// rules are GraphicsPresetEditor's.
internal sealed partial class MainForm
{
    private readonly ComboBox graphicsPreset = Choice("GraphicsPreset"), vrMsaa = Choice("VrMsaa");
    private readonly Button recommendGraphics = Button("Recommend for this PC", "RecommendGraphics"), undoGraphics = Button("Undo preset", "UndoGraphicsPreset");
    // Recommendation reasons are worth quoting, so the hint is selectable text.
    private readonly SelectableStatusText presetHint = new() { Name = "GraphicsPresetHint", AccessibleName = "Graphics preset explanation", Margin = new Padding(0, 4, 0, 10) };
    private readonly Label lastPerformance = TextLabel("");
    private readonly Dictionary<string, ComboBox> qualityEditors = [];
    // "" while the game's own quality settings are used (Game settings).
    private string graphicsQuality = "";
    private readonly GraphicsPresetEditor presetEditor = new();
    private VrPerformance? measuredPerformance;
    private bool updatingGraphics;

    private void InitializeGraphicsPreset(Control parent)
    {
        Section(parent, "Graphics preset");
        graphicsPreset.Items.AddRange([.. GraphicsPresetEditor.Presets.Select(p => new Option(p.Id, p.Label))]);
        Field(parent, "Quality preset", graphicsPreset);
        var actions = new FlowLayoutPanel { Name = "GraphicsPresetActions", AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 4) };
        actions.Controls.AddRange([recommendGraphics, undoGraphics]);
        parent.Controls.Add(actions);
        parent.Controls.Add(presetHint);
        vrMsaa.Items.AddRange(GraphicsCatalog.VrMsaa.Select(m => (object)new Option(m.Id, m.Label)).ToArray());
        Field(parent, "VR anti-aliasing", vrMsaa);
        lastPerformance.Name = "LastVrPerformance"; lastPerformance.Tag = "hint";
        Field(parent, "Last VR session", lastPerformance);
        parent.Controls.Add(TextLabel("Game settings uses the quality you chose in GRID Autosport. Any other preset applies to VR launches only: the launcher sets it in the game's graphics settings for the session and puts yours back afterwards. Changes made inside the game during a VR session last for that session only."));
        undoGraphics.Enabled = false;
        graphicsPreset.SelectionChangeCommitted += (_, _) => SelectGraphicsPreset((graphicsPreset.SelectedItem as Option)?.Id ?? GraphicsCatalog.Custom);
        vrMsaa.SelectedIndexChanged += (_, _) => GraphicsEdited();
        recommendGraphics.Click += (_, _) => RecommendGraphics();
        undoGraphics.Click += (_, _) =>
        {
            if (presetEditor.Undo(Current) is not { } previous) return;
            ShowGraphics(previous.Choices);
            ChoiceEdited();
            notice.Text = previous.Notice;
        };
        tips.SetToolTip(graphicsPreset, "Quality presets mirror the game's own Graphics menu presets. VR Balanced is High with Medium crowd and VR anti-aliasing Off; Potato is Ultra Low with anti-aliasing Off and 70% render scale.");
        tips.SetToolTip(recommendGraphics, "Suggest a preset and VR render scale. Uses your last measured VR session when it used the same quality and anti-aliasing as now; otherwise estimates from this PC's graphics card and the headset resolution. Nothing is saved until you Save or launch; Undo preset restores your previous choices.");
        tips.SetToolTip(vrMsaa, "Multisample anti-aliasing for the VR eyes. Each step costs GPU time at headset resolution; Off with a higher render scale often looks sharper for the same cost. Game setting keeps the game's own choice.");
        tips.SetToolTip(lastPerformance, "Measured by the VR renderer while the race is in stereo: frame rate in one-second windows against the headset's display rate. Menus, the seated screen, pauses and loading are excluded.");
        UpdateLastPerformance();
    }

    private void InitializeQualityEditors(Control parent)
    {
        Section(parent, "Quality settings");
        foreach (var category in GraphicsCatalog.Categories)
        {
            var editor = Choice(category.Field);
            editor.Items.AddRange(category.Choices.Select(c => (object)new Option(c.Id, c.Label)).ToArray());
            editor.SelectedIndexChanged += (_, _) => QualityEdited();
            qualityEditors.Add(category.Field, editor);
            Field(parent, category.Label, editor);
        }
        tips.SetToolTip(qualityEditors["IntelAoit"], "Requires Intel-specific graphics extensions, so it stays Off.");
        parent.Controls.Add(TextLabel("The game's own Graphics menu settings. With Game settings selected they show your current choices; changing one switches to Custom. Resolution, window and VSync stay as the game has them."));
    }

    // Fills the preset controls from launcher choices.
    private void ShowGraphics(Choices choices)
    {
        updatingGraphics = true;
        try
        {
            graphicsQuality = choices.GraphicsQuality;
            vrMsaa.SelectedItem = vrMsaa.Items.Cast<Option>().FirstOrDefault(o => o.Id == choices.VrMsaa) ?? vrMsaa.Items[0];
            renderScale.Value = choices.VrRenderScale;
            var values = GraphicsPresetEditor.Shown(graphicsQuality);
            foreach (var (field, editor) in qualityEditors)
                editor.SelectedItem = values.TryGetValue(field, out var id) ? editor.Items.Cast<Option>().FirstOrDefault(o => o.Id == id) : null;
        }
        finally { updatingGraphics = false; }
        undoGraphics.Enabled = presetEditor.CanUndo;
        UpdateVrSummary();
        UpdateGraphicsPreset();
    }

    // A quality edit makes the settings the launcher's own (Custom).
    private void QualityEdited()
    {
        if (updatingGraphics) return;
        graphicsQuality = GraphicsPresetEditor.Quality(qualityEditors.Select(p => KeyValuePair.Create(p.Key, (p.Value.SelectedItem as Option)?.Id)));
        GraphicsEdited();
    }

    private void GraphicsEdited()
    {
        if (updatingGraphics) return;
        presetEditor.ForgetUndo(); undoGraphics.Enabled = false;
        UpdateGraphicsPreset();
        ChoiceEdited();
    }

    private void SelectGraphicsPreset(string id)
    {
        if (id == GraphicsCatalog.Custom) { UpdateGraphicsPreset(); return; }
        var (choices, message) = presetEditor.Select(id, Current);
        ShowGraphics(choices);
        ChoiceEdited();
        notice.Text = message;
    }

    private void RecommendGraphics()
    {
        var (choices, message, reason) = presetEditor.Recommend(Current, launcher.Headset, measuredPerformance);
        ShowGraphics(choices);
        ChoiceEdited();
        presetHint.Text = reason;
        notice.Text = message;
    }

    private void UpdateGraphicsPreset()
    {
        if (qualityEditors.Count != GraphicsCatalog.Categories.Count) return;
        var id = GraphicsPresetEditor.PresetId(Current);
        graphicsPreset.SelectedItem = graphicsPreset.Items.Cast<Option>().First(o => o.Id == id);
        presetHint.Text = GraphicsPresetEditor.Explain(id);
    }

    internal void UpdateLastPerformance()
    {
        measuredPerformance = VrPerformance.Load();
        lastPerformance.Text = VrPerformance.LastSession(measuredPerformance);
    }

    private void EnableGraphicsEditors(bool enabled)
    {
        graphicsPreset.Enabled = vrMsaa.Enabled = recommendGraphics.Enabled = enabled;
        undoGraphics.Enabled = enabled && presetEditor.CanUndo;
        foreach (var (field, editor) in qualityEditors) editor.Enabled = enabled && field != "IntelAoit";
    }
}
