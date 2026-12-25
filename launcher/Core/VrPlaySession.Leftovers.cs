using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace GRIDAutosportVR;

// The VR files a session put in the game folder can stay in use for seconds after the game has
// exited. Windows refuses to delete a program file in use but lets it be renamed, so the restore
// sets such a file aside under a name of its own, puts the original back at once, and the file is
// deleted when Windows releases it: by the launcher window (LauncherController), or before the
// next session.
internal static partial class VrPlaySession
{
    // gasvr-play-<session>.<SHA-256>.old: the name carries the hash the content must still have.
    [GeneratedRegex(@"\Agasvr-play-[0-9a-f]{32}\.(?<hash>[0-9a-f]{64})\.old\z")] private static partial Regex SetAsideName();
    // Up to 0.2.20, File.Replace left the VR executable behind under this name when it was in use.
    [GeneratedRegex(@"\A(?<exe>GRIDAutosport(_avx)?\.exe)~RF[0-9a-f]+\.TMP\z", RegexOptions.IgnoreCase)] private static partial Regex ReplacedName();

    private static string SetAsideFile(string folder, string id, string hash) => Path.Combine(folder, "gasvr-play-" + id + "." + hash + ".old");

    private static bool InUse(Exception error) =>
        error is IOException or UnauthorizedAccessException && (error.HResult & 0xFFFF) is 5 or 32 or 33;

    // Deletes the session files set aside in the game folder whose content is still exactly ours.
    // Returns how many of them Windows still has in use.
    internal static int RemoveLeftovers(string? folder)
    {
        var inUse = 0;
        try
        {
            if (!Installation.GameExists(folder)) return 0;
            foreach (var file in Directory.EnumerateFiles(folder!, "*", SearchOption.TopDirectoryOnly).ToList())
            {
                var name = Path.GetFileName(file);
                var expected = SetAsideName().Match(name) is { Success: true } aside ? aside.Groups["hash"].Value
                    : ReplacedName().Match(name) is { Success: true } replaced
                        ? GameBuilds.All.First(b => b.Executable.Equals(replaced.Groups["exe"].Value, StringComparison.OrdinalIgnoreCase)).VrSha256
                        : null;
                if (expected is null) continue;
                try
                {
                    using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                    if (Convert.ToHexStringLower(SHA256.HashData(input)) == expected) File.Delete(file);
                }
                catch (FileNotFoundException) { }
                catch (Exception error) when (InUse(error)) { ++inUse; }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // Tried again at the next start or session.
        return inUse;
    }
}
