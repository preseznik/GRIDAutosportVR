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
        parent.Controls.Add(TextLabel(SettingHelp.GraphicsPresetNotes));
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
        tips.SetToolTip(graphicsPreset, SettingHelp.For(nameof(Choices.GraphicsQuality)));
        tips.SetToolTip(recommendGraphics, SettingHelp.RecommendTip);
        tips.SetToolTip(vrMsaa, SettingHelp.For(nameof(Choices.VrMsaa)));
        tips.SetToolTip(lastPerformance, SettingHelp.LastSessionTip);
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
        tips.SetToolTip(qualityEditors["IntelAoit"], SettingHelp.IntelTip);
        parent.Controls.Add(TextLabel(SettingHelp.QualityNotes));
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
        var (choices, message) = presetEditor.Recommend(Current, launcher.Headset, measuredPerformance);
        ShowGraphics(choices);
        ChoiceEdited();
        notice.Text = message;
    }

    private void UpdateGraphicsPreset()
    {
        if (qualityEditors.Count != GraphicsCatalog.Categories.Count) return;
        var id = GraphicsPresetEditor.PresetId(Current);
        graphicsPreset.SelectedItem = graphicsPreset.Items.Cast<Option>().First(o => o.Id == id);
        presetHint.Text = presetEditor.Explanation(Current);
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
