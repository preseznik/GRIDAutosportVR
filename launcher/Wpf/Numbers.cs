namespace GRIDAutosportVR.Wpf;

using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

// A number that can also be typed. The mouse wheel never changes it.
[TemplatePart(Name = "PART_Value", Type = typeof(TextBox))]
internal abstract class NumberEditor : Control
{
    public static readonly DependencyProperty MinimumProperty = Limit(nameof(Minimum), 0), MaximumProperty = Limit(nameof(Maximum), 100), StepProperty = Limit(nameof(Step), 1);
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(decimal), typeof(NumberEditor),
        new FrameworkPropertyMetadata(0m, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, Changed, (editor, value) => ((NumberEditor)editor).Fit((decimal)value)));
    public decimal Minimum { get => (decimal)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public decimal Maximum { get => (decimal)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public decimal Step { get => (decimal)GetValue(StepProperty); set => SetValue(StepProperty, value); }
    // Without spare zeros, 1 and not 1.00: settings.json keeps them. (To WPF both are the same value, so Fit cannot do it.)
    public decimal Value { get => (decimal)GetValue(ValueProperty); set => SetValue(ValueProperty, Plain(value)); }
    public string Suffix { get; set; } = "";
    public event Action? ValueChanged;

    private TextBox? text;
    private bool typing;

    protected NumberEditor() { Focusable = false; } // Its parts take the focus.

    private static DependencyProperty Limit(string name, decimal value) => DependencyProperty.Register(name, typeof(decimal), typeof(NumberEditor),
        new FrameworkPropertyMetadata(value, (editor, _) => { editor.CoerceValue(ValueProperty); ((NumberEditor)editor).Refresh(); }));

    public void Range(decimal minimum, decimal maximum, decimal step = 1) { Step = step; Minimum = minimum; Maximum = maximum; }

    // The nearest value it can have.
    protected virtual decimal Fit(decimal value) => Plain(Math.Clamp(value, Minimum, Math.Max(Minimum, Maximum)));
    private static decimal Plain(decimal value) => value / 1.0000000000000000000000000000m;
    protected abstract string Words(decimal value);

    private static void Changed(DependencyObject source, DependencyPropertyChangedEventArgs change)
    {
        var editor = (NumberEditor)source;
        editor.Refresh();
        if (UIElementAutomationPeer.FromElement(editor) is IRangeValueProvider and { } peer)
            ((AutomationPeer)peer).RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, (double)(decimal)change.OldValue, (double)(decimal)change.NewValue);
        editor.ValueChanged?.Invoke();
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        text = GetTemplateChild("PART_Value") as TextBox;
        if (text is null) return;
        AutomationProperties.SetName(text, AutomationProperties.GetName(this));
        text.TextChanged += (_, _) => Typed();
        text.LostKeyboardFocus += (_, _) => Read();
        text.GotKeyboardFocus += (_, _) => text.SelectAll();
        text.PreviewKeyDown += (_, e) =>
        {
            var step = e.Key switch { Key.Up => 1, Key.Down => -1, _ => 0 };
            if (step != 0) Move(step);
            else if (e.Key == Key.Enter) { Read(); text.SelectAll(); }
            else return;
            e.Handled = true;
        };
    }

    protected void Move(int steps) { Read(); Value += steps * Step; }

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

    // With or without its unit, and with either decimal sign.
    private bool Number(out decimal typed)
    {
        typed = 0;
        if (text is null) return false;
        var words = text.Text.Trim(); var unit = Suffix.Trim();
        if (unit.Length > 0 && words.EndsWith(unit, StringComparison.OrdinalIgnoreCase)) words = words[..^unit.Length].TrimEnd();
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        return decimal.TryParse(words, style, CultureInfo.CurrentCulture, out typed) || decimal.TryParse(words, style, CultureInfo.InvariantCulture, out typed);
    }

    protected virtual void Refresh() { if (text is not null && !typing) text.Text = Words(Value); }
}

