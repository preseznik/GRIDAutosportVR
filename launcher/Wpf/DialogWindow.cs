namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

// A window over the launcher's own: the title bar, a heading, the content and a bar with the buttons.
// Its look is Dialog in Theme.xaml. A cancel button (IsCancel, so also Escape) closes it.
internal class DialogWindow : Window
{
    public static readonly DependencyProperty HeadingProperty = DependencyProperty.Register(nameof(Heading), typeof(string), typeof(DialogWindow), new(""));
    public static readonly DependencyProperty FooterProperty = DependencyProperty.Register(nameof(Footer), typeof(object), typeof(DialogWindow));
    public static readonly DependencyProperty ScrollsProperty = DependencyProperty.Register(nameof(Scrolls), typeof(bool), typeof(DialogWindow));
    public string Heading { get => (string)GetValue(HeadingProperty); set => SetValue(HeadingProperty, value); }
    public object? Footer { get => GetValue(FooterProperty); set => SetValue(FooterProperty, value); }
    public bool Scrolls { get => (bool)GetValue(ScrollsProperty); set => SetValue(ScrollsProperty, value); } // Else a part of the content does, or nothing.

    // What the player decided. Closing the window any other way decides nothing.
    public bool Accepted { get; protected set; }
    internal Dialogs Dialogs { get; set; } // The windows this one opens. Self-tests answer them.
    protected nint Handle => new WindowInteropHelper(this).EnsureHandle();

    public DialogWindow()
    {
        Dialogs = new(this);
        SetResourceReference(StyleProperty, "Dialog");
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; Icon = Artwork.Icon;
        MaxWidth = SystemParameters.WorkArea.Width; MaxHeight = SystemParameters.WorkArea.Height;
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, e) => { if (e.OriginalSource is Button { IsCancel: true }) Close(); }));
    }

    protected void Accept() { Accepted = true; Close(); }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("PART_Close") is Button close) close.Click += (_, _) => Close();
    }
}
