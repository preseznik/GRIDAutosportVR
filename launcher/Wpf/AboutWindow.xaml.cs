namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Controls;

// Help / About: version and build, links, updates (LauncherUpdates) and the README.
internal sealed partial class AboutWindow : DialogWindow
{
    private readonly LauncherUpdates updates;
    public AppRelease? AvailableUpdate => updates.Available;

    public AboutWindow(string? gameFolder, bool canUpdate, Func<bool, CancellationToken, Task<AppRelease?>>? releaseCheck = null, bool checkNow = true)
    {
        InitializeComponent();
        Logo.Source = Artwork.Logo;
        BuildVersion.Text = BuildInfo.VersionLine; BuildDetails.Text = BuildInfo.BuildLine;
        Developer.Text = Branding.Developer; Description.Text = Branding.Description;
        InstructionText.Document = Markdown.Document(Branding.Instructions(), OpenPage);
        ShowInstructions.Click += (_, _) => HelpTabs.SelectedItem = Instructions;
        foreach (var (label, address) in Branding.Pages)
        {
            var button = new Button { Content = label, Tag = address, Margin = ShowInstructions.Margin };
            button.Click += (_, _) => OpenPage(address);
            Links.Children.Add(button);
        }

        updates = new(gameFolder, canUpdate, releaseCheck) { Confirm = (question, title) => Dialogs.Confirm(question, title), CloseLauncher = () => Application.Current.Shutdown() };
        CheckUpdatesAtStartup.Content = LauncherUpdates.StartupLabel; IncludeExperimental.Content = LauncherUpdates.ExperimentalLabel;
        ReturnToStable.Visibility = LauncherUpdates.OffersStable ? Visibility.Visible : Visibility.Collapsed;
        // Not Click: a screen reader switches without one. Display sets them too, to what is saved already.
        void Switched(CheckBox box, Func<bool> saved, Action<bool> save) { box.Checked += (_, _) => { if (!saved()) save(true); }; box.Unchecked += (_, _) => { if (saved()) save(false); }; }
        Switched(CheckUpdatesAtStartup, () => updates.CheckAtStartup, updates.AtStartup);
        Switched(IncludeExperimental, () => updates.Experimental, async value => await updates.IncludeExperimentalAsync(value));
        CheckUpdates.Click += async (_, _) => await updates.CheckAsync();
        InstallUpdate.Click += async (_, _) => await updates.InstallAsync();
        ReleaseNotes.Click += (_, _) => updates.OpenNotes();
        ReturnToStable.Click += async (_, _) => await updates.ReturnToStableAsync();
        CancelDownload.Click += (_, _) => updates.CancelDownload();
        updates.Changed += Display; Display();
        Loaded += async (_, _) => await updates.StartAsync(checkNow);
    }

    private void OpenPage(string address) { if (Branding.OpenPage(address) is { } problem) Dialogs.Tell(problem, Branding.Title); }

    private void Display()
    {
        CheckUpdatesAtStartup.IsChecked = updates.CheckAtStartup; IncludeExperimental.IsChecked = updates.Experimental;
        UpdateStatus.Text = updates.Status;
        CheckUpdates.IsEnabled = IncludeExperimental.IsEnabled = updates.CanCheck;
        InstallUpdate.IsEnabled = updates.CanInstall; ReleaseNotes.IsEnabled = updates.CanReadNotes; ReturnToStable.IsEnabled = updates.CanReturnToStable;
        DownloadProgress.Visibility = CancelDownload.Visibility = updates.Downloading ? Visibility.Visible : Visibility.Collapsed;
        DownloadProgress.Value = updates.Percent;
    }

    protected override void OnClosed(EventArgs e) { updates.Changed -= Display; updates.Dispose(); base.OnClosed(e); }
}
