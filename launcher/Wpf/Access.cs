namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

// For players without a mouse, and for screen readers.

// Tells a screen reader what changed while the focus is elsewhere. WPF does not by itself: a text's
// LiveSetting says how to announce it, but nothing announces it.
internal sealed class Announcer(UIElement by)
{
    internal static event Action<string>? Announced; // Self-tests listen.
    private readonly string id = "GASVR" + Interlocked.Increment(ref count);
    private static int count;
    private string words = "", said = "";
    private bool waiting;

    // Once everything that changes together has changed, and only what was not said last.
    public void Say(string text)
    {
        words = text;
        if (waiting) return;
        waiting = true;
        by.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            waiting = false;
            if (words == said || !by.IsVisible) return;
            said = words;
            if (said.Length == 0) return;
            Announced?.Invoke(said);
            // The newest replaces what this announcer said before and was not read yet.
            if (AutomationPeer.ListenerExists(AutomationEvents.Notification))
                UIElementAutomationPeer.CreatePeerForElement(by)?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, said, id);
        });
    }
}

// A line that changes by itself, and is announced then.
internal sealed class LiveText : TextBlock
{
    private readonly Announcer announcer;
    static LiveText() => TextProperty.OverrideMetadata(typeof(LiveText), new FrameworkPropertyMetadata((text, _) => ((LiveText)text).announcer?.Say(((LiveText)text).Text)));
    public LiveText() { announcer = new(this); IsVisibleChanged += (_, _) => announcer.Say(Text); }
}

internal static class Focusing
{
    // When the part with the focus is disabled, hidden or taken away, WPF gives the focus to the window
    // and Tab would start at its top again. Here it goes on from that part, or in what replaced it.
    internal static void KeepPlace(Window window, FrameworkElement? replaced = null)
    {
        UIElement? place = null;
        window.GotKeyboardFocus += (_, e) => place = e.NewFocus == window && e.OldFocus is UIElement old && !(old.IsEnabled && old.IsVisible) ? old : null;
        window.PreviewKeyDown += (_, e) =>
        {
            if (place is null || e.Handled || e.Key != Key.Tab || (e.KeyboardDevice.Modifiers & ~ModifierKeys.Shift) != 0) return;
            var back = e.KeyboardDevice.Modifiers != 0;
            // What is hidden as a whole: WPF looks for its neighbours only from there.
            while (!place.IsVisible && VisualTreeHelper.GetParent(place) is UIElement { IsVisible: false } around) place = around;
            e.Handled = window.IsAncestorOf(place) ? place.MoveFocus(new(back ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next))
                : replaced?.MoveFocus(new(back ? FocusNavigationDirection.Last : FocusNavigationDirection.First)) == true;
        };
    }

    // A part that comes into view with the keyboard shows some of what is around it, and all of its focus frame.
    internal static void ShowSurroundings(FrameworkElement scrolled, double around) => scrolled.RequestBringIntoView += (_, e) =>
    {
        if (e.TargetObject is not FrameworkElement part || part == scrolled || !e.TargetRect.IsEmpty) return;
        e.Handled = true;
        part.BringIntoView(new(0, -around, part.ActualWidth, part.ActualHeight + 2 * around));
    };
}
