// Per-car VR seat adjustment (GRID2VR's Controls -> Seat). The offsets move your head from the
// game's own cockpit (head-cam) position: millimetres right / up / forward, at most 50 cm each way.
// One file is shared with the VR renderer, which reads it at the start of a session and writes it
// when you save in the in-game seat panel (Tab in the cockpit; bridge/seat.cpp):
// %LOCALAPPDATA%\GRIDAutosportVR\seat-adjustments.txt, one "car right up forward" line per car.
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GRIDAutosportVR;

internal readonly record struct SeatOffset(int Right, int Up, int Forward)
{
    public const int Limit = 500; // millimetres
    public bool IsZero => Right == 0 && Up == 0 && Forward == 0;
    public bool Valid => Math.Abs(Right) <= Limit && Math.Abs(Up) <= Limit && Math.Abs(Forward) <= Limit;
    // The launcher shows centimetres.
    public static SeatOffset FromCentimetres(decimal right, decimal up, decimal forward) =>
        new((int)Math.Round(right * 10), (int)Math.Round(up * 10), (int)Math.Round(forward * 10));
}

internal static class SeatAdjustments
{
    private static readonly Regex CarId = new(@"\A[a-z0-9]{3}\z");
    public static string FilePath => Path.Combine(LauncherSettings.DataDirectory, "seat-adjustments.txt");

    // Unreadable lines are skipped, as the renderer does; values are clamped to the limit.
    public static SortedDictionary<string, SeatOffset> Load(string? file = null)
    {
        var seats = new SortedDictionary<string, SeatOffset>(StringComparer.Ordinal);
        file ??= FilePath;
        if (!File.Exists(file)) return seats;
        foreach (var line in File.ReadLines(file).Take(512))
        {
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 4 || line.StartsWith('#') || !CarId.IsMatch(parts[0])) continue;
            if (!int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var right) ||
                !int.TryParse(parts[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var up) ||
                !int.TryParse(parts[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var forward)) continue;
            seats[parts[0]] = new(Clamp(right), Clamp(up), Clamp(forward));
        }
        return seats;
    }

    public static void Save(IReadOnlyDictionary<string, SeatOffset> seats, string? file = null)
    {
        file ??= FilePath;
        var text = new StringBuilder("# GRID Autosport VR seat adjustments: car right up forward (millimetres)\n");
        foreach (var (car, offset) in seats.OrderBy(s => s.Key, StringComparer.Ordinal))
        {
            if (!CarId.IsMatch(car) || !offset.Valid) throw new ArgumentException("Unsupported seat adjustment for " + car + ".");
            if (!offset.IsZero) text.Append(CultureInfo.InvariantCulture, $"{car} {offset.Right} {offset.Up} {offset.Forward}\n");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporary = file + ".tmp";
        File.WriteAllText(temporary, text.ToString(), new UTF8Encoding(false));
        File.Move(temporary, file, true);
    }

    public static void Set(string car, SeatOffset offset, string? file = null)
    {
        var seats = Load(file);
        if (offset.IsZero) seats.Remove(car); else seats[car] = offset;
        Save(seats, file);
    }

    public static string Summary(IReadOnlyDictionary<string, SeatOffset> seats, string car)
    {
        var others = seats.Keys.Count(id => id != car);
        return (seats.GetValueOrDefault(car).IsZero ? "The game's own position." : "Adjusted.") + (others > 0 ? $" {others} other car(s) adjusted." : "");
    }

    // One car's saved position and what to say about it. No position: there is no car, or the file cannot be read.
    public static (SeatOffset? Offset, string Summary) Describe(string? car)
    {
        if (car is null) return (null, "Choose your game folder to list its cars.");
        try { var seats = Load(); return (seats.GetValueOrDefault(car), Summary(seats, car)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return (null, "Seat positions could not be read: " + error.Message); }
    }

    // Saves one car's position, or none for every car. The message, if there is one.
    public static string? TrySet(string car, SeatOffset offset)
    {
        try { Set(car, offset); return null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return "Seat: " + error.Message; }
    }
    public static string TryResetAll()
    {
        try { Save(new SortedDictionary<string, SeatOffset>()); return "Seat positions reset for every car."; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return "Seat: " + error.Message; }
    }

    private static int Clamp(int value) => Math.Clamp(value, -SeatOffset.Limit, SeatOffset.Limit);
}

// The in-game seat / HUD panel's keyboard keys (Windows virtual-key codes), one per PanelControls action
// up to the HUD page: open / close, up, down, back, forward, left, right, smaller, larger, HUD page. The
// first five are always bound; the others may be none (0). Shift turns back / forward into left /
// right; Enter, Esc and Backspace are the panel's own save, cancel and reset. Settings from 0.2.9 and
// earlier have the first five only; the others then take their defaults.
internal static class SeatKeys
{
    public const string Default = "9,38,40,37,39,0,0,189,187,72"; // Tab, the arrows, none, none, -, +, H.
    public const int Count = 10, Required = 5;
    public static string[] Actions => PanelControls.Actions[..Count];
    private static readonly int[] Reserved = [VirtualKey.Enter, VirtualKey.Escape, VirtualKey.Back, VirtualKey.Shift,
        VirtualKey.Control, VirtualKey.Menu, VirtualKey.LeftWindows, VirtualKey.RightWindows, VirtualKey.LeftShift, VirtualKey.RightShift];

    public static int[] Parse(string value)
    {
        var parts = value.Split(',');
        if (parts.Length != Required && parts.Length != Count) throw new FormatException("Seat keys need five or ten keys.");
        var keys = parts.Select(p => int.Parse(p, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
        if (keys.Length == Required) keys = [.. keys, .. Default.Split(',').Skip(Required).Select(p => int.Parse(p, CultureInfo.InvariantCulture))];
        if (!Valid(keys)) throw new FormatException("Unsupported seat keys.");
        return keys;
    }
    public static bool TryParse(string value, out int[] keys)
    {
        try { keys = Parse(value); return true; }
        catch (FormatException) { keys = []; return false; }
        catch (OverflowException) { keys = []; return false; }
    }
    public static bool Valid(int[] keys) => keys.Length == Count && keys.Select((k, i) => k == 0 ? i >= Required : ValidKey(k)).All(ok => ok) &&
        keys.Where(k => k != 0).Distinct().Count() == keys.Count(k => k != 0);
    // The recenter shortcut's keys, and the punctuation keys (- and + among them; 186-192, 219-222).
    public static bool ValidKey(int key) => (RecenterShortcut.ValidKey(key) || key is >= 186 and <= 192 or >= 219 and <= 222) && !Reserved.Contains(key);
    public static string Format(int[] keys) => string.Join(',', keys.Select(k => k.ToString(CultureInfo.InvariantCulture)));
    public static string Label(int key) => key switch
    {
        0 => "None", VirtualKey.PageUp => "Page Up", VirtualKey.PageDown => "Page Down", VirtualKey.Up => "Up arrow", VirtualKey.Down => "Down arrow",
        VirtualKey.Left => "Left arrow", VirtualKey.Right => "Right arrow", VirtualKey.Minus => "-", VirtualKey.Plus => "+",
        _ => VirtualKey.Name(key),
    };
}
