using System.Reflection;

namespace GRIDAutosportVR;

// Version, channel and build stamp, set by packaging (Version, ReleaseChannel, BuildUtc, BuildRevision).
internal static class BuildInfo
{
    private static string Metadata(string key, string fallback) =>
        typeof(BuildInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value ?? fallback;
    public static string Version =>
        typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";
    public static string Channel => Metadata("ReleaseChannel", "Experimental");
    public static string Built => Metadata("BuildUtc", "Development build");
    public static string Revision => Metadata("BuildRevision", "local");
    public static string VersionLine => $"Version {Version} — {Channel}";
    public static string BuildLine => $"Build: {Revision} — {Built}";
}