// A number between two buttons.
[TemplatePart(Name = "PART_Less", Type = typeof(ButtonBase))]
[TemplatePart(Name = "PART_More", Type = typeof(ButtonBase))]
internal sealed class Stepper : NumberEditor
{
    private ButtonBase? less, more;

    public int Decimals { get; set; }

    protected override decimal Fit(decimal value) => base.Fit(Math.Round(value, Decimals, MidpointRounding.AwayFromZero));
    protected override string Words(decimal value) => value.ToString("F" + Decimals, CultureInfo.CurrentCulture) + Suffix;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        less = GetTemplateChild("PART_Less") as ButtonBase;
        more = GetTemplateChild("PART_More") as ButtonBase;
        if (less is not null) less.Click += (_, _) => Move(-1);
        if (more is not null) more.Click += (_, _) => Move(1);
        Refresh();
    }

    protected override void Refresh()
    {
        base.Refresh();
        if (less is not null) less.IsEnabled = Value > Minimum;
        if (more is not null) more.IsEnabled = Value < Maximum;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(Stepper owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Spinner;
        protected override string GetClassNameCore() => nameof(Stepper);
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
        public double Value => (double)owner.Value;
        public double Minimum => (double)owner.Minimum;
        public double Maximum => (double)owner.Maximum;
        public double SmallChange => (double)owner.Step;
        public double LargeChange => (double)owner.Step;
        public bool IsReadOnly => !owner.IsEnabled;
        public void SetValue(double value) { if (!owner.IsEnabled) throw new ElementNotEnabledException(); owner.Value = (decimal)value; }
    }
}

// A slider with its number beside it. Values lie on its steps. Mark points at one of them, in words.
[TemplatePart(Name = "PART_Slider", Type = typeof(Slider))]
[TemplatePart(Name = "PART_Mark", Type = typeof(FrameworkElement))]
internal sealed class ValueSlider : NumberEditor
{
    private const double Grip = 9; // The width of the slider's grip in Theme.xaml.
    public static readonly DependencyProperty MarkTextProperty = DependencyProperty.Register(nameof(MarkText), typeof(string), typeof(ValueSlider), new(""));
    public string MarkText { get => (string)GetValue(MarkTextProperty); set => SetValue(MarkTextProperty, value); }
    public decimal Mark { get; set; }
    public decimal LargeStep { get; set; } = 10; // Page Up and Page Down.
    public decimal Finest { get; set; } // The step of typed values, where it is finer than the slider's.

    private Slider? slider;
    private FrameworkElement? mark;
    private bool following;

    protected override decimal Fit(decimal value)
    {
        var step = Finest > 0 ? Finest : Step;
        return base.Fit(step <= 0 ? value : Minimum + Math.Round((value - Minimum) / step, MidpointRounding.AwayFromZero) * step);
    }
    protected override string Words(decimal value) => value.ToString("0.##", CultureInfo.CurrentCulture) + Suffix;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        slider = GetTemplateChild("PART_Slider") as Slider;
        mark = GetTemplateChild("PART_Mark") as FrameworkElement;
        if (slider is not null)
        {
            AutomationProperties.SetName(slider, AutomationProperties.GetName(this));
            slider.ValueChanged += (_, e) => { if (!following) Value = (decimal)e.NewValue; };
            slider.SizeChanged += (_, _) => PlaceMark();
        }
        Refresh();
    }

    protected override void Refresh()
    {
        base.Refresh();
        if (slider is null) return;
        following = true;
        try
        {
            slider.Minimum = (double)Minimum; slider.Maximum = (double)Maximum;
            slider.TickFrequency = slider.SmallChange = (double)Step; slider.LargeChange = (double)LargeStep;
            slider.Value = (double)Value;
        }
        finally { following = false; }
        PlaceMark();
    }

    private void PlaceMark()
    {
        if (mark is null || slider is null || Maximum <= Minimum) return;
        mark.Margin = new(Math.Round(Grip / 2 + (double)((Mark - Minimum) / (Maximum - Minimum)) * Math.Max(0, slider.ActualWidth - Grip)), 0, 0, 0);
    }
}
