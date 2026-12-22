using System.Text.Json;

namespace GRIDAutosportVR;

// The per-eye size a VR launch renders, its render scale and its field of view (percent kept).
internal sealed record EyeRender(int Width, int Height, int Scale, int FovX, int FovY)
{
    internal bool Cropped => FovX < 100 || FovY < 100;
}

// The connected headset's OpenXR recommended per-eye size, read from the 32-bit probe's log
// (runtime=, headset=, eye0=WxH). VR render scale is relative to it: 100% renders each eye at
// the recommended size; the bridge reports the scaled size to the game (-gasvreyesize=WxH).
internal sealed record HeadsetResolution(string Runtime, string Headset, int Width, int Height)
{
    // The game packs both eyes side by side in one D3D11 texture (16384 px maximum).
    internal const int MaximumEyeWidth = 8192, MaximumEyeHeight = 8192, MinimumEye = 64;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string StorePath => Path.Combine(LauncherSettings.DataDirectory, "headset.json");

    internal static bool Supported(int width, int height) =>
        width is >= MinimumEye and <= MaximumEyeWidth && height is >= MinimumEye and <= MaximumEyeHeight;

    internal static int Scaled(int size, int scale) => (int)((long)size * scale / 100);

    internal (int Width, int Height) EyeSize(int scale) => (Scaled(Width, scale), Scaled(Height, scale));

    internal int MaximumRenderScale =>
        Enumerable.Range(RenderScale.Minimum, RenderScale.Maximum - RenderScale.Minimum + 1)
            .LastOrDefault(scale => Supported(Scaled(Width, scale), Scaled(Height, scale)), RenderScale.Minimum);

    // The size to request at a launch: the chosen scale, lowered to what one texture can hold.
    internal (int Width, int Height, int Scale) LaunchSize(int scale)
    {
        var used = Math.Clamp(scale, RenderScale.Minimum, MaximumRenderScale);
        var (width, height) = EyeSize(used);
        return (width, height, used);
    }

    // The smallest cropped eye, GRID2VR's renderer minimum: below it the menus and loading screens,
    // which the seated screen shows from the eye image, are no longer readable.
    internal const int MinimumCropWidth = 320, MinimumCropHeight = 180;

    // The eye a launch renders: the chosen scale (LaunchSize), then the VR field of view crop
    // (FieldOfView, percent of width and height), raised where the cropped eye would fall below
    // the minimum. The bridge gets the same percentages (-gasvrfov), so pixels stay square.
    internal EyeRender LaunchRender(int scale, int fovX = 100, int fovY = 100)
    {
        var (width, height, used) = LaunchSize(scale);
        static int Keep(int percent, int size, int minimum) =>
            Math.Clamp(Math.Max(percent, (int)Math.Ceiling(minimum * 100.0 / size)), FieldOfView.Minimum, 100);
        var x = Keep(fovX, width, MinimumCropWidth);
        var y = Keep(fovY, height, MinimumCropHeight);
        return new(Scaled(width, x), Scaled(height, y), used, x, y);
    }

    internal string Summary(int scale, int fovX = 100, int fovY = 100)
    {
        var render = LaunchRender(scale, fovX, fovY);
        return $"{Headset} · {Runtime}\nOutput: {Width} × {Height} per eye (100% baseline).\nRender: {render.Width} × {render.Height} per eye at {render.Scale}%" +
            (render.Cropped ? $", field of view {render.FovX}% wide and {render.FovY}% high." : ".") +
            string.Concat(Limits(scale, fovX, fovY).Select(limit => "\n" + limit));
    }

    // Why the next launch renders another size than the choices ask for; empty when it does not.
    internal IReadOnlyList<string> Limits(int scale, int fovX, int fovY)
    {
        var render = LaunchRender(scale, fovX, fovY);
        List<string> limits = [];
        if (render.Scale < scale) limits.Add($"{scale}% exceeds the game's texture limit at this resolution; {render.Scale}% will be used.");
        if (render.FovX > fovX || render.FovY > fovY)
            limits.Add($"That field of view would render less than {MinimumCropWidth} × {MinimumCropHeight} per eye at this render scale; {render.FovX}% wide and {render.FovY}% high will be used.");
        return limits;
    }

    // What the next VR launch renders with these choices.
    internal static string NextLaunch(HeadsetResolution? headset, Choices choices) => headset?.Summary(choices.VrRenderScale, choices.FieldOfViewX, choices.FieldOfViewY) ??
        NotRead;
    internal const string NotRead = "Connect your headset and choose Refresh headset to see the render size. VR launches read it automatically.";

    internal static HeadsetResolution? FromProbeLog(IEnumerable<string> lines)
    {
        string runtime = "", headset = "";
        int width = 0, height = 0;
        foreach (var line in lines)
        {
            if (line.StartsWith("runtime=", StringComparison.Ordinal)) runtime = line[8..].Replace(" version=", " ", StringComparison.Ordinal).Trim();
            else if (line.StartsWith("headset=", StringComparison.Ordinal))
            {
                var value = line[8..];
                var tracking = value.IndexOf(" position_tracking=", StringComparison.Ordinal);
                headset = (tracking >= 0 ? value[..tracking] : value).Trim();
            }
            else if (line.StartsWith("eye0=", StringComparison.Ordinal))
            {
                var size = line[5..].Split(' ', 2)[0].Split('x');
                if (size.Length == 2) { int.TryParse(size[0], out width); int.TryParse(size[1], out height); }
            }
        }
        if (!Supported(width, height) || headset.Length is 0 or > 256 || runtime.Length > 128) return null;
        return new HeadsetResolution(runtime.Length == 0 ? "OpenXR" : runtime, headset, width, height);
    }

    internal static HeadsetResolution? Load()
    {
        try
        {
            if (!File.Exists(StorePath) || new FileInfo(StorePath).Length > 4096) return null;
            var value = JsonSerializer.Deserialize<HeadsetResolution>(File.ReadAllText(StorePath));
            return value is not null && Supported(value.Width, value.Height) && !string.IsNullOrWhiteSpace(value.Headset) ? value : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    internal void Save()
    {
        Directory.CreateDirectory(LauncherSettings.DataDirectory);
        var temporary = StorePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, JsonSerializer.Serialize(this, Json)); File.Move(temporary, StorePath, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
