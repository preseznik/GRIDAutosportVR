// Ported from GRID2VR/launcher/RecenterShortcut.cs (2026-11-10).
namespace GRIDAutosportVR;

internal static class RecenterShortcut
{
    public static bool ValidKey(int key) => key is >= 48 and <= 90 or >= 96 and <= 135 or 8 or 9 or 13 or 19 or 32 or >= 33 and <= 40 or 45 or 46;
    public static bool Valid(int key, int modifiers) => ValidKey(key) && modifiers is >= 0 and <= 7 &&
        !((modifiers & 2) != 0 && key is 9 or 115) && !(key == 46 && (modifiers & 3) == 3);
    public static string Label(int key, int modifiers) =>
        ((modifiers & 1) != 0 ? "Ctrl+" : "") + ((modifiers & 2) != 0 ? "Alt+" : "") +
        ((modifiers & 4) != 0 ? "Shift+" : "") + VirtualKey.Name(key);
    public static string Hint(int key, int modifiers) =>
        $"Press {Label(key, modifiers)} in GRID Autosport to recenter: sit comfortably and face forward. It also places the screen used for loading and menus in front of you.";
}

// Controls -> VR -> Flat screen (DiRT3VR's Toggle VR, F6 by default there too; GRID Autosport's own
// keyboard maps leave F5 and F6 free): a press switches the race between stereo and the seated screen.
// Key 0 is no key. The shortcut follows the recenter key's rules and must differ from it.
internal static class FlatScreen
{
    public const int DefaultKey = 117; // F6
    public const string Action = "Flat screen";
    public static bool Valid(int key, int modifiers, int recenterKey, int recenterModifiers) =>
        key == 0 ? modifiers == 0 : RecenterShortcut.Valid(key, modifiers) && !(key == recenterKey && modifiers == recenterModifiers);
    public static string Label(int key, int modifiers) => key == 0 ? "No key" : RecenterShortcut.Label(key, modifiers);
    public static string Hint(int key, int modifiers) => key == 0
        ? "No key: a controller or wheel button can still switch to the flat screen."
        : $"Press {Label(key, modifiers)} in GRID Autosport to put the race on the flat screen in front of you, for a view that looks wrong or uncomfortable in VR; press it again to go back. Menus and loading screens use that screen anyway.";
    public static string[] Arguments(Choices choices) =>
        choices.FlatKey == 0 ? [] : ["-gasvrflatkey=" + choices.FlatKey, "-gasvrflatmods=" + choices.FlatModifiers];
}
