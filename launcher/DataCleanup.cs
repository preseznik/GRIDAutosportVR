namespace GRIDAutosportVR;

// Keeps %LOCALAPPDATA%\GRIDAutosportVR from growing without end; run in the background when the
// launcher opens. Session folders (sessions\<id>: bridge.log, supervisor.log, diagnostics) and the
// launcher's logs: the newest KeepNewest always stay, others go once older than MaxAge. A session
// folder that still holds a backup of a game file (an .exe or .bin: a VR session staged and not yet
// restored) is never removed. Downloaded update installers go once this launcher is their version
// or newer, and unfinished downloads after a day. Settings, profiles, driving controls and add-ons
// (the cockpit texture pack) are not touched.
internal static class DataCleanup
{
    public const int KeepNewest = 20;
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);
    public sealed record Result(int Sessions, int Logs, int Installers, long Bytes);

    public static Result Run(DateTime nowUtc, string currentVersion)
    {
        var data = LauncherSettings.DataDirectory;
        int sessions = 0, logs = 0, installers = 0;
        long bytes = 0;
        foreach (var folder in Old(Entries(Path.Combine(data, "sessions"), directories: true), nowUtc))
        {
            if (Directory.EnumerateFiles(folder.FullName).Any(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)))
                continue;
            var size = Size((DirectoryInfo)folder);
            if (Remove(() => ((DirectoryInfo)folder).Delete(true))) { ++sessions; bytes += size; }
        }
        foreach (var file in Old(Entries(Installation.LogDirectory, directories: false), nowUtc))
        {
            var size = ((FileInfo)file).Length;
            if (Remove(file.Delete)) { ++logs; bytes += size; }
        }
        var current = ReleaseVersion.Parse(currentVersion);
        foreach (FileInfo file in Entries(Updates.DownloadFolder, directories: false))
        {
            var name = file.Name;
            var installed = name.StartsWith("GRIDAutosportVR-", StringComparison.OrdinalIgnoreCase) && name.EndsWith("-Setup.exe", StringComparison.OrdinalIgnoreCase) &&
                current is not null && ReleaseVersion.Parse(name["GRIDAutosportVR-".Length..^"-Setup.exe".Length]) is { } version && version.CompareTo(current) <= 0;
            var abandoned = name.EndsWith(".part", StringComparison.OrdinalIgnoreCase) && nowUtc - file.LastWriteTimeUtc > TimeSpan.FromDays(1);
            if (!installed && !abandoned) continue;
            var size = file.Length;
            if (Remove(file.Delete)) { ++installers; bytes += size; }
        }
        return new(sessions, logs, installers, bytes);
    }

    // The entries past the newest KeepNewest that are older than MaxAge.
    private static IEnumerable<FileSystemInfo> Old(IEnumerable<FileSystemInfo> entries, DateTime nowUtc) =>
        entries.OrderByDescending(Written).Skip(KeepNewest).Where(e => nowUtc - Written(e) > MaxAge).ToList();

    // A session folder's time is its newest file's.
    private static DateTime Written(FileSystemInfo entry) => entry is DirectoryInfo folder
        ? folder.EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Select(e => e.LastWriteTimeUtc).Append(folder.LastWriteTimeUtc).Max()
        : entry.LastWriteTimeUtc;

    // Plain entries only: a linked folder or file is never followed or removed.
    private static IEnumerable<FileSystemInfo> Entries(string folder, bool directories)
    {
        var info = new DirectoryInfo(folder);
        if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return [];
        try
        {
            return (directories ? info.EnumerateDirectories().Cast<FileSystemInfo>() : info.EnumerateFiles())
                .Where(e => !e.Attributes.HasFlag(FileAttributes.ReparsePoint)).ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }

    private static long Size(DirectoryInfo folder)
    {
        try { return folder.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return 0; }
    }

    private static bool Remove(Action delete)
    {
        try { delete(); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }
}
