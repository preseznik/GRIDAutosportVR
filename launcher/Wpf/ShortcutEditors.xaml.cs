namespace GRIDAutosportVR.Wpf;

// The keys that work while the game runs: recenter, and the flat screen.
internal sealed partial class ShortcutEditors : SettingsPart
{
    private (int Key, int Modifiers) recenter, flat;

    public ShortcutEditors()
    {
        InitializeComponent();
        RecenterKey.ToolTip = SettingHelp.For(nameof(Choices.RecenterKey)); FlatScreenKey.ToolTip = SettingHelp.For(nameof(Choices.FlatKey));
        RecenterKey.Prompt = ShortcutCapture.RecenterPrompt; FlatScreenKey.Prompt = ShortcutCapture.FlatPrompt;
        RecenterKey.Pressed = (key, modifiers) => Take(ShortcutCapture.Recenter(Host.Choices, key, modifiers));
        FlatScreenKey.Pressed = (key, modifiers) => Take(ShortcutCapture.Flat(Host.Choices, key, modifiers));
        Join(choices =>
        {
            recenter = (choices.RecenterKey, choices.RecenterModifiers); flat = (choices.FlatKey, choices.FlatModifiers);
            RecenterKey.Label = RecenterShortcut.Label(recenter.Key, recenter.Modifiers); RecenterHint.Text = RecenterShortcut.Hint(recenter.Key, recenter.Modifiers);
            FlatScreenKey.Label = FlatScreen.Label(flat.Key, flat.Modifiers); FlatHint.Text = FlatScreen.Hint(flat.Key, flat.Modifiers);
        }, choices => choices with { RecenterKey = recenter.Key, RecenterModifiers = recenter.Modifiers, FlatKey = flat.Key, FlatModifiers = flat.Modifiers });
    }

    public override void ShowState(LauncherActions can, Choices choices) => IsEnabled = can.Editable;
}
