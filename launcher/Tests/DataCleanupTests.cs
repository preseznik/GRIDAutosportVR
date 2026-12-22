using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GRIDAutosportVR;

internal static class DataCleanupTests
{
    internal static void Run(string data, Action<bool, string?> check)
    {
        var root = Path.Combine(data, "cleanup");
        LauncherSettings.UseDataDirectory(root);
        try { Exercise(root, check); }
        finally { LauncherSettings.UseDataDirectory(data); }
    }

    private static void Exercise(string root, Action<bool, string?> check)
    {
        var now = DateTime.UtcNow;
        var old = now.AddDays(-60);
        var game = Path.Combine(root, "game");
        var package = Path.Combine(game, "GRIDAutosportVR");
        var receipt = Path.Combine(root, "data-cleanup-v1.json");
        DataCleanup.Result Sweep() => new DataCleanup(game, now, default).Run();
        string Write(string folder, string name, string text, DateTime? time = null)
        {
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
            File.SetLastWriteTimeUtc(path, time ?? old);
            return path;
        }

        Write(game, "GRIDAutosport.exe", "game");
        var payloads = new[] { "GRIDAutosportVR.exe", "renderer/gasxr.dll", "renderer/2014/d3d11.dll",
            "probe/AutosportXRProbe.exe", "driving_input.dll", "career/unicorn.dll" };
        var files = payloads.ToDictionary(name => name, name => CockpitTexturePack.Sha256(Write(package, name, name)));
        var manifest = Write(package, "package.json", JsonSerializer.Serialize(new
        {
            schema = 1, product = Branding.Title, supportedGame = new { appId = 255220 }, version = BuildInfo.Version,
            channel = BuildInfo.Channel, revision = BuildInfo.Revision, files
        }));

        const string probeHeader = "architecture=Win32 mode=query\n";
        for (int i = 0; i < 7; ++i)
            Write(Installation.LogDirectory, $"openxr-20260101-120000-{i:000}.log", probeHeader, now.AddDays(-8 - i));
        var unrelated = Write(Installation.LogDirectory, "notes.txt", "keep");
        var edited = Write(Installation.LogDirectory, "launch-openxr-20260101-120000-123.log", "my log");

        string Session(int days, string? extra = null, bool restored = true, string? name = null, string? digest = null)
        {
            var folder = Path.Combine(Installation.SessionDirectory, name ?? Guid.NewGuid().ToString("N"));
            var end = now.AddDays(-days);
            var log = $"{end.AddMinutes(-2):O} Staged verified bridge.\n";
            if (restored) log += $"{end:O} Restored and verified stock {GameBuilds.Steam.Executable} {digest ?? GameBuilds.Steam.StockSha256}.\n";
            Write(folder, "supervisor.log", log, end);
            Write(folder, "bridge.log", "trace", end.AddMinutes(-1));
            Write(folder, "cockpit-textures.log", "details", end.AddMinutes(-1));
            if (extra != null) Write(folder, extra, "preserve", end);
            Directory.SetLastWriteTimeUtc(folder, end);
            return folder;
        }

        var newest = Enumerable.Range(8, 5).Select(days => Session(days)).ToArray();
        var candidate = Session(13, "session-hardware-settings.xml");
        var locked = Session(14);
        var last = Session(15);
        var changed = Session(16);
        File.SetLastWriteTimeUtc(Path.Combine(changed, "bridge.log"), now.AddDays(-10));
        var protectedRuns = new[] { last, changed, Session(53, "original-input-0.xml"), Session(53, "original-hardware-settings.xml"),
            Session(53, "original-avx.exe"), Session(53, "original-flow.bin"), Session(53, "session.id"),
            Session(53, "nested/backup.xml"), Session(53, "player.txt"), Session(53, "player.zip"),
            Session(53, restored: false), Session(53, name: "unrelated"), Session(53, digest: new string('0', 64)) };
        Write(root, "vr-launch.json", JsonSerializer.Serialize(new VrLaunchStatus(1, old, "running", "game", Path.GetFileName(last))));
        check(Installation.LatestLogs() == last, "Open logs follows the recorded session");
        bool Deferred()
        {
            try { new DataCleanup(game, now, default).RunIfDue(); return false; }
            catch (DataCleanup.Busy) { return !File.Exists(receipt); }
        }
        using (new DataCleanup.Pause()) check(Deferred(), "launch/download pauses cleanup");
        foreach (var marker in new[] { Installation.PlayLease, Installation.BenchmarkLease, "gasxr.dll", "d3d11.dll" })
        {
            var path = Write(game, marker, "active");
            check(Deferred(), "recovery guard " + marker);
            File.Delete(path);
        }
        using (var mutex = new Mutex(false, Installation.SessionMutex))
        {
            if (!mutex.WaitOne(0)) throw new IOException("Session mutex unavailable.");
            try { check(Task.Run(Deferred).GetAwaiter().GetResult(), "active supervisor defers cleanup"); }
            finally { mutex.ReleaseMutex(); }
        }
        bool Intact(string folder) => File.Exists(Path.Combine(folder, "bridge.log")) &&
            File.Exists(Path.Combine(folder, "supervisor.log")) && File.Exists(Path.Combine(folder, "cockpit-textures.log"));
        using (File.Open(Path.Combine(locked, "cockpit-textures.log"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = Sweep();
            check(result is { Sessions: 1, Logs: 2, Downloads: 0, Bytes: > 0 } && Intact(locked), "cleanup without updates " + result);
        }
        check(newest.All(Intact) && protectedRuns.All(Intact) && !Directory.Exists(candidate), "keep the newest five and protect recovery files");
        check(File.Exists(unrelated) && File.Exists(edited), "retain unrelated files");
        check(Sweep().Sessions == 1 && !Directory.Exists(locked), "unlocked session eligible on retry");

        // More than five recent sessions stay, including the exact seven-day boundary.
        var recent = Enumerable.Range(0, 8).Select(days => Session(days)).ToArray();
        for (int i = 0; i < 6; ++i)
            Write(Installation.LogDirectory, $"launch-openxr-20260102-120000-{i + 1}.log", probeHeader, now.AddDays(-i));
        var boundary = Write(Installation.LogDirectory, "eye-test-20260102-120000-456.log", "architecture=Win32 mode=session\r\n", now.AddDays(-7));
        var oldEyeTest = Write(Installation.LogDirectory, "eye-test-20260101-120000-456.log", "architecture=Win32 mode=session\r\n");
        var mixed = Sweep();
        check(mixed.Logs == 6 && File.Exists(boundary) && !File.Exists(oldEyeTest), "mixed recent and expired probe logs");
        check(mixed.Sessions == 5 && recent.All(Intact) && protectedRuns.All(Intact) && !newest.Any(Directory.Exists) &&
            !Directory.EnumerateFiles(Installation.SessionDirectory, "runtime-logs.zip", SearchOption.AllDirectories).Any(),
            "delete expired sessions without archiving and keep seven days");

        const string content = "test installer";
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
        string Download(string version, bool preview)
        {
            var name = $"GRIDAutosportVR-{version}-Setup.exe";
            var uri = new Uri(Branding.Repository + "/releases/tag/v" + version);
            DataCleanup.Remember(new("v" + version, ReleaseVersion.Parse(version)!, uri, new(name, uri, content.Length, hash)), preview);
            return Write(Updates.DownloadFolder, name, content);
        }
        var stable = Download("0.0.1", false);
        var newer = Download("99.0.0", true);
        var current = Download(BuildInfo.Version, BuildInfo.Channel != "Experimental");
        var modified = Download("0.0.2", true);
        Write(Updates.DownloadFolder, Path.GetFileName(modified), new string('z', content.Length));
        var unknown = Write(Updates.DownloadFolder, "GRIDAutosportVR-0.0.3-Setup.exe", content);
        var suffix = "." + Guid.NewGuid().ToString("N") + ".part";
        var partial = Write(Updates.DownloadFolder, Path.GetFileName(newer) + suffix, "half");
        var fresh = Download("0.0.4", true);
        File.SetLastWriteTimeUtc(fresh, now.AddHours(-23));
        var ignored = new[] { newer, modified, unknown, fresh, Write(Updates.DownloadFolder, "other" + suffix, "half"),
            Write(Updates.DownloadFolder, Path.GetFileName(newer) + ".1.part", "half"),
            Write(Updates.DownloadFolder, Path.GetFileName(stable) + suffix, "fresh", now.AddDays(-1)),
            Write(Updates.DownloadFolder, Path.GetFileName(current) + suffix, content + "too large") };
        Write(package, "renderer/gasxr.dll", "damaged");
        check(Sweep().Downloads == 1 && !File.Exists(partial) && File.Exists(stable), "known abandoned partial only, broken package");
        Write(package, "renderer/gasxr.dll", "renderer/gasxr.dll");
        using (File.Open(stable, FileMode.Open, FileAccess.Read, FileShare.None))
            check(Sweep().Downloads == 0 && File.Exists(current), "in-use installer and same version on different channel");
        check(Sweep().Downloads == 1 && !File.Exists(stable) && ignored.All(File.Exists), "only verified installed releases");
        Download(BuildInfo.Version, BuildInfo.Channel == "Experimental");
        new DataCleanup(game, now, default).RunIfDue();
        check(!File.Exists(current) && JsonSerializer.Deserialize<DataCleanup.Result>(File.ReadAllText(receipt))?.Downloads == 1, "daily receipt and current version");
        Download("0.0.1", false);
        new DataCleanup(game, now.AddHours(1), default).RunIfDue();
        check(File.Exists(stable) && File.Exists(manifest), "daily throttle");
        check(Sweep().Downloads == 1 && Sweep() == new DataCleanup.Result(0, 0, 0, 0), "cleanup is idempotent");
    }
}
