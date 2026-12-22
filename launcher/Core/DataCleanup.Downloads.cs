using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GRIDAutosportVR;

internal sealed partial class DataCleanup
{
    // Published GitHub release assets for launchers that did not record download receipts.
    // Normal update checks also supply pins for releases made after this build.
    private sealed record Pin(string Version, long Size, string Sha256, bool Experimental);
    private static readonly ConcurrentDictionary<string, Pin> Installers = LoadInstallers();

    private static ConcurrentDictionary<string, Pin> LoadInstallers()
    {
        using var stream = typeof(DataCleanup).Assembly.GetManifestResourceStream("GRIDAutosportVR.ReleasedInstallers.json")!;
        var pins = JsonSerializer.Deserialize<Pin[]>(stream, JsonSerializerOptions.Web)!;
        return new(pins.ToDictionary(pin => $"GRIDAutosportVR-{pin.Version}-Setup.exe"), StringComparer.Ordinal);
    }

    internal static void Remember(AppRelease release, bool experimental)
    {
        if (release.Installer is { } asset)
            Installers[asset.Name] = new(release.Tag.TrimStart('v'), asset.Size, asset.Sha256, experimental);
    }

    private void CleanDownloads()
    {
        var folder = Updates.DownloadFolder;
        ProfileStore.NoLinks(folder);
        if (!Directory.Exists(folder) || ReleaseVersion.Parse(BuildInfo.Version) is not { } current) return;
        var cutoff = nowUtc.AddDays(-1);
        var held = new List<FileStream>();
        bool? installed = null;
        try
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles().Take(1000))
            {
                if (file.LastWriteTimeUtc >= cutoff || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                var partial = Regex.Match(file.Name, @"\A(.+)\.[0-9a-f]{32}\.part\z");
                if (!Installers.TryGetValue(partial.Success ? partial.Groups[1].Value : file.Name, out var pin)) continue;
                TryCandidate(() =>
                {
                    using var input = Open(file.FullName, delete: true);
                    if (File.GetLastWriteTimeUtc(input.SafeFileHandle) >= cutoff || input.Length > pin.Size) return;
                    if (!partial.Success)
                    {
                        if (ReleaseVersion.Parse(pin.Version) is not { } target || target.CompareTo(current) > 0 ||
                            target == current && pin.Experimental != (BuildInfo.Channel == "Experimental") ||
                            input.Length != pin.Size || !Matches(input, pin.Sha256)) return;
                        if (installed is null)
                        {
                            installed = false; // A missing file can throw. Don't reopen a broken package for each download.
                            installed = VerifyPackage(held);
                        }
                        if (!installed.Value) return;
                    }
                    var size = input.Length;
                    WhenIdle(() => Delete(input));
                    ++downloads;
                    bytes += size;
                });
            }
        }
        finally { foreach (var stream in held) stream.Dispose(); }
    }

    // A filename or a running version alone can't prove an upgrade finished. Check the
    // package built by tools/Package.ps1 and hold its payloads through the last deletion.
    private bool VerifyPackage(List<FileStream> held)
    {
        FileStream Hold(string name)
        {
            var stream = Open(Path.Combine(Package, name));
            held.Add(stream);
            return stream;
        }

        var manifest = Hold("package.json");
        if (manifest.Length > 2 * 1024 * 1024) return false;
        using var doc = JsonDocument.Parse(manifest, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var root = doc.RootElement;
        if (root.GetProperty("schema").GetInt32() != 1 || root.GetProperty("product").GetString() != Branding.Title ||
            root.GetProperty("supportedGame").GetProperty("appId").GetInt32() != 255220 ||
            root.GetProperty("version").GetString() != BuildInfo.Version || root.GetProperty("channel").GetString() != BuildInfo.Channel ||
            root.GetProperty("revision").GetString() != BuildInfo.Revision) return false;
        var files = root.GetProperty("files");
        foreach (var name in new[] { Installation.LauncherName, "renderer/gasxr.dll", "renderer/2014/d3d11.dll",
                     "probe/AutosportXRProbe.exe", "driving_input.dll", "career/unicorn.dll" })
        {
            token.ThrowIfCancellationRequested();
            var file = Hold(name.Replace('/', '\\'));
            if (file.Length is <= 0 or > Updates.MaxInstaller || !Matches(file, files.GetProperty(name).GetString())) return false;
        }
        return true;
    }

    private static bool Matches(Stream input, string? hash) => Convert.ToHexStringLower(SHA256.HashData(input)) == hash;
}
