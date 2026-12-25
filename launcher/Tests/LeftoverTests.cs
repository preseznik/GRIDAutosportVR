using System.Runtime.InteropServices;

namespace GRIDAutosportVR;

// Session files Windows still has in use when the game files are restored (VrPlaySession.Leftovers.cs).
internal static class LeftoverTests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern IntPtr LoadLibraryExW(string file, IntPtr reserved, uint flags);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool FreeLibrary(IntPtr module);

    // Loads a program file as Windows does for a running game (LOAD_LIBRARY_AS_IMAGE_RESOURCE, any
    // architecture, without running it): it cannot be deleted until this is disposed.
    private sealed class Loaded : IDisposable
    {
        private IntPtr module;
        public Loaded(string file, Action<bool, string> check)
        {
            module = LoadLibraryExW(file, IntPtr.Zero, 0x20);
            check(module != IntPtr.Zero, "load " + file + ": " + Marshal.GetLastWin32Error());
            var refused = false;
            try { File.Delete(file); } catch (UnauthorizedAccessException) { refused = true; }
            check(refused && File.Exists(file), "a loaded file cannot be deleted");
        }
        public void Dispose() { if (module != IntPtr.Zero) FreeLibrary(module); module = IntPtr.Zero; }
    }

    private static string[] Names(string game) => Directory.EnumerateFiles(game).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal).ToArray();
    private static string Aside(string id, string file) => "gasvr-play-" + id + "." + GameBuilds.CachedHash(file) + ".old";

    // The renderer beside an unchanged executable (d3d11.dll), in use after the game has exited.
    internal static void Renderer(string game, GameBuild build, Action<bool, string> check)
    {
        var before = Names(game);
        var renderer = Path.Combine(LauncherSettings.DataDirectory, "leftover-renderer.dll");
        File.Copy(Path.Combine(Environment.SystemDirectory, "version.dll"), renderer, true);
        var staged = Path.Combine(game, build.BridgeFile);
        const string id = "00112233445566778899aabbccddeeff", next = "ffeeddccbbaa99887766554433221100";
        VrPlaySession.Stage(game, renderer, id, build: build);
        using (new Loaded(staged, check))
        {
            check(VrPlaySession.Recover(game) && !File.Exists(staged) && !Installation.SessionPending(game), "restored at once while the renderer is in use");
            check(Names(game).SequenceEqual(before.Append(Aside(id, renderer)).Order(StringComparer.Ordinal)), "set aside: " + string.Join(", ", Names(game)));
            check(VrPlaySession.RemoveLeftovers(game) == 1, "still in use");
            // The next session does not have to wait for it.
            VrPlaySession.Stage(game, renderer, next, build: build);
            check(VrPlaySession.Recover(game) && !File.Exists(staged), "another session while the first renderer is in use");
        }
        // Only a file that still has the content its name states is ours to delete.
        var changed = Path.Combine(game, "gasvr-play-" + next + "." + new string('0', 64) + ".old");
        File.WriteAllBytes(changed, [1]);
        check(VrPlaySession.RemoveLeftovers(game) == 0 && Names(game).SequenceEqual(before.Append(Path.GetFileName(changed)).Order(StringComparer.Ordinal)),
              "released file deleted, another kept: " + string.Join(", ", Names(game)));
        File.Delete(changed);

        // A program that has the file open without sharing it (a virus scan) is waited for.
        VrPlaySession.Stage(game, renderer, id, build: build);
        var open = new FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.Read);
        var release = Task.Run(async () => { await Task.Delay(500); open.Dispose(); });
        check(VrPlaySession.Recover(game) && Names(game).SequenceEqual(before), "waited for: " + string.Join(", ", Names(game)));
        release.Wait();
        File.Delete(renderer);
    }

    // The Steam build's VR executable and renderer, both in use; and the copies versions up to 0.2.20 left.
    internal static void Executable(string game, string bridge, Action<bool, string> check)
    {
        var before = Names(game);
        var executable = Path.Combine(game, GameBuilds.Steam.Executable);
        const string id = "00112233445566778899aabbccddeeff";
        VrPlaySession.Stage(game, bridge, id);
        var older = Path.Combine(game, "GRIDAutosport_avx.exe~RF648e9a33.TMP");
        File.Copy(executable, older);
        using (new Loaded(executable, check))
        {
            check(VrPlaySession.Recover(game) && GameBuilds.CachedHash(executable) == GameBuilds.Steam.StockSha256, "the original executable is back while the VR copy is in use");
            check(Names(game).SequenceEqual(before.Append("gasvr-play-" + id + "." + GameBuilds.Steam.VrSha256 + ".old").Order(StringComparer.Ordinal)),
                  "the VR copy is set aside and an older one deleted: " + string.Join(", ", Names(game)));
        }
        File.Copy(executable, older); // The original executable under that name is not ours.
        check(VrPlaySession.RemoveLeftovers(game) == 0 && Names(game).SequenceEqual(before.Append(Path.GetFileName(older)).Order(StringComparer.Ordinal)),
              "released: " + string.Join(", ", Names(game)));
        File.Delete(older);
    }
}
