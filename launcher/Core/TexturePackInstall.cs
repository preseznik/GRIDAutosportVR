using System.Net.Http;

namespace GRIDAutosportVR;

// The cockpit texture window without its controls: the pack's download and installation, which can be
// cancelled until the files are put in place.
internal sealed class TexturePackInstall(Func<IProgress<TexturePackProgress>, CancellationToken, Task> install) : IDisposable
{
    // localZip: a copy of the pack's ZIP to install instead of downloading it (checked the same way).
    public TexturePackInstall(CockpitPackCatalog pack, string? localZip) : this(async (progress, token) =>
    {
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GRIDAutosportVR-Launcher");
        await CockpitTexturePack.Install(pack, http, progress, token, localZip);
    }) { }

    public const string Title = "GRID Autosport VR — Cockpit textures";
    private readonly CancellationTokenSource cancellation = new();

    public string Message { get; private set; } = "Preparing cockpit textures…";
    public int Percent { get; private set; }
    public bool Measured { get; private set; } = true; // Percent is known.
    public bool CanCancel { get; private set; } = true;
    public bool Finished { get; private set; }
    public event Action? Changed;

    public async Task<TexturePackResult> RunAsync()
    {
        try { await install(new Progress<TexturePackProgress>(Report), cancellation.Token); return new(false); }
        catch (OperationCanceledException) { return new(true); }
        catch (Exception error) { return new(false, error.Message); }
        finally { Finished = true; }
    }

    private void Report(TexturePackProgress update)
    {
        if (Finished) return;
        (Message, Percent, Measured) = (update.Message, Math.Clamp(update.Percent, 0, 100), update.CanCancel);
        CanCancel = update.CanCancel && !cancellation.IsCancellationRequested;
        Changed?.Invoke();
    }

    public void Cancel()
    {
        if (!CanCancel) return;
        cancellation.Cancel(); CanCancel = false; Message = "Cancelling download…";
        Changed?.Invoke();
    }

    public void Dispose() => cancellation.Dispose();
}
