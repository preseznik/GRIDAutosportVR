using System.Globalization;
using System.Text.RegularExpressions;

namespace GRIDAutosportVR;

internal sealed partial class DataCleanup
{
    private DateTime Cutoff => nowUtc.AddDays(-KeepDays);

    private void CleanProbeLogs()
    {
        var folder = Installation.LogDirectory;
        ProfileStore.NoLinks(folder);
        if (!Directory.Exists(folder)) return;
        var files = new DirectoryInfo(folder).EnumerateFiles().Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
            Regex.IsMatch(f.Name, @"\A(?:(?:openxr|eye-test)-[0-9]{8}-[0-9]{6}-[0-9]{3}|launch-openxr-[0-9]{8}-[0-9]{6}-[1-9][0-9]{0,9})\.log\z"));
        foreach (var file in files.OrderByDescending(f => f.LastWriteTimeUtc).Skip(KeepNewest))
        {
            if (file.LastWriteTimeUtc >= Cutoff) continue;
            TryCandidate(() =>
            {
                using var input = Open(file.FullName, delete: true);
                if (input.Length > 1024 * 1024 || File.GetLastWriteTimeUtc(input.SafeFileHandle) >= Cutoff) return;
                using var reader = new StreamReader(input);
                var mode = file.Name.StartsWith("eye-test-", StringComparison.Ordinal) ? "session" : "query";
                if (reader.ReadLine() != "architecture=Win32 mode=" + mode) return;
                var size = input.Length;
                WhenIdle(() => Delete(input));
                ++logs;
                bytes += size;
            });
        }
    }

    private void CleanSessions()
    {
        var folder = Installation.SessionDirectory;
        ProfileStore.NoLinks(folder);
        if (!Directory.Exists(folder)) return;
        var latest = VrLaunchStatus.LastSessionId();
        var runs = new DirectoryInfo(folder).EnumerateDirectories()
            .Where(d => !d.Attributes.HasFlag(FileAttributes.ReparsePoint) && Regex.IsMatch(d.Name, @"\A[0-9a-f]{32}\z"))
            .Select(d => new FileInfo(Path.Combine(d.FullName, "supervisor.log")))
            .Where(f => f.Exists && !f.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .OrderByDescending(f => f.LastWriteTimeUtc).Skip(KeepNewest);
        foreach (var supervisor in runs)
        {
            if (supervisor.LastWriteTimeUtc >= Cutoff || supervisor.Directory!.Name == latest) continue;
            TryCandidate(() => RemoveSession(supervisor.Directory!));
        }
    }

    private static bool Recorded(string line, out DateTime utc) =>
        DateTime.TryParseExact(line.Split(' ', 2)[0], "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out utc) &&
        utc.Kind == DateTimeKind.Utc;

    // Lock every file before removing any. Recovery markers, original files (including XML),
    // links, subdirectories and anything outside the known session output keep the whole run.
    private void RemoveSession(DirectoryInfo run)
    {
        using var folder = OpenHandle(run.FullName, delete: true, directory: true);
        if (File.GetLastWriteTimeUtc(folder) >= Cutoff) return;
        using var supervisor = Open(Path.Combine(run.FullName, "supervisor.log"), delete: true);
        if (supervisor.Length > 256 * 1024 || File.GetLastWriteTimeUtc(supervisor.SafeFileHandle) >= Cutoff) return;
        using var reader = new StreamReader(supervisor);
        var lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length < 2 || !Recorded(lines[0], out var start) || !Recorded(lines[^1], out var end) ||
            start > end || end >= Cutoff || !lines.Any(line => line.Contains(" Staged verified ", StringComparison.Ordinal))) return;
        var restored = lines[^1].Split(' ', 2).Last();
        if (restored != $"Restored and verified stock AVX {GameBuilds.Steam.StockSha256}." &&
            !GameBuilds.All.Any(b => restored == $"Restored and verified stock {b.Executable} {b.StockSha256}.")) return;

        var files = new List<FileStream>();
        try
        {
            foreach (var entry in run.EnumerateFileSystemInfos())
            {
                if (entry is not FileInfo || entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
                if (entry.Name == "supervisor.log") continue;
                if (entry.Name is not ("bridge.log" or "cockpit-textures.log" or "performance.json" or
                    "session-hardware-settings.xml" or VrPlaySession.ProfileStorageRequest or VrPlaySession.ProfileStorageReceipt or
                    OpenXrRuntimes.SessionFile or VrApiLayers.SessionFile or PanelWheel.StateFile or
                    DeviceRecenter.RequestFile or DeviceRecenter.FlatRequestFile)) return;
                var file = Open(entry.FullName, delete: true);
                files.Add(file);
                var written = File.GetLastWriteTimeUtc(file.SafeFileHandle);
                if (written < start || written > end || file.Length > 16 * 1024 * 1024) return;
            }

            WhenIdle(() =>
            {
                if (run.Name == VrLaunchStatus.LastSessionId() || run.EnumerateFileSystemInfos().Count() != files.Count + 1) return;
                // Keep the restoration evidence until the other files are gone. Never recurse.
                foreach (var file in files.Append(supervisor))
                {
                    var size = file.Length;
                    Delete(file);
                    file.Dispose();
                    bytes += size;
                }
                Delete(folder);
                ++sessions;
            });
        }
        finally { foreach (var file in files) file.Dispose(); }
    }
}
