namespace GRIDAutosportVR.Wpf;

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

// The new launcher window: the rail with the pages, the page, what the next launch will do, and the
// bar with the status and the actions. What it can do and say comes from LauncherController.
internal sealed partial class ModernWindow : Window
{
    // Below these widths the next launch moves under the page, and the rail shows symbols only.
    private const double SideWidth = 1060, RailWidth = 880;
    private const int DefaultWidth = 1180, DefaultHeight = 780;

    private readonly LauncherController launcher;
    private readonly ISettingsPage[] pages;
    private readonly NextLaunchPanel nextLaunch = new();
    private readonly Dictionary<ISettingsPage, (RadioButton Page, StackPanel Sections)> rail = [];
    private ISettingsPage page;
    private Choices shown = new();          // Last applied. A setting without an editor keeps its value here.
    private LauncherWindow preferences = new();
    private Action? attention;
    private bool closed, narrow;

    internal ModernWindow(string? folder, string? probe, string? renderer)
    {
        // Until the dispatcher runs there is no synchronization context, and in a self-test it is
        // Windows Forms': the launcher's awaits must come back to this window's thread.
        if (SynchronizationContext.Current is not DispatcherSynchronizationContext) SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher));
        InitializeComponent();
        Icon = Artwork.Icon; Logo.Source = Artwork.Logo;
        Version.Text = $"{BuildInfo.Version} {BuildInfo.Channel}";
        pages = [new SessionPage(), new LaterPage("Graphics"), new LaterPage("Controls"), new LaterPage("Settings"), new LaterPage("Profile")];
        page = pages[0];
        preferences = LauncherSettings.LoadWindow();
        SideHost.Child = nextLaunch;
        BuildRail();
        OpenAsSaved();
        launcher = new(this, folder, probe, renderer);
        ConnectActions();
        launcher.Open();
        ShowPage(page);
        ShowSavedState();
    }

    internal LauncherController Launcher => launcher;
    private Choices Current => pages.Aggregate(shown, (choices, each) => each.Apply(choices));

    private void ConnectActions()
    {
        foreach (var each in pages) each.Edited += launcher.ChoiceEdited;
        LaunchVr.Click += async (_, _) => await launcher.LaunchVrAsync();
        LaunchDesktop.Click += async (_, _) => await launcher.LaunchDesktopAsync();
        EndSession.Click += async (_, _) => await launcher.EndSessionAsync();
        SaveSettings.Click += (_, _) => launcher.SaveChoices(true);
        OpenLogs.Click += (_, _) => launcher.OpenLogs();
        AttentionAction.Click += (_, _) => attention?.Invoke();
        nextLaunch.Refresh += async () => await launcher.CheckHeadsetAsync(false);
        HelpAbout.Click += (_, _) => ShowAbout();
        Minimize.Click += (_, _) => WindowState = WindowState.Minimized;
        Maximize.Click += (_, _) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        CloseWindow.Click += (_, _) => Close();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F1) { e.Handled = true; ShowAbout(); } };
        PageScroll.ScrollChanged += (_, _) => ShowSectionInView();
        SizeChanged += (_, _) => Arrange();
        StateChanged += (_, _) => FitMaximized();
        Activated += (_, _) => { launcher.ReloadHudPlacement(); ShowCareer(); };
        ContentRendered += Opened;
    }

    private async void Opened(object? sender, EventArgs e)
    {
        await launcher.RefreshCockpitTexturesAsync();
        if (!MainForm.SelfTesting) await launcher.StartAsync();
    }

    private void ShowAbout()
    {
        using var about = new AboutForm(launcher.GameFolder, !launcher.Busy);
        about.ShowDialog(new FormsOwner(this));
    }

    private void ChooseGame()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Select your GRID Autosport folder" };
        if (launcher.GameFolder is { } current) dialog.InitialDirectory = current;
        if (dialog.ShowDialog(this) == true) launcher.ChooseGame(dialog.FolderName);
    }

    // ==== Rail and pages ====

    private void BuildRail()
    {
        // Symbols of Segoe Fluent Icons / Segoe MDL2 Assets: flag, display, game controller, gear, contact.
        string[] symbols = ["\uE7C1", "\uE7F4", "\uE7FC", "\uE713", "\uE77B"];
        var collapsed = preferences.Collapsed();
        foreach (var (each, symbol) in pages.Zip(symbols))
        {
            var button = new RadioButton { Name = "Page" + each.Title, Content = each.Title, Tag = symbol, ToolTip = each.Title };
            ToolTipService.SetIsEnabled(button, false); // Only in the narrow rail.
            button.Checked += (_, _) => ShowPage(each);
            var sections = new StackPanel { Margin = new Thickness(0, 0, 0, 6), Visibility = Visibility.Collapsed };
            sections.SetResourceReference(Panel.BackgroundProperty, "Bg");
            // The page's own top comes first, under the page's name.
            if (each.Sections.Count > 0) sections.Children.Add(Jump(each.Title, () => PageScroll.ScrollToTop()));
            foreach (var section in each.Sections)
            {
                sections.Children.Add(Jump(section.Title, () => ShowSection(section)));
                section.IsOpen = !collapsed.Contains(section.Title);
                section.IsOpenChanged += () => preferences = preferences.WithCollapsed(section.Title, !section.IsOpen);
            }
            rail[each] = (button, sections);
            Pages.Children.Add(button); Pages.Children.Add(sections);
        }
        LauncherView.Fill([("simple", "Simple"), ("advanced", "Advanced")]);
        LauncherView.Pick("advanced");
        LauncherView.IsEnabled = false; // Simple's Quick start page comes with the other pages.
        LauncherView.ToolTip = "The Simple view is not in this launcher yet.";

        Button Jump(string title, Action go)
        {
            var button = new Button { Content = title };
            button.SetResourceReference(StyleProperty, "PageSection");
            button.Click += (_, _) => { go(); MarkSection(title); };
            return button;
        }
    }

    internal void ShowPage(ISettingsPage next)
    {
        page = next;
        foreach (var (each, (button, sections)) in rail)
        {
            button.IsChecked = each == page;
            sections.Visibility = each == page && !narrow ? Visibility.Visible : Visibility.Collapsed;
        }
        PageTitle.Text = page.Title;
        PageHost.Content = page.Body;
        PageScroll.ScrollToTop();
        MarkSection(page.Title);
        ShowState();
    }

    private void ShowSection(Section section)
    {
        section.IsOpen = true;
        PageScroll.UpdateLayout();
        PageScroll.ScrollToVerticalOffset(section.TranslatePoint(new Point(), PageMargin).Y);
    }

    // The section at the top of the view, or a later one that a click could not bring that far up.
    private void ShowSectionInView()
    {
        if (page.Sections.Count == 0) return;
        var last = page.Sections.LastOrDefault(section => section.TranslatePoint(new Point(), PageScroll).Y <= 60);
        MarkSection(last?.Title ?? page.Title);
    }

    private void MarkSection(string title)
    {
        foreach (var button in rail[page].Sections.Children.OfType<Button>())
        {
            var now = (string)button.Content == title;
            button.Tag = now ? "now" : null;
            AutomationProperties.SetItemStatus(button, now ? "Current section" : "");
        }
    }

    // ==== Layout ====

    private void Arrange()
    {
        var side = ActualWidth >= SideWidth;
        narrow = ActualWidth < RailWidth;
        if (side == (SideHost.Child is null))
        {
            SideHost.Child = Below.Child = null;
            (side ? SideHost : Below).Child = nextLaunch;
        }
        Side.Visibility = side ? Visibility.Visible : Visibility.Collapsed;
        Below.Visibility = side ? Visibility.Collapsed : Visibility.Visible;

        RailColumn.Width = new GridLength(narrow ? 52 : 212);
        Logo.Width = narrow ? 40 : ActualHeight < 700 ? 76 : 112;
        Logo.Margin = narrow ? new(0, 8, 0, 8) : new(0, 14, 0, 10);
        LauncherView.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
        RailFoot.Margin = new(narrow ? 8 : 14);
        HelpAbout.Content = narrow ? "?" : "Help (F1)"; HelpAbout.Padding = narrow ? new() : new(14, 0, 14, 0);
        AutomationProperties.SetName(HelpAbout, "Help / About");
        foreach (var (each, (button, sections)) in rail)
        {
            button.SetResourceReference(StyleProperty, narrow ? "PageSymbol" : "Page");
            ToolTipService.SetIsEnabled(button, narrow);
            AutomationProperties.SetName(button, each.Title);
            sections.Visibility = each == page && !narrow ? Visibility.Visible : Visibility.Collapsed;
        }

        PageMargin.Margin = narrow ? new(18, 18, 18, 20) : new(30, 22, 30, 26);
        Resources["LabelWidth"] = new GridLength(narrow ? 110 : 150);

        // The actions get a line of their own.
        StatusRow.Height = new GridLength(narrow ? 66 : 74);
        Grid.SetColumnSpan(StatusArea, narrow ? 2 : 1);
        Grid.SetRow(ActionArea, narrow ? 1 : 0); Grid.SetColumn(ActionArea, narrow ? 0 : 1); Grid.SetColumnSpan(ActionArea, narrow ? 2 : 1);
        LaunchVr.Height = narrow ? 52 : double.NaN; LaunchVr.FontSize = narrow ? 21 : 25;
        LaunchVr.Padding = narrow ? new(28, 0, 20, 0) : new(46, 0, 38, 0); LaunchVr.MinWidth = narrow ? 138 : 192;
        foreach (var button in new[] { OpenLogs, EndSession, SaveSettings, LaunchDesktop })
        {
            button.Padding = new(narrow ? 9 : 14, 0, narrow ? 9 : 14, 0);
            button.Margin = new(0, 0, narrow ? 7 : 12, 0);
        }
    }

    // A maximized window with its own title bar reaches past the screen by its resize border.
    private void FitMaximized()
    {
        var maximized = WindowState == WindowState.Maximized;
        var dpi = (uint)Math.Round(96 * System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX);
        const int sizeFrame = 32, paddedBorder = 92;
        Root.Margin = new(maximized ? (GetSystemMetricsForDpi(sizeFrame, dpi) + GetSystemMetricsForDpi(paddedBorder, dpi)) * 96.0 / dpi : 0);
        Maximize.Content = maximized ? "\uE923" : "\uE922";
        AutomationProperties.SetName(Maximize, maximized ? "Restore" : "Maximize");
    }

    private void OpenAsSaved()
    {
        var work = SystemParameters.WorkArea;
        MinWidth = Math.Min(560, work.Width); MinHeight = Math.Min(540, work.Height);
        var saved = preferences.Wpf ?? new(DefaultWidth, DefaultHeight);
        Width = Math.Clamp(saved.Width, MinWidth, work.Width); Height = Math.Clamp(saved.Height, MinHeight, work.Height);
        if (!saved.Maximized) return;
        // Restored later, it goes to the middle of the screen, as a window that opens at its size does.
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = work.Left + (work.Width - Width) / 2; Top = work.Top + (work.Height - Height) / 2;
        WindowState = WindowState.Maximized;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        FitMaximized();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (launcher.CheckingHeadset) { e.Cancel = true; Notice = "Waiting for the OpenXR check to finish before closing."; }
        else SaveWindow();
        base.OnClosing(e);
    }

    // Only this window's part of the file: Classic keeps its own size and sections in it.
    private void SaveWindow()
    {
        var size = WindowState == WindowState.Normal ? new Size(ActualWidth, ActualHeight) : RestoreBounds.Size;
        if (size.IsEmpty || size.Width < 1) return; // Never shown.
        preferences = preferences with { Wpf = new((int)Math.Round(size.Width), (int)Math.Round(size.Height), WindowState == WindowState.Maximized) };
        try { LauncherSettings.SaveWindow(preferences); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    protected override void OnClosed(EventArgs e)
    {
        closed = true;
        launcher.Stop(); progress?.Dispose();
        base.OnClosed(e);
    }

    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
}
