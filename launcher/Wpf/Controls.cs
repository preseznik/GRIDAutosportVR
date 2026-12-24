namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;

// The parts pages are made of. Their looks are in Theme.xaml.

// One entry of a list, with the value it stands for in Choices. Note: a card's line of explanation.
internal sealed record Choice(string Id, string Label, string Note = "") { public override string ToString() => Label; }

// A setting's name beside its editor. The editor is announced by the same name, a check box with words of
// its own by both, and a button by its own words.
internal sealed class SettingRow : ContentControl
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(SettingRow), new("", (row, _) => ((SettingRow)row).NameEditor()));
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    public SettingRow() { Focusable = false; }

    protected override void OnInitialized(EventArgs e) { base.OnInitialized(e); NameEditor(); }
    protected override void OnContentChanged(object old, object value) { base.OnContentChanged(old, value); NameEditor(); }

    private void NameEditor()
    {
        if (!IsInitialized) return; // The content gets its parts and words after it becomes the content.
        // In a row with several parts the first one is the editor.
        var editor = Content as FrameworkElement;
        if (editor is Panel panel) editor = panel.Children.OfType<Control>().FirstOrDefault();
        if (editor is KeyButton { Purpose.Length: 0 } key) key.Purpose = Label;
        else if (editor is Control and not Button && AutomationProperties.GetName(editor).Length == 0)
            AutomationProperties.SetName(editor, editor is CheckBox { Content: string own } && own is not ("" or "On") ? $"{Label}: {own}" : Label);
    }
}

// Part of a page under a heading that opens and closes it. The launcher remembers closed ones.
internal sealed class Section : HeaderedContentControl
{
    public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(nameof(IsOpen), typeof(bool), typeof(Section),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (section, _) => ((Section)section).IsOpenChanged?.Invoke()));
    public bool IsOpen { get => (bool)GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }
    public event Action? IsOpenChanged;
    public string Title => (string)Header;

    public Section() { Focusable = false; }
}

// A note beside a setting: its first sentence, and the rest behind More.
internal sealed class HelpNote : TextBlock
{
    private readonly Run words = new();
    private readonly Run toggle = new();
    private readonly Hyperlink link;
    private string note = "", lead = "";
    private bool open;

    public HelpNote()
    {
        link = new(toggle);
        link.Click += (_, _) => { open = !open; Show(); };
        Inlines.Add(words);
    }

    public string Note { get => note; set { if (note == value) return; note = value; open = false; Show(); } }
    // Another sentence to show while closed, for a note about several choices. More shows all of the note.
    public string Lead { get => lead; set { if (lead == value) return; lead = value; Show(); } }

    private void Show()
    {
        var (first, rest) = lead.Length > 0 ? (lead, note) : SettingHelp.Split(note);
        words.Text = (open ? note : first) + (rest.Length > 0 ? " " : "");
        if (rest.Length == 0) Inlines.Remove(link); // Tab stops at an empty one too.
        else if (link.Parent is null) Inlines.Add(link);
        toggle.Text = open ? "Less" : "More";
        AutomationProperties.SetName(link, open ? "Show less" : "Show more");
    }
}

// A key that can be changed: a click waits for the next key press.
internal sealed class KeyButton : Button
{
    private static readonly DependencyPropertyKey WaitingKey = DependencyProperty.RegisterReadOnly(nameof(Waiting), typeof(bool), typeof(KeyButton), new(false));
    public static readonly DependencyProperty WaitingProperty = WaitingKey.DependencyProperty;
    public static readonly RoutedEvent WaitingChangedEvent = EventManager.RegisterRoutedEvent("WaitingChanged", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(KeyButton));
    private string label = "", purpose = "";

    public KeyButton() => InputMethod.SetIsInputMethodEnabled(this, false); // An input method would keep the key for itself.

    public bool Waiting => (bool)GetValue(WaitingProperty);
    // The key's name, shown while none is waited for.
    public string Label { get => label; set { label = value; Refresh(); } }
    // What the key is for. Announced with it.
    public string Purpose { get => purpose; set { purpose = value; Refresh(); } }
    public string Prompt { get; set; } = ""; // The launcher's message while it waits.
    // A pressed key: its virtual-key code, and 1 Ctrl, 2 Alt, 4 Shift. True ends the wait.
    public Func<int, int, bool>? Pressed { get; set; }

