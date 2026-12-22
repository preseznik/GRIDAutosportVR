namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Controls;

// Separate careers. Choosing one applies at once, apart from the launcher's settings (CareerList).
internal sealed partial class ProfilePage : LauncherPage
{
    private CareerList careers = new(ProfileService.Open());
    private bool idle;

    public ProfilePage()
    {
        InitializeComponent();
        CareerNote.Note = SettingHelp.CareerNotes; FreshCareerNote.Note = SettingHelp.FreshCareerNotes;
        CareerProfiles.SelectionChanged += (_, _) => { if (!Showing) ShowDetails(); };
        RefreshProfiles.Click += (_, _) => Refresh();
        UseProfile.Click += (_, _) => { if (Current is { CanUse: true } career) Changed(() => careers.Use(career)); };
        CreateProfile.Click += (_, _) => { if (Host.Dialogs.CreateCareer(careers.Store)) Changed(careers.Reload); };
        DeleteProfile.Click += (_, _) => { if (Current is { CanDelete: true } career && Host.Dialogs.Confirm(career.DeleteQuestion, "Delete profile")) Changed(() => careers.Delete(career)); };
    }

    public override string Title => "Profile";
    public override string Top => "Career profiles";
    public override IReadOnlyList<Section> Sections => [];
    public override string Lead => careers.Used;

    private CareerList.Career? Current => CareerProfiles.SelectedItem as CareerList.Career;

    internal void Use(ProfileStore store) { careers = new(store); Refresh(); } // A self-test's, with a Steam account of its own.

    // The saves change while the game runs.
    public override void Refresh() { careers.Reload(); ShowCareers(); }

    private void Changed(Action change) { change(); ShowCareers(); }

    private async void ShowCareers()
    {
        var highlighted = Current?.Id;
        Fill(() => { CareerProfiles.ItemsSource = careers.Careers; CareerProfiles.SelectedItem = careers.Highlight(highlighted); });
        CareerMessage.Text = careers.Message;
        ShowDetails();
        Host.CareerChanged();
        if (await careers.ReadProgressAsync(Host.Launcher.GameFolder)) ShowDetails();
    }

    private void ShowDetails()
    {
        var career = Current;
        Detail(CareerName, career?.Name); Detail(CareerStatus, career?.Status);
        Detail(CareerProgress, career is null ? null : careers.Progress(career));
        Detail(CareerSaved, career?.Saved); Detail(CareerFiles, career?.Files);
        Enable();
    }

    // A row with nothing to say is left out.
    private static void Detail(TextBlock value, string? text)
    {
        value.Text = text;
        ((SettingRow)value.Parent).Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    public override void ShowState(LauncherActions can, Choices choices) { idle = can.ChangeProfile; Enable(); }

    private void Enable()
    {
        CreateProfile.IsEnabled = idle;
        UseProfile.IsEnabled = idle && Current is { CanUse: true };
        DeleteProfile.IsEnabled = idle && Current is { CanDelete: true };
    }
}
