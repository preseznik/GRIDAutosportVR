// The VR HUD's placement (Graphics -> VR HUD: distance, size, height, sideways), shared with the VR
// renderer as the seat adjustments are: %LOCALAPPDATA%\GRIDAutosportVR\hud-placement.txt, one line
// "distance size right up" (centimetres, percent, centimetres, centimetres). The renderer reads it
// when a session starts, in place of the launch's -gasvrhud* values, and writes it when you save the
// seat panel's HUD page in the cockpit (Tab, then H; bridge/seat.cpp). The launcher writes it with its
// settings and reads it in place of settings.json's HUD placement (LauncherSettings.Load).
using System.Globalization;

namespace GRIDAutosportVR;

internal readonly record struct HudPlacement(decimal Distance, int Size, int Right, int Up)
{
    // As bridge_api.h's HudPlacement; the distance in metres, 0.05 m steps.
    public const decimal MinDistance = 0.15m, MaxDistance = 20m;
    public const int MinSize = 10, MaxSize = 200, SizeStep = 5, MaxRight = 100, MinUp = -100, MaxUp = 60;
    public static readonly HudPlacement Default = new(1m, 100, 0, 0);
    public bool Valid => Distances.ValidHud(Distance) && Size is >= MinSize and <= MaxSize && Size % SizeStep == 0 &&
        Right is >= -MaxRight and <= MaxRight && Up is >= MinUp and <= MaxUp;
    public int DistanceCm => (int)(Distance * 100m);
}

internal static class HudPlacementFile
{
    public static string FilePath => Path.Combine(LauncherSettings.DataDirectory, "hud-placement.txt");

    // When the file was last written (a fixed old date when there is none), to notice the renderer's changes.
    public static DateTime Written()
    {
        try { return File.GetLastWriteTimeUtc(FilePath); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return default; }
    }

    // The saved placement, or null when there is none or it cannot be used (then settings.json's applies).
    // The renderer's steps are the launcher's (5 or 10 cm, 5%, 1 cm); other values are rounded to them.
    public static HudPlacement? Read(string? file = null)
    {
        file ??= FilePath;
        try
        {
            if (!File.Exists(file)) return null;
            foreach (var line in File.ReadLines(file).Take(16))
            {
                if (line.StartsWith('#')) continue;
                var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 4) return null;
                var numbers = new int[4];
                for (var i = 0; i < 4; ++i)
                    if (!int.TryParse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out numbers[i])) return null;
                var placement = new HudPlacement(Math.Round(numbers[0] / 5m, MidpointRounding.AwayFromZero) * 5m / 100m,
                    (int)Math.Round(numbers[1] / (double)HudPlacement.SizeStep, MidpointRounding.AwayFromZero) * HudPlacement.SizeStep, numbers[2], numbers[3]);
                return placement.Valid ? placement : null;
            }
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    public static void Write(HudPlacement placement, string? file = null)
    {
        if (!placement.Valid) throw new ArgumentException("Unsupported HUD placement.");
        file ??= FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporary = file + ".tmp";
        File.WriteAllText(temporary, "# GRID Autosport VR HUD placement: distance (cm) size (percent) right (cm) up (cm)\n" +
            string.Create(CultureInfo.InvariantCulture, $"{placement.DistanceCm} {placement.Size} {placement.Right} {placement.Up}\n"));
        File.Move(temporary, file, true);
    }
}
