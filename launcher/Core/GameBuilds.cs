using System.Security.Cryptography;

namespace GRIDAutosportVR;

// The GRID Autosport builds GRID Autosport VR supports (bridge/game_build.h has the bridge's side).
// Steam: the 2019 update, which runs GRIDAutosport_avx.exe through Steam. Classic 2014:
// GRIDAutosport.exe 1.0.103.1840 linked 2014-11-03 (17,478,656 bytes), the same game version
// built earlier; it starts directly, in any folder, with -noavx (otherwise, on an AVX processor, it
// hands over to a GRIDAutosport_avx.exe beside it).
// A registered Steam session stages the executable with its d3d11.dll import renamed to gasxr.dll,
// plus renderer\gasxr.dll, and restores it afterwards. Direct launches leave the executable unchanged
// and stage renderer\2014\d3d11.dll as the game folder's d3d11.dll (bridge/d3d11_proxy.cpp), which
// Windows loads before the system's: some copies of the 2014 build refuse to start a changed
// executable. VrSha256 is the renamed-import executable (Steam sessions; older 2014 sessions).
// PeTimestamp / PeImageSize: the PE header the bridge recognises the build by (bridge/game_build.cpp).
// Modified: a copy whose file differs from the supported one but whose PE header matches it
// (GameBuilds.Detect); not tested, run unchanged with the renderer as d3d11.dll.
internal sealed record GameBuild(string Id, string Label, string Executable, string StockSha256, string VrSha256, int ImportNameOffset,
    bool ThroughSteam, string BackupName, string[] Arguments, string BridgeFile = "gasxr.dll", string RendererFile = "gasxr.dll",
    uint PeTimestamp = 0, uint PeImageSize = 0, bool Modified = false)
{
    public string ProcessName => Path.GetFileNameWithoutExtension(Executable);
    // The bridge loads as the game folder's d3d11.dll; the executable is never changed.
    public bool ProxyBridge => BridgeFile == "d3d11.dll";
}

internal static class GameBuilds
{
    public static readonly GameBuild Steam = new("steam", "Steam version", "GRIDAutosport_avx.exe",
        "c88929ba8ed5327799fb6f57dc7889b2f5e8baec47b92832038af913ff54fc48", "9d3e8f9a36571e20707187f1da86967201ab74e72f9f72e8ec446f01dbe59856",
        0xE0C23C, true, "original-avx.exe", [], PeTimestamp: 0x5C8007D1, PeImageSize: 0x1083000);
    public static readonly GameBuild Classic2014 = new("2014", "2014 version (GRIDAutosport.exe)", "GRIDAutosport.exe",
        "23d863f970a454ba52d66f7c22a296428bd0047781ecede1baa9f0d9211616f9", "e4e3983a33b2fa1ed277d48dc61f2672f6e2460600612aced1672a0161afce9e",
        0xF3CE1A, false, "original-game.exe", ["-noavx"], "d3d11.dll", @"2014\d3d11.dll", 0x5457B003, 0x11D2000);
    public static readonly GameBuild[] All = [Steam, Classic2014];
    // Same stock AVX file and verification hashes. Only the launch and renderer change.
    public static readonly GameBuild DirectSteam = Steam with
    {
        Id = "steam-direct", Label = "standalone copy of the Steam version", ThroughSteam = false,
        BridgeFile = Classic2014.BridgeFile, RendererFile = Classic2014.RendererFile,
    };
    private const string ModifiedSuffix = "-modified";

    // Leases written before builds were recorded are Steam sessions. A modified copy's lease
    // records its executable's hash at staging (executableHash).
    public static GameBuild ById(string? id, string? executableHash = null)
    {
        if (id == DirectSteam.Id) return DirectSteam;
        if (id is not null && id.EndsWith(ModifiedSuffix, StringComparison.Ordinal) && executableHash is not null &&
            All.FirstOrDefault(b => b.Id + ModifiedSuffix == id) is { } supported)
            return ModifiedCopy(supported, executableHash);
        return All.FirstOrDefault(b => b.Id == id) ?? Steam;
    }

    // The supported build installed in a folder (its stock or staged VR executable), or null. Failing
    // that, a modified copy of one: its file differs (a patched or repackaged executable) but its PE
    // header has the supported build's link time and image size, which is how the VR renderer
    // recognises the build; the renderer still checks the code at every place it hooks before it
    // changes anything.
    public static GameBuild? Detect(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return null;
        foreach (var build in All)
        {
            var hash = CachedHash(Path.Combine(folder, build.Executable));
            if (hash == build.StockSha256 || hash == build.VrSha256) return build;
        }
        foreach (var build in All)
        {
            var path = Path.Combine(folder, build.Executable);
            if (PeHeader(path) is var (stamp, size) && stamp == build.PeTimestamp && size == build.PeImageSize && CachedHash(path) is { } hash)
                return ModifiedCopy(build, hash);
        }
        return null;
    }

    // Modified executables always start directly, even in a registered Steam library.
    private static GameBuild ModifiedCopy(GameBuild supported, string hash) => supported with
    {
        Id = supported.Id + ModifiedSuffix, Label = "modified copy of the " + supported.Label, StockSha256 = hash, VrSha256 = "",
        ThroughSteam = false, BridgeFile = Classic2014.BridgeFile, RendererFile = Classic2014.RendererFile, Modified = true,
    };

    // The executable's PE link time and image size, or null when it is not a 32-bit PE file.
    internal static (uint Timestamp, uint ImageSize)? PeHeader(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var head = new byte[4096];
            var read = stream.Read(head, 0, head.Length);
            if (read < 0x40 || head[0] != 'M' || head[1] != 'Z') return null;
            var pe = BitConverter.ToInt32(head, 0x3C);
            if (pe < 0x40 || pe + 0x58 > read || BitConverter.ToUInt32(head, pe) != 0x4550 || BitConverter.ToUInt16(head, pe + 4) != 0x14C ||
                BitConverter.ToUInt16(head, pe + 0x18) != 0x10B) return null;
            return (BitConverter.ToUInt32(head, pe + 8), BitConverter.ToUInt32(head, pe + 0x18 + 0x38));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    // Executables are hashed once per size and write time: the launcher asks often.
    private static readonly Dictionary<string, (long Length, DateTime Written, string Hash)> hashes = new(StringComparer.OrdinalIgnoreCase);
    internal static string? CachedHash(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) return null;
            lock (hashes)
                if (hashes.TryGetValue(file.FullName, out var known) && known.Length == file.Length && known.Written == file.LastWriteTimeUtc) return known.Hash;
            string hash;
            using (var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                hash = Convert.ToHexStringLower(SHA256.HashData(stream));
            lock (hashes) hashes[file.FullName] = (file.Length, file.LastWriteTimeUtc, hash);
            return hash;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }
}
