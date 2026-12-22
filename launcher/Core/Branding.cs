using System.Diagnostics;

namespace GRIDAutosportVR;

internal static class Branding
{
    public const string Title = "GRID Autosport VR";
    public const string Repository = "https://github.com/preseznik/GRIDAutosportVR";
    public const string Developer = "Developed by Bohloney";
    public const string Description = "Native stereo VR with head tracking for GRID Autosport, with a desktop launcher for direct Practice and Race sessions, driving controls, seat positions and redrawn cockpit textures.";
    public static readonly (string Label, string Address)[] Pages = [("GitHub / report an issue", Repository + "/issues"), ("Releases", Repository + "/releases")];

    // README.md, which packages put beside the launcher.
    public static string Instructions()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "README.md");
        return File.Exists(file) ? File.ReadAllText(file) : "README.md is not beside the launcher. See " + Repository + ".";
    }

    // In the player's browser. Null, or why it did not open.
    public static string? OpenPage(string address)
    {
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose(); return null; }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { return error.Message; }
    }
}
