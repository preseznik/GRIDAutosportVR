using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace GRIDAutosportVR;

// One shared data folder for all installations. Only a packaged launcher in the selected
// game folder does maintenance. Self-tests run individual passes in isolated fixtures.
internal sealed partial class DataCleanup(string game, DateTime nowUtc, CancellationToken token)
{
    internal const int KeepNewest = 5, KeepDays = 7;
    internal sealed record Result(int Sessions, int Logs, int Downloads, long Bytes);
    private int sessions, logs, downloads;
    private long bytes;
    private string Package => Path.Combine(game, "GRIDAutosportVR");
    private static readonly object Gate = new();
    private static int paused;

    // Drain any short final disposition before starting a supervisor, recovery or a download.
    // The launcher must never lose a race for the session mutex to its own cleanup task.
    internal sealed class Pause : IDisposable
    {
        public Pause() { lock (Gate) ++paused; }
        public void Dispose() { lock (Gate) --paused; }
    }

    internal static async Task WhileOpen(string game, CancellationToken token)
    {
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (BuildInfo.Built == "Development build" || string.IsNullOrEmpty(local) ||
                !LauncherSettings.DataDirectory.Equals(Path.Combine(local, "GRIDAutosportVR"), StringComparison.OrdinalIgnoreCase) ||
                !Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory).Equals(Path.Combine(game, "GRIDAutosportVR"), StringComparison.OrdinalIgnoreCase))
                return;
            while (!token.IsCancellationRequested)
            {
                var delay = TimeSpan.FromMinutes(1);
                try { delay = new DataCleanup(game, DateTime.UtcNow, token).RunIfDue(); }
                catch (Exception error) when (Unavailable(error)) { Debug.WriteLine("Cleanup deferred: " + error.Message); }
                await Task.Delay(delay, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) { Debug.WriteLine("Cleanup stopped: " + error.Message); }
    }

    internal TimeSpan RunIfDue()
    {
        var receipt = Path.Combine(LauncherSettings.DataDirectory, "data-cleanup-v1.json");
        ProfileStore.NoLinks(receipt);
        var remaining = File.GetLastWriteTimeUtc(receipt).AddDays(1) - nowUtc;
        if (remaining > TimeSpan.Zero && remaining <= TimeSpan.FromDays(1)) return remaining;
        var result = Run();
        token.ThrowIfCancellationRequested();
        ProfileStore.NoLinks(receipt);
        LauncherSettings.WriteAtomically(receipt, JsonSerializer.Serialize(result));
        return TimeSpan.FromDays(1);
    }

    internal Result Run()
    {
        ProfileStore.NoLinks(LauncherSettings.DataDirectory);
        ProfileStore.NoLinks(Path.Combine(Package, "package.json"));
        if (!File.Exists(Path.Combine(Package, "package.json")) || !File.Exists(Path.Combine(game, "GRIDAutosport.exe")))
            throw new IOException("Missing game or launcher package.");
        WhenIdle();
        TryCandidate(CleanSessions);
        TryCandidate(CleanProbeLogs);
        TryCandidate(CleanDownloads);
        return new(sessions, logs, downloads, bytes);
    }

    private static bool Unavailable(Exception error) => error is IOException or UnauthorizedAccessException or
        Win32Exception or InvalidDataException or JsonException or InvalidOperationException or ArgumentException or
        KeyNotFoundException or FormatException;

    // A locked, edited or unfamiliar file stays in place. Busy and cancelled passes get no daily receipt.
    internal sealed class Busy : IOException;
    private void TryCandidate(Action action)
    {
        token.ThrowIfCancellationRequested();
        if (Volatile.Read(ref paused) != 0) throw new Busy();
        try { action(); }
        catch (Exception error) when (error is not Busy && Unavailable(error)) { Debug.WriteLine("Cleanup retained file: " + error.Message); }
    }

    private void WhenIdle(Action? commit = null)
    {
        lock (Gate)
        {
            token.ThrowIfCancellationRequested();
            if (paused != 0) throw new Busy();
            var processes = Process.GetProcesses();
            try
            {
                if (processes.Any(p => p.Id != Environment.ProcessId &&
                    (p.ProcessName.ToLowerInvariant() is "gridautosport" or "gridautosport_avx" or "gridautosportvr" or "autosportxrprobe" ||
                     p.ProcessName.StartsWith("GRIDAutosportVR-", StringComparison.OrdinalIgnoreCase) &&
                     p.ProcessName.Contains("Setup", StringComparison.OrdinalIgnoreCase)))) throw new Busy();
            }
            finally { foreach (var process in processes) process.Dispose(); }
            using var mutex = new Mutex(false, Installation.SessionMutex);
            try { if (!mutex.WaitOne(0)) throw new Busy(); } catch (AbandonedMutexException) { }
            try
            {
                if (Path.Exists(Path.Combine(game, Installation.PlayLease)) || Path.Exists(Path.Combine(game, Installation.BenchmarkLease)) ||
                    Path.Exists(Path.Combine(game, "gasxr.dll")) || Path.Exists(Path.Combine(game, "d3d11.dll"))) throw new Busy();
                commit?.Invoke();
            }
            finally { mutex.ReleaseMutex(); }
        }
    }

    // As in GRID2VR, check the resolved path, age and contents on the handle we delete.
    // No reopening by name between verification and deletion. Keep witnesses read-only.
    private static FileStream Open(string path, bool delete = false) => new(OpenHandle(path, delete), FileAccess.Read);

    private static SafeFileHandle OpenHandle(string path, bool delete, bool directory = false)
    {
        ProfileStore.NoLinks(path);
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' ||
            Path.GetFullPath(path) != path) throw new IOException("Noncanonical cleanup path.");
        const uint read = 0x80000000, remove = 0x10000, openReparsePoint = 0x00200000, backupSemantics = 0x02000000;
        var target = @"\\?\" + path;
        // Keep the directory open against renames. Only an empty directory can be removed.
        var share = directory ? FileShare.ReadWrite : delete ? FileShare.None : FileShare.Read;
        var handle = CreateFileW(target, delete ? read | remove : read, (uint)share, IntPtr.Zero,
            (uint)FileMode.Open, openReparsePoint | (directory ? backupSemantics : 0), IntPtr.Zero);
        try
        {
            if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            var final = new StringBuilder(target.Length + 1);
            var length = GetFinalPathNameByHandleW(handle, final, (uint)final.Capacity, 0);
            var attributes = File.GetAttributes(handle);
            if (length == 0 || length >= final.Capacity || !final.ToString().Equals(target, StringComparison.OrdinalIgnoreCase) ||
                attributes.HasFlag(FileAttributes.ReparsePoint) || attributes.HasFlag(FileAttributes.Directory) != directory)
                throw new IOException("Unexpected cleanup path.");
            if (delete && attributes.HasFlag(FileAttributes.ReadOnly)) throw new IOException("Read-only cleanup file.");
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }

    private static void Delete(FileStream file) => Delete(file.SafeFileHandle);

    private static void Delete(SafeFileHandle handle)
    {
        byte delete = 1;
        const int fileDispositionInfo = 4;
        if (!SetFileInformationByHandle(handle, fileDispositionInfo, ref delete, 1))
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder path, uint capacity, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int infoClass, ref byte info, uint size);
}