    protected override void OnClick()
    {
        base.OnClick();
        Focus(); // A screen reader's click does not.
        Wait(true);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); Wait(false); }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!Waiting) return;
        e.Handled = true; // Also from the button itself: Space and Enter are keys like any other now.
        if (!e.IsRepeat) Take(e.Pressed(), e.KeyboardDevice.Modifiers);
    }

    internal void Take(Key key, ModifierKeys held)
    {
        var modifiers = (held.HasFlag(ModifierKeys.Control) ? 1 : 0) | (held.HasFlag(ModifierKeys.Alt) ? 2 : 0) | (held.HasFlag(ModifierKeys.Shift) ? 4 : 0);
        if (Pressed is null || Pressed(key.Code(), modifiers)) Wait(false);
    }

    private void Wait(bool value)
    {
        if (Waiting == value) return;
        SetValue(WaitingKey, value); Refresh();
        RaiseEvent(new RoutedEventArgs(WaitingChangedEvent, this));
    }

    private void Refresh()
    {
        Content = Waiting ? ShortcutCapture.Waiting : label;
        AutomationProperties.SetName(this, $"{purpose}: {Content}");
    }
}

// Rows side by side in as many equal columns as have room for them.
internal sealed class Columns : Panel
{
    private const double Gap = 24;
    public double Narrowest { get; set; } = 270;

    private int Count(double width) => double.IsInfinity(width) ? 1 : Math.Max(1, (int)((width + Gap) / (Narrowest + Gap)));

    protected override Size MeasureOverride(Size available)
    {
        var columns = Count(available.Width);
        var width = double.IsInfinity(available.Width) ? available.Width : (available.Width - (columns - 1) * Gap) / columns;
        foreach (UIElement child in InternalChildren) child.Measure(new(width, double.PositiveInfinity));
        return new(double.IsInfinity(available.Width) ? InternalChildren.Cast<UIElement>().Select(child => child.DesiredSize.Width).DefaultIfEmpty().Max() : available.Width,
            InternalChildren.Cast<UIElement>().Chunk(columns).Sum(row => row.Max(child => child.DesiredSize.Height)));
    }

    protected override Size ArrangeOverride(Size size)
    {
        var columns = Count(size.Width);
        var width = (size.Width - (columns - 1) * Gap) / columns;
        var top = 0d;
        foreach (var row in InternalChildren.Cast<UIElement>().Chunk(columns))
        {
            var height = row.Max(child => child.DesiredSize.Height);
            for (var i = 0; i < row.Length; ++i) row[i].Arrange(new(Math.Round(i * (width + Gap)), top, Math.Round(width), height));
            top += height;
        }
        return size;
    }
}

internal static class Editors
{
    // Turning the wheel over a closed list scrolls the page and never changes the setting.
    internal static void GuardWheel() => EventManager.RegisterClassHandler(typeof(ComboBox), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler((sender, e) =>
    {
        if (sender is not ComboBox { IsDropDownOpen: false } list || e.Handled) return;
        e.Handled = true;
        (System.Windows.Media.VisualTreeHelper.GetParent(list) as UIElement)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = list });
    }));

    // Windows sends F10, and every key pressed with Alt, as a system key: e.Key is then only Key.System.
    internal static Key Pressed(this KeyEventArgs e) =>
        e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, Key.DeadCharProcessed => e.DeadCharProcessedKey, _ => e.Key };

    // Its virtual-key code: Shift, Ctrl and Alt without their side.
    internal static int Code(this Key key) => key switch
    {
        Key.LeftCtrl or Key.RightCtrl => VirtualKey.Control, Key.LeftAlt or Key.RightAlt => VirtualKey.Menu, Key.LeftShift or Key.RightShift => VirtualKey.Shift,
        _ => KeyInterop.VirtualKeyFromKey(key),
    };

    internal static string Id(this Selector list) => (list.SelectedItem as Choice)?.Id ?? "";

    // An unknown value shows the first entry.
    internal static void Pick(this Selector list, string id) => list.SelectedItem = list.Items.OfType<Choice>().FirstOrDefault(choice => choice.Id == id) ?? list.Items.OfType<Choice>().FirstOrDefault();

    // An unknown value shows none.
    internal static void PickOrNone(this Selector list, string id) => list.SelectedItem = list.Items.OfType<Choice>().FirstOrDefault(choice => choice.Id == id);

    internal static void Fill(this ItemsControl list, IEnumerable<(string Id, string Label)> choices) => list.ItemsSource = choices.Select(choice => new Choice(choice.Id, choice.Label)).ToArray();
}
