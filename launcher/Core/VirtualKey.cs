using System.Globalization;

namespace GRIDAutosportVR;

// Windows virtual-key codes, as the settings and the bridge use them, and the names shown for them:
// those of Windows Forms' Keys, which the launcher has always shown (the self-test compares them).
internal static class VirtualKey
{
    public const int Back = 8, Tab = 9, Enter = 13, Shift = 16, Control = 17, Menu = 18, Escape = 27, PageUp = 33, PageDown = 34, Left = 37, Up = 38, Right = 39, Down = 40,
        LeftWindows = 91, RightWindows = 92, Apps = 93, LeftShift = 160, RightShift = 161, LeftControl = 162, RightControl = 163, LeftMenu = 164, RightMenu = 165, Plus = 187, Minus = 189;

    private static readonly Dictionary<int, string> Names = new()
    {
        [8] = "Back", [9] = "Tab", [13] = "Enter", [16] = "ShiftKey", [17] = "ControlKey", [18] = "Menu", [19] = "Pause", [20] = "Capital",
        [27] = "Escape", [32] = "Space", [33] = "PageUp", [34] = "Next", [35] = "End", [36] = "Home", [37] = "Left", [38] = "Up", [39] = "Right",
        [40] = "Down", [44] = "PrintScreen", [45] = "Insert", [46] = "Delete", [91] = "LWin", [92] = "RWin", [93] = "Apps", [95] = "Sleep",
        [106] = "Multiply", [107] = "Add", [108] = "Separator", [109] = "Subtract", [110] = "Decimal", [111] = "Divide", [144] = "NumLock",
        [145] = "Scroll", [160] = "LShiftKey", [161] = "RShiftKey", [162] = "LControlKey", [163] = "RControlKey", [164] = "LMenu", [165] = "RMenu",
        [186] = "OemSemicolon", [187] = "Oemplus", [188] = "Oemcomma", [189] = "OemMinus", [190] = "OemPeriod", [191] = "Oem2", [192] = "Oemtilde",
        [219] = "Oem4", [220] = "OemPipe", [221] = "Oem6", [222] = "OemQuotes", [223] = "Oem8", [226] = "Oem102",
    };

    public static string Name(int key) => key switch
    {
        >= 48 and <= 57 => "D" + (char)key,
        >= 65 and <= 90 => ((char)key).ToString(),
        >= 96 and <= 105 => string.Create(CultureInfo.InvariantCulture, $"NumPad{key - 96}"),
        >= 112 and <= 135 => string.Create(CultureInfo.InvariantCulture, $"F{key - 111}"),
        _ => Names.GetValueOrDefault(key) ?? key.ToString(CultureInfo.InvariantCulture),
    };
}
