namespace GRIDAutosportVR.Wpf;

using System.Windows.Controls;

// How the game looks in VR and on the desktop: presets, rendering, the HUD, the screen for menus and
// the game's own quality settings.
internal sealed partial class GraphicsPage : LauncherPage
{
    private readonly List<(string Field, ComboBox Editor)> quality = [];
    private string graphicsQuality = ""; // "" while the game's own quality settings are used (Game settings).

    public GraphicsPage()
    {
        InitializeComponent();
        Include(Preset);

        VrRenderScale.Range(RenderScale.Minimum, RenderScale.Maximum);
        VrFieldOfView.Range(FieldOfView.Minimum, 100);
        VrFieldOfView.Mark = FieldOfView.SuggestedMinimum; VrFieldOfView.MarkText = $"{FieldOfView.SuggestedMinimum}% suggested minimum";
        VrFieldOfViewCrop.Fill(FieldOfView.Labels); TextureFiltering.Fill(TextureFilters.Labels); CockpitLight.Fill(CockpitLights.Labels);
        Join(VrRenderScale, nameof(Choices.VrRenderScale), c => c.VrRenderScale, (c, value) => c with { VrRenderScale = (int)value });
        Join(VrFieldOfView, nameof(Choices.VrFieldOfView), c => c.VrFieldOfView, (c, value) => c with { VrFieldOfView = (int)value });
        Join(VrFieldOfViewCrop, nameof(Choices.VrFieldOfViewCrop), c => c.VrFieldOfViewCrop, (c, value) => c with { VrFieldOfViewCrop = value });
        Join(TextureFiltering, nameof(Choices.TextureFiltering), c => c.TextureFiltering, (c, value) => c with { TextureFiltering = value });
        Join(ClassicColor, nameof(Choices.ClassicColor), c => c.ClassicColor, (c, value) => c with { ClassicColor = value });
        Join(CockpitLight, nameof(Choices.CockpitLight), c => c.CockpitLight, (c, value) => c with { CockpitLight = value });

        Join(HudShow, nameof(Choices.HudShow), c => c.HudShow, (c, value) => c with { HudShow = value });
        Join(HudDial, nameof(Choices.HudDial), c => c.HudDial, (c, value) => c with { HudDial = value });
        Join(HudMinimap, nameof(Choices.HudMinimap), c => c.HudMinimap, (c, value) => c with { HudMinimap = value });
        Join(HudCounters, nameof(Choices.HudCounters), c => c.HudCounters, (c, value) => c with { HudCounters = value });
        Join(HudPositions, nameof(Choices.HudPositions), c => c.HudPositions, (c, value) => c with { HudPositions = value });
        HudDistance.Range(Distances.HudMinimum, Distances.HudMaximum, 1m / Distances.HudSteps); HudDistance.LargeStep = 1;
        HudSize.Range(HudPlacement.MinSize, HudPlacement.MaxSize, HudPlacement.SizeStep);
        HudUp.Range(HudPlacement.MinUp, HudPlacement.MaxUp); HudRight.Range(-HudPlacement.MaxRight, HudPlacement.MaxRight);
        Join(HudDistance, nameof(Choices.HudDistance), c => c.HudDistance, (c, value) => c with { HudDistance = value });
        Join(HudSize, nameof(Choices.HudSize), c => c.HudSize, (c, value) => c with { HudSize = (int)value });
        Join(HudUp, nameof(Choices.HudUp), c => c.HudUp, (c, value) => c with { HudUp = (int)value });
        Join(HudRight, nameof(Choices.HudRight), c => c.HudRight, (c, value) => c with { HudRight = (int)value });
        Join(HudFollowView, nameof(Choices.HudFollowView), c => c.HudFollowView, (c, value) => c with { HudFollowView = value });

        ScreenDistance.Range(Distances.ScreenMinimum, Distances.ScreenMaximum, 1m / Distances.ScreenSteps); ScreenDistance.LargeStep = 1;
        Join(ScreenDistance, nameof(Choices.ScreenDistance), c => c.ScreenDistance, (c, value) => c with { ScreenDistance = value });
        Join(Intro3D, nameof(Choices.Intro3D), c => c.Intro3D, (c, value) => c with { Intro3D = value });

        AddQuality();

        Join(NewCockpitTextures, nameof(Choices.NewCockpitTextures), c => c.NewCockpitTextures, (c, value) => c with { NewCockpitTextures = value });
        TexturesSection.Visibility = Shown(CockpitTexturePack.Current is not null);
        if (CockpitTexturePack.Current is { } pack)
        {
            TexturesNote.Note = SettingHelp.CockpitTextureNotes(pack);
            InstallTextures.Click += async (_, _) => await Host.Launcher.EnsureCockpitTexturesAsync();
            InstallTextureFile.Click += async (_, _) => { if (Host.Dialogs.TexturePack(pack.Asset) is { } file) await Host.Launcher.EnsureCockpitTexturesAsync(file); };
            RemoveTextures.Click += async (_, _) => await Host.Launcher.RemoveCockpitTexturesAsync();
        }

        DesktopMsaa.Fill(GraphicsCatalog.VrMsaa); DesktopDisplay.Fill(GraphicsCatalog.Displays);
        Join(DesktopVSync, nameof(Choices.DesktopVSync), c => c.DesktopVSync, (c, value) => c with { DesktopVSync = value });
        Join(DesktopMsaa, nameof(Choices.DesktopMsaa), c => c.DesktopMsaa, (c, value) => c with { DesktopMsaa = value });
        Join(DesktopDisplay, nameof(Choices.DesktopDisplay), c => c.DesktopDisplay, (c, value) => c with { DesktopDisplay = value });

        foreach (var (note, text) in new[]
        {
            (RenderScaleNote, SettingHelp.RenderScaleNotes), (FieldOfViewNote, SettingHelp.FieldOfViewNotes), (TextureFilteringNote, SettingHelp.TextureFilteringNotes), (ClassicColorNote, SettingHelp.ClassicColorNotes),
            (CockpitLightNote, SettingHelp.CockpitLightNotes), (HudPartsNote, SettingHelp.HudPartsNotes), (HudPlacementNote, SettingHelp.HudPlacementNotes), (HudFollowNote, SettingHelp.HudFollowNotes),
            (ScreenNote, SettingHelp.ScreenNotes), (QualityNote, SettingHelp.QualityNotes), (DesktopNote, SettingHelp.DesktopNotes),
        }) note.Note = text;
    }

