namespace GRIDAutosportVR.Wpf;

using System.Windows.Automation;
using System.Windows.Controls.Primitives;

// Graphics preset and VR anti-aliasing; the rules are GraphicsPresetEditor's. The three presets most
// players want are cards, the game's own ones a list.
internal sealed partial class PresetEditors : SettingsPart
{
    public PresetEditors()
    {
        InitializeComponent();
        PresetCards.ItemsSource = new Choice[]
        {
            Card(GraphicsCatalog.GameSettings, "The quality you chose in GRID Autosport"), Card(GraphicsCatalog.Balanced, "High quality, Medium crowd, VR anti-aliasing Off"),
            Card(GraphicsCatalog.Potato, $"Ultra Low, anti-aliasing Off, {GraphicsCatalog.PotatoScale}% render scale"),
        };
        OtherPresets.Fill(GraphicsCatalog.Presets.Select(preset => (preset.Id, preset.Label)));
        VrMsaa.Fill(GraphicsCatalog.VrMsaa);
        Join(VrMsaa, nameof(Choices.VrMsaa), c => c.VrMsaa, (c, value) => c with { VrMsaa = value });
        PresetCards.ToolTip = OtherPresets.ToolTip = SettingHelp.For(nameof(Choices.GraphicsQuality));
        RecommendGraphics.ToolTip = SettingHelp.RecommendTip;
        PresetNote.Note = SettingHelp.GraphicsPresetNotes;
        foreach (var list in new Selector[] { PresetCards, OtherPresets })
            list.SelectionChanged += (_, _) => { if (!Showing && list.SelectedItem is Choice preset) Change(Host.Presets.Select(preset.Id, Host.Choices)); };
        RecommendGraphics.Click += (_, _) => Change(Host.Presets.Recommend(Host.Choices, Host.Launcher.Headset, VrPerformance.Load()));
        UndoPreset.Click += (_, _) => { if (Host.Presets.Undo(Host.Choices) is { } previous) Change(previous); };
    }

    public string Notes { set => PresetNote.Note = value; }

    private static Choice Card(string id, string note) => new(id, GraphicsPresetEditor.Presets.First(preset => preset.Id == id).Label, note);
    private void Change((Choices Choices, string Notice) next) => Host.Change(next.Choices, next.Notice);

    public override void ShowState(LauncherActions can, Choices choices)
    {
        IsEnabled = can.Editable;
        UndoPreset.IsEnabled = Host.Presets.CanUndo;
        PresetHint.Text = Host.Presets.Explanation(choices);
        var id = GraphicsPresetEditor.PresetId(choices);
        Fill(() =>
        {
            PresetCards.PickOrNone(id); OtherPresets.PickOrNone(id);
            OtherPresets.Tag = id == GraphicsCatalog.Custom ? "Custom" : "The game's own presets"; // Shown while none of them is chosen.
            AutomationProperties.SetItemStatus(OtherPresets, OtherPresets.SelectedItem is null ? (string)OtherPresets.Tag : "");
        });
    }
}
