namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Automation;

// A question, answered No unless the player says otherwise, or a message.
internal sealed partial class MessageWindow : DialogWindow
{
    // yes: null for a message, which only closes.
    public MessageWindow(string title, string text, string? yes, string no, LauncherFlag flag = LauncherFlag.Yellow)
    {
        InitializeComponent();
        Title = Heading = title;
        Words.Text = text; Flag.Flag = flag;
        AutomationProperties.SetHelpText(this, text);
        Yes.Content = yes; Yes.Visibility = yes is null ? Visibility.Collapsed : Visibility.Visible;
        No.Content = no;
        Yes.Click += (_, _) => Accept();
        Loaded += (_, _) => No.Focus();
    }
}