    public override string Title => "Graphics";
    public override string Top => "Graphics preset";
    public override IReadOnlyList<Section> Sections => CockpitTexturePack.Current is null ? [RenderingSection, HudSection, ScreenSection, QualitySection, DesktopSection]
        : [RenderingSection, HudSection, ScreenSection, QualitySection, TexturesSection, DesktopSection];
    public override string Lead => "Presets and quality settings apply to VR launches only. Your own graphics settings come back afterwards.";

    private void AddQuality()
    {
        foreach (var category in GraphicsCatalog.Categories)
        {
            var editor = new ComboBox { Name = "Quality" + category.Field, IsEnabled = category.Field != "IntelAoit" };
            if (!editor.IsEnabled) editor.ToolTip = SettingHelp.IntelTip;
            editor.Fill(category.Choices.Select(choice => (choice.Id, choice.Label)));
            editor.SelectionChanged += (_, _) =>
            {
                if (Showing) return;
                graphicsQuality = GraphicsPresetEditor.Quality(quality.Select(each => KeyValuePair.Create(each.Field, (each.Editor.SelectedItem as Choice)?.Id)));
                Edit();
            };
            quality.Add((category.Field, editor));
            Quality.Children.Add(new SettingRow { Label = category.Label, Content = editor });
        }
        // While Game settings is used they show the game's own; one the game's file does not name stays empty.
        Join(choices =>
        {
            graphicsQuality = choices.GraphicsQuality;
            var shown = GraphicsPresetEditor.Shown(graphicsQuality);
            foreach (var (field, editor) in quality) editor.PickOrNone(shown.GetValueOrDefault(field) ?? "");
        }, choices => choices with { GraphicsQuality = graphicsQuality });
    }

    public override void ShowState(LauncherActions can, Choices choices)
    {
        base.ShowState(can, choices);
        HudParts.IsEnabled = choices.HudShow;
        Quality.IsEnabled = can.Editable;
        TextureStatus.Text = Host.Launcher.CockpitTextureStatus;
        InstallTextures.IsEnabled = InstallTextureFile.IsEnabled = can.InstallCockpitTextures;
        RemoveTextures.IsEnabled = can.RemoveCockpitTextures;
    }
}
