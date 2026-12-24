namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Automation;

// A question, answered No unless the player says otherwise, or a message.
internal sealed partial class MessageWindow : DialogWindow
{
    public bool Other { get; private set; } // The player chose the third button.

    // yes: null for a message, which only closes. other: a third button between the two.
    public MessageWindow(string title, string text, string? yes, string no, LauncherFlag flag = LauncherFlag.Yellow, string? other = null)
    {
        InitializeComponent();
        Title = Heading = title;
        Words.Text = text; Flag.Flag = flag;
        AutomationProperties.SetHelpText(this, text);
        Yes.Content = yes; Yes.Visibility = yes is null ? Visibility.Collapsed : Visibility.Visible;
        Instead.Content = other; Instead.Visibility = other is null ? Visibility.Collapsed : Visibility.Visible;
        Instead.Click += (_, _) => { Other = true; Close(); };
        No.Content = no;
        Yes.Click += (_, _) => Accept();
        Loaded += (_, _) => (other is null ? No : Yes).Focus();
    }
}
