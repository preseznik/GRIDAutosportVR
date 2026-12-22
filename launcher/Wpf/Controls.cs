namespace GRIDAutosportVR.Wpf;

using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;

// The parts pages are made of. Their looks are in Theme.xaml.

// One entry of a list, with the value it stands for in Choices.
internal sealed record Choice(string Id, string Label) { public override string ToString() => Label; }

// A setting's name beside its editor. The editor is announced by the same name.
internal sealed class SettingRow : ContentControl
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(SettingRow), new("", (row, _) => ((SettingRow)row).NameEditor()));
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    public SettingRow() { Focusable = false; }

    protected override void OnInitialized(EventArgs e) { base.OnInitialized(e); NameEditor(); } // A panel gets its parts after it becomes the content.
    protected override void OnContentChanged(object old, object value) { base.OnContentChanged(old, value); NameEditor(); }

    private void NameEditor()
    {
        // In a row with several parts the first one is the editor.
        var editor = Content as FrameworkElement;
        if (editor is Panel panel) editor = panel.Children.OfType<Control>().FirstOrDefault();
        if (editor is Control && AutomationProperties.GetName(editor).Length == 0) AutomationProperties.SetName(editor, Label);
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
    private string note = "", lead = "";
    private bool open;

    public HelpNote()
    {
        var link = new Hyperlink(toggle);
        link.Click += (_, _) => { open = !open; Show(); };
        Inlines.Add(words); Inlines.Add(link);
    }

    public string Note { get => note; set { if (note == value) return; note = value; open = false; Show(); } }
    // Another sentence to show while closed, for a note about several choices. More shows all of the note.
    public string Lead { get => lead; set { if (lead == value) return; lead = value; Show(); } }

    private void Show()
    {
        var (first, rest) = lead.Length > 0 ? (lead, note) : SettingHelp.Split(note);
        words.Text = (open ? note : first) + (rest.Length > 0 ? " " : "");
        toggle.Text = rest.Length == 0 ? "" : open ? "Less" : "More";
        AutomationProperties.SetName(toggle.Parent, open ? "Show less" : "Show more");
    }
}

// A whole number between two buttons; it can also be typed. The mouse wheel never changes it.
[TemplatePart(Name = "PART_Less", Type = typeof(ButtonBase))]
[TemplatePart(Name = "PART_More", Type = typeof(ButtonBase))]
[TemplatePart(Name = "PART_Value", Type = typeof(TextBox))]
internal sealed class Stepper : Control
{
    public static readonly DependencyProperty MinimumProperty = Number(nameof(Minimum), 1);
    public static readonly DependencyProperty MaximumProperty = Number(nameof(Maximum), 100);
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(int), typeof(Stepper),
        new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, Changed, Clamp));
    public int Minimum { get => (int)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public int Maximum { get => (int)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public int Value { get => (int)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public event Action? ValueChanged;

    private ButtonBase? less, more;
    private TextBox? text;
    private bool typing;

    public Stepper() { Focusable = false; } // Its text box takes the focus.

    private static DependencyProperty Number(string name, int value) => DependencyProperty.Register(name, typeof(int), typeof(Stepper),
        new FrameworkPropertyMetadata(value, (stepper, _) => { stepper.CoerceValue(ValueProperty); ((Stepper)stepper).Refresh(); }));

    private static object Clamp(DependencyObject source, object value)
    {
        var stepper = (Stepper)source;
        return Math.Clamp((int)value, stepper.Minimum, Math.Max(stepper.Minimum, stepper.Maximum));
    }

    private static void Changed(DependencyObject source, DependencyPropertyChangedEventArgs change)
    {
        var stepper = (Stepper)source;
        stepper.Refresh();
        if (UIElementAutomationPeer.FromElement(stepper) is { } peer)
            peer.RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, (double)(int)change.OldValue, (double)(int)change.NewValue);
        stepper.ValueChanged?.Invoke();
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        less = GetTemplateChild("PART_Less") as ButtonBase;
        more = GetTemplateChild("PART_More") as ButtonBase;
        text = GetTemplateChild("PART_Value") as TextBox;
        if (less is not null) less.Click += (_, _) => Step(-1);
        if (more is not null) more.Click += (_, _) => Step(1);
        if (text is not null)
        {
            AutomationProperties.SetName(text, AutomationProperties.GetName(this));
            text.TextChanged += (_, _) => Typed();
            text.LostKeyboardFocus += (_, _) => Read();
            text.GotKeyboardFocus += (_, _) => text.SelectAll();
        }
        Refresh();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var step = e.Key switch { Key.Up => 1, Key.Down => -1, _ => 0 };
        if (step != 0) Step(step);
        else if (e.Key == Key.Enter) { Read(); text?.SelectAll(); }
        else return;
        e.Handled = true;
    }

    private void Step(int by) { Read(); Value += by; }

    // Counts while typing, so Save settings is there at once. The box itself is only tidied afterwards.
    private void Typed()
    {
        if (!Number(out var typed) || typed < Minimum || typed > Maximum) return;
        typing = true;
        try { Value = typed; } finally { typing = false; }
    }

    // What was typed; anything but a number puts the value back.
    private void Read()
    {
        if (Number(out var typed)) Value = typed;
        Refresh();
    }

    private bool Number(out int typed)
    {
        typed = 0;
        return text is not null && int.TryParse(text.Text, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.CurrentCulture, out typed);
    }

    private void Refresh()
    {
        if (text is not null && !typing) text.Text = Value.ToString(CultureInfo.CurrentCulture);
        if (less is not null) less.IsEnabled = Value > Minimum;
        if (more is not null) more.IsEnabled = Value < Maximum;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(Stepper owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Spinner;
        protected override string GetClassNameCore() => nameof(Stepper);
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
        public double Value => owner.Value;
        public double Minimum => owner.Minimum;
        public double Maximum => owner.Maximum;
        public double SmallChange => 1;
        public double LargeChange => 1;
        public bool IsReadOnly => !owner.IsEnabled;
        public void SetValue(double value) { if (!owner.IsEnabled) throw new ElementNotEnabledException(); owner.Value = (int)Math.Round(value); }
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

    internal static string Id(this Selector list) => (list.SelectedItem as Choice)?.Id ?? "";

    // An unknown value shows the first entry.
    internal static void Pick(this Selector list, string id) => list.SelectedItem = list.Items.OfType<Choice>().FirstOrDefault(choice => choice.Id == id) ?? list.Items.OfType<Choice>().FirstOrDefault();

    internal static void Fill(this ItemsControl list, IEnumerable<(string Id, string Label)> choices) => list.ItemsSource = choices.Select(choice => new Choice(choice.Id, choice.Label)).ToArray();
}
