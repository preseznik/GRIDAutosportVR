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
// bar with the status and the actions. What it can do and say comes from LauncherController. The Simple
// view has one page with the essentials, the Advanced view all the others.
internal sealed partial class ModernWindow : Window
{
    // Below these widths the next launch moves under the page, and the rail shows symbols only.
    private const double SideWidth = 1060, RailWidth = 880;
    private const int DefaultWidth = 1180, DefaultHeight = 780;

    private readonly LauncherController launcher;
    private readonly LauncherPage quickStart = new QuickStartPage();
    private readonly LauncherPage[] advancedPages = [new SessionPage(), new GraphicsPage(), new ControlsPage(), new SettingsPage(), new ProfilePage()];
    private readonly NextLaunchPanel nextLaunch = new();
    private readonly Dictionary<LauncherPage, (RadioButton Page, StackPanel Sections)> rail = [];
    private LauncherPage page, lastAdvanced;
    private Choices current = new(); // As edited. The open page shows them; the others are filled when they open.
    private LauncherWindow preferences = new();
    private Action? attention;
    private bool closed, narrow, advanced, capturing;

    internal ModernWindow(string? folder, string? probe, string? renderer)
    {
        // Until the dispatcher runs there is no synchronization context, and in a self-test it is
        // Windows Forms': the launcher's awaits must come back to this window's thread.
        if (SynchronizationContext.Current is not DispatcherSynchronizationContext) SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher));
        InitializeComponent();
        Icon = Artwork.Icon; Logo.Source = Artwork.Logo;
        Version.Text = $"{BuildInfo.Version} {BuildInfo.Channel}";
        Dialogs = new(this);
        preferences = LauncherSettings.LoadWindow();
        advanced = preferences.ShowsAdvanced;
        preferences = preferences with { AdvancedView = advanced };
        lastAdvanced = advancedPages[0];
        page = advanced ? lastAdvanced : quickStart;
        foreach (var each in AllPages) each.Attach(this);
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
    internal GraphicsPresetEditor Presets { get; } = new();
    internal Dialogs Dialogs { get; set; } // Self-tests answer them.
    private IEnumerable<LauncherPage> AllPages => [quickStart, .. advancedPages];
    private bool InView(LauncherPage each) => advanced == (each != quickStart);

    private void ConnectActions()
    {
        foreach (var each in AllPages) each.Edited += () => Edited(each);
        AddHandler(KeyButton.WaitingChangedEvent, new RoutedEventHandler((_, e) => WaitForKey((KeyButton)e.OriginalSource)));
        LauncherView.SelectionChanged += (_, _) => { if (LauncherView.Id() is { Length: > 0 } view) SelectView(view == "advanced"); };
        SwitchView.Click += (_, _) => SelectView(!advanced);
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
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F1 && !capturing) { e.Handled = true; ShowAbout(); } };
        PageScroll.ScrollChanged += (_, _) => ShowSectionInView();
        SizeChanged += (_, _) => Arrange();
        StateChanged += (_, _) => FitMaximized();
        Activated += (_, _) => { launcher.ReloadHudPlacement(); ShowCareer(); page.Refresh(); };
        ContentRendered += Opened;
    }

    private async void Opened(object? sender, EventArgs e)
    {
        await launcher.RefreshCockpitTexturesAsync();
        if (!MainForm.SelfTesting) await launcher.StartAsync();
    }

    private void ShowAbout() => Dialogs.About(launcher.GameFolder, !launcher.Busy);

    // ==== What the player edits ====

    private void Edited(LauncherPage by)
    {
        var before = current;
        Take(by.Apply(before));
        Presets.Edited(before, current);
        launcher.ChoiceEdited();
    }

    private void Take(Choices choices)
    {
        current = choices;
        LauncherAppearance.Modern = choices.ModernInterface; // For the Windows Forms windows this one still opens.
    }

    // One key at a time is being changed; until it is, nothing else may start.
    private void WaitForKey(KeyButton key)
    {
        capturing = key.Waiting;
        if (capturing) Notice = key.Prompt;
        else if (Notice == key.Prompt) Notice = ""; // Clicked elsewhere.
        ShowState();
    }

    // ==== The Simple and the Advanced view ====

    // False when the player stays in the Simple view after all. Neither view changes a setting.
    internal bool SelectView(bool value)
    {
        if (value == advanced) return true;
        if (value && !Dialogs.ShowAdvanced()) { LauncherView.Pick("simple"); return false; }
        if (!value) lastAdvanced = page;
        advanced = value;
        ShowPage(value ? lastAdvanced : quickStart);
        preferences = preferences with { AdvancedView = value };
        try { LauncherSettings.SaveWindow(preferences); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Notice = "View preference could not be saved: " + error.Message; }
        return true;
    }

    // ==== Rail and pages ====

    private void BuildRail()
    {
        // Symbols of Segoe Fluent Icons / Segoe MDL2 Assets: lightning, flag, display, game controller, gear, contact.
        string[] symbols = ["\uE945", "\uE7C1", "\uE7F4", "\uE7FC", "\uE713", "\uE77B"];
        var collapsed = preferences.Collapsed();
        foreach (var (each, symbol) in AllPages.Zip(symbols))
        {
            var button = new RadioButton { Name = "Page" + each.Title.Replace(" ", ""), Content = each.Title, Tag = symbol, ToolTip = each.Title };
            ToolTipService.SetIsEnabled(button, false); // Only in the narrow rail.
            button.Checked += (_, _) => ShowPage(each);
            var sections = new StackPanel { Margin = new Thickness(0, 0, 0, 6), Visibility = Visibility.Collapsed };
            sections.SetResourceReference(Panel.BackgroundProperty, "Bg");
            if (each.Sections.Count > 0) sections.Children.Add(Jump(each.Top, () => PageScroll.ScrollToTop()));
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
        LauncherView.ToolTip = SettingHelp.ViewTip;

        Button Jump(string title, Action go)
        {
            var button = new Button { Content = title };
            button.SetResourceReference(StyleProperty, "PageSection");
            button.Click += (_, _) => { go(); MarkSection(title); };
            return button;
        }
    }

    internal void ShowPage(LauncherPage next)
    {
        page = next;
        LauncherView.Pick(advanced ? "advanced" : "simple");
        foreach (var (each, (button, sections)) in rail)
        {
            button.IsChecked = each == page;
            button.Visibility = InView(each) ? Visibility.Visible : Visibility.Collapsed;
            sections.Visibility = each == page && !narrow ? Visibility.Visible : Visibility.Collapsed;
        }
        PageTitle.Text = page.Title;
        PageHost.Content = page;
        PageScroll.ScrollToTop();
        MarkSection(page.Top);
        page.Show(current);
        page.Refresh();
        ShowState();
    }

    internal void ShowSetting(string title)
    {
        if (!SelectView(true)) return;
        var (owner, section) = advancedPages.SelectMany(each => each.Sections.Select(part => (each, part))).First(found => found.part.Title == title);
        ShowPage(owner);
        ShowSection(section); MarkSection(title);
    }

    private void ShowSection(Section section)
    {
        section.IsOpen = true;
        PageScroll.UpdateLayout();
        PageScroll.ScrollToVerticalOffset(section.TranslatePoint(new Point(), PageMargin).Y);
        PageScroll.UpdateLayout(); // The page's end may stop it lower down: the rail marks this section all the same.
    }

    // While scrolling: the section at the top of the view.
    private void ShowSectionInView()
    {
        if (page.Sections.Count == 0) return;
        var last = page.Sections.LastOrDefault(section => section.TranslatePoint(new Point(), PageScroll).Y <= 60);
        MarkSection(last?.Title ?? page.Top);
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
        SwitchView.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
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
        launcher.Stop(); Dialogs.Close();
        base.OnClosed(e);
    }

    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
}
