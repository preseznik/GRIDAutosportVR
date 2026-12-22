using System.Text.Json;

namespace GRIDAutosportVR;

// The Profile page without its controls: the careers, which one every launch uses and how far each has
// come. Choosing one applies at once, apart from the launcher's settings.
internal sealed class CareerList(ProfileStore store)
{
    internal sealed record Career(ProfileEntry Entry, bool Active)
    {
        private bool Current => Entry.Id == ProfileStore.CurrentCareer;
        public string Id => Entry.Id;
        public string Name => Entry.Info?.Name ?? (Current ? ProfileStore.CurrentCareerName : "Unavailable profile");
        public bool CanUse => (Entry.Info != null || Current) && !Active;
        public bool CanDelete => Entry.Info != null && !Active && !Current;
        public string Status => Entry.Info?.Status ?? Entry.Error ?? "";
        public string Saved => Entry.Info is not { } info ? "" : info.LastSavedUtc?.ToLocalTime().ToString("g") ?? "Not saved yet";
        public string Files => Entry.Info is not { } info ? "" : $"{info.FileCount} files · {info.Bytes / 1024.0:N1} KiB";
        public string DeleteQuestion => $"Delete profile {Name} and its career saves? This cannot be undone.";
        public override string ToString() => Name + (Active ? " — Active" : "");
    }

    private readonly Dictionary<string, string> progress = []; // By career, once read from its saves.
    private int reading;

    public ProfileStore Store => store;
    public IReadOnlyList<Career> Careers { get; private set; } = [];
    public string Used { get; private set; } = "Used for all launches: " + ProfileStore.CurrentCareerName;
    public string Message { get; private set; } = "";

    // As the window shows them: the one highlighted before, else the active one, else the first.
    public Career? Highlight(string? id) => Careers.FirstOrDefault(career => career.Id == id) ?? Careers.FirstOrDefault(career => career.Active) ?? Careers.FirstOrDefault();

    public void Reload()
    {
        try
        {
            string selected; string? problem = null;
            try { selected = store.SelectedId(); }
            catch (Exception error) when (Expected(error)) { selected = ""; problem = error.Message; }
            Careers = [.. store.List().Select(entry => new Career(entry, entry.Id == selected))];
            var active = Careers.FirstOrDefault(career => career.Active)?.Entry;
            Used = "Used for all launches: " + (active?.Info?.Name ?? "Unavailable profile");
            Message = problem ?? active?.Error ?? "Profile changes apply immediately to the next launch.";
        }
        catch (Exception error) when (Expected(error))
        { Careers = []; Used = "Profile selection unavailable"; Message = error.Message; }
    }

    public void Use(Career career) => Change(() => store.Select(career.Id));
    public void Delete(Career career) => Change(() => store.Delete(career.Id));

    private void Change(Action change)
    {
        try { change(); }
        catch (Exception error) when (Expected(error)) { Message = error.Message; return; }
        Reload();
    }

    private static bool Expected(Exception error) => error is IOException or ArgumentException or UnauthorizedAccessException or JsonException;

    public string Progress(Career career) => career.Entry.Info is not { } info ? ""
        : progress.GetValueOrDefault(career.Id) ?? (info.FileCount == 0 ? "No races yet" : "Reading…");

    // Races completed, from each career's save directory, read off the window's thread; the game folder
    // supplies the save codec. False when there is nothing new to show, or a later reading replaces this one.
    public async Task<bool> ReadProgressAsync(string? gameFolder)
    {
        var folders = new Dictionary<string, string>();
        foreach (var career in Careers.Where(career => career.Entry.Info is { FileCount: > 0 }))
        {
            try { if (store.SaveFolder(career.Id) is { } folder) folders[career.Id] = folder; }
            catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException) { progress[career.Id] = error.Message; }
        }
        if (folders.Count == 0) return false;
        var ticket = ++reading;
        Dictionary<string, (CareerSummary? Summary, string? Error)> read = []; string? failure = null;
        try { read = await Task.Run(() => CareerSaves.Read(folders.Values, gameFolder)); }
        catch (Exception error) { failure = error.Message; }
        if (ticket != reading) return false;
        foreach (var (id, folder) in folders)
            progress[id] = failure is not null ? "Career details unavailable: " + failure
                : !read.TryGetValue(folder, out var result) ? "Career details unavailable"
                : result.Summary?.Text ?? (result.Error is { } error ? "Career details unavailable: " + error : "No races yet");
        return true;
    }
}
