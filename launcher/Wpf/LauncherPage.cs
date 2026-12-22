namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

// What a page uses of the window around it.
internal interface IPageHost
{
    LauncherController Launcher { get; }
    GraphicsPresetEditor Presets { get; }     // One for every page, so its undo survives a change of page.
    Dialogs Dialogs { get; }
    Choices Choices { get; }
    string Notice { get; set; }
    nint Handle { get; }                      // DirectInput needs one.
    void Change(Choices choices, string? notice = null); // By a button: shown, and unsaved like any edit.
    void ChooseGame();
    void ShowSetting(string section);         // Opens the page with this section, also from the Simple view.
    void CareerChanged();
}

// Editors joined to the choices they show and return. A page is one, and can hold others: those that
// the Simple view shares with a page of the Advanced view.
internal abstract class SettingsPart : UserControl
{
    private readonly List<(Action<Choices> Show, Func<Choices, Choices> Apply)> editors = [];
    private readonly List<SettingsPart> parts = [];
    private IPageHost? host;

    protected SettingsPart() { Focusable = false; }

    protected IPageHost Host => host ?? throw new InvalidOperationException(GetType().Name + " is not in a window yet.");
    protected bool Showing { get; private set; } // The launcher fills the editors, not the player.
    public event Action? Edited;                 // By the player.

    public virtual void Attach(IPageHost window) { host = window; foreach (var part in parts) part.Attach(window); }

    public void Show(Choices choices) => Fill(() =>
    {
        foreach (var part in parts) part.Show(choices);
        foreach (var editor in editors) editor.Show(choices);
    });

    // The choices with what these editors show now. Those without an editor here stay as they are.
    public Choices Apply(Choices choices) => editors.Aggregate(parts.Aggregate(choices, (all, part) => part.Apply(all)), (all, editor) => editor.Apply(all));

    public virtual void ShowCatalog(ContentCatalog catalog) { foreach (var part in parts) part.ShowCatalog(catalog); }
    // What can be edited now, and whatever follows from the choices.
    public virtual void ShowState(LauncherActions can, Choices choices) { foreach (var part in parts) part.ShowState(can, choices); }

    // When the page opens, or the window comes back to the front: what may have changed outside it.
    public virtual void Refresh() { foreach (var part in parts) part.Refresh(); }

    protected void Fill(Action fill)
    {
        var was = Showing; Showing = true;
        try { fill(); } finally { Showing = was; }
    }

    protected void Edit() { if (!Showing) Edited?.Invoke(); }

    protected void Include(params SettingsPart[] included) { foreach (var part in included) { parts.Add(part); part.Edited += Edit; } }

    // What a pressed key did to a shortcut. True: the wait for one is over.
    protected bool Take(CapturedKey captured)
    {
        if (captured.Changed is { } changed) Host.Change(changed);
        if (captured.Notice is { } message) Host.Notice = message;
        return captured.Finished;
    }

    // ==== One editor for one setting. Its help is the setting's (SettingHelp). ====

    protected void Join(ToggleButton box, string setting, Func<Choices, bool> get, Func<Choices, bool, Choices> set)
    {
        box.ToolTip ??= SettingHelp.For(setting);
        Join(choices => box.IsChecked = get(choices), choices => set(choices, box.IsChecked == true));
        // Not Click: a screen reader's toggle does not raise it.
        box.Checked += (_, _) => Edit(); box.Unchecked += (_, _) => Edit();
    }

    protected void Join(Selector list, string setting, Func<Choices, string> get, Func<Choices, string, Choices> set)
    {
        list.ToolTip ??= SettingHelp.For(setting);
        Join(choices => list.Pick(get(choices)), choices => set(choices, list.Id()));
        list.SelectionChanged += (_, _) => Edit();
    }

    protected void Join(NumberEditor number, string setting, Func<Choices, decimal> get, Func<Choices, decimal, Choices> set)
    {
        number.ToolTip ??= SettingHelp.For(setting);
        Join(choices => number.Value = get(choices), choices => set(choices, number.Value));
        number.ValueChanged += Edit;
    }

    protected void Join(Action<Choices> show, Func<Choices, Choices> apply) => editors.Add((show, apply));

    protected static Visibility Shown(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
}

internal abstract class LauncherPage : SettingsPart
{
    public abstract string Title { get; }
    public abstract string Top { get; }       // What the page starts with, above its first section.
    public abstract IReadOnlyList<Section> Sections { get; }
    public abstract string Lead { get; }      // Under the title.
}
