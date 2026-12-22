namespace GRIDAutosportVR;

// What a key press does to a key being changed. Finished: the wait for a key is over. Changed: the new
// choices, or null when nothing changes. Notice: the message, or null to leave the current one.
internal readonly record struct CapturedKey(bool Finished, Choices? Changed = null, string? Notice = null);

// Key capture as in GRID2VR: the next key press becomes the recenter key, the flat screen key (both with
// Ctrl, Alt or Shift) or one of the seat panel's keys. key is a virtual-key code; modifiers: 1 Ctrl, 2 Alt, 4 Shift.
internal static class ShortcutCapture
{
    public const string Waiting = "Press a key…", // On the button of the key being changed.
        RecenterPrompt = "Press the new recenter key, or Escape to cancel.",
        FlatPrompt = "Press the new flat screen key, Backspace for no key, or Escape to cancel.";
    public static string SeatPrompt(int index) => $"Press the new key for {SeatKeys.Actions[index]}, or Escape to cancel.";

    private static readonly CapturedKey Wait = new(false); // Ctrl, Alt, Shift or Windows: the key itself follows.

    public static CapturedKey Recenter(Choices choices, int key, int modifiers)
    {
        if (key == VirtualKey.Escape) return new(true, null, "Recenter shortcut unchanged.");
        if (ModifierOrWindows(key)) return Wait;
        if (!RecenterShortcut.Valid(key, modifiers)) return new(false, null, "Choose another key; system shortcuts are reserved.");
        if (key == choices.FlatKey && modifiers == choices.FlatModifiers) return new(false, null, $"{RecenterShortcut.Label(key, modifiers)} is the flat screen key; choose another.");
        return new(true, choices with { RecenterKey = key, RecenterModifiers = modifiers }, "Recenter shortcut changed. Save settings or launch to keep it.");
    }

    // As the recenter key; Backspace (alone) leaves it without a key.
    public static CapturedKey Flat(Choices choices, int key, int modifiers)
    {
        if (key == VirtualKey.Escape) return new(true, null, "Flat screen key unchanged.");
        if (ModifierOrWindows(key)) return Wait;
        if (key == VirtualKey.Back && modifiers == 0)
            return new(true, choices with { FlatKey = 0, FlatModifiers = 0 }, "Flat screen: no key. Save settings or launch to keep it.");
        if (!RecenterShortcut.Valid(key, modifiers)) return new(false, null, "Choose another key; system shortcuts are reserved.");
        if (key == choices.RecenterKey && modifiers == choices.RecenterModifiers) return new(false, null, $"{RecenterShortcut.Label(key, modifiers)} is the recenter key; choose another.");
        return new(true, choices with { FlatKey = key, FlatModifiers = modifiers }, "Flat screen key changed. Save settings or launch to keep it.");
    }

    // One of SeatKeys.Actions: one key without modifiers, not used by another; Backspace leaves an optional one without a key.
    public static CapturedKey Seat(Choices choices, int index, int key, int modifiers)
    {
        var action = SeatKeys.Actions[index];
        if (key == VirtualKey.Escape) return new(true, null, "Seat key unchanged.");
        var keys = SeatKeys.Parse(choices.SeatKeys);
        if (key == VirtualKey.Back && index >= SeatKeys.Required)
        {
            keys[index] = 0;
            return new(true, choices with { SeatKeys = SeatKeys.Format(keys) }, $"{action}: no key. Save settings or launch to keep it.");
        }
        if (key is VirtualKey.Control or VirtualKey.Menu or VirtualKey.Shift) return Wait;
        if (!SeatKeys.ValidKey(key) || modifiers != 0)
            return new(false, null, "Choose another key: one key without Ctrl, Alt or Shift; Enter, Esc and Backspace are the panel's own.");
        var other = Array.IndexOf(keys, key);
        if (other >= 0 && other != index) return new(false, null, $"{SeatKeys.Label(key)} is already {SeatKeys.Actions[other]}.");
        keys[index] = key;
        return new(true, choices with { SeatKeys = SeatKeys.Format(keys) }, $"{action}: {SeatKeys.Label(key)}. Save settings or launch to keep it." +
            (key == choices.RecenterKey && choices.RecenterModifiers == 0 ? " It is also the recenter key." : "") +
            (key == choices.FlatKey && choices.FlatModifiers == 0 ? " It is also the flat screen key." : ""));
    }

    private static bool ModifierOrWindows(int key) =>
        key is VirtualKey.Control or VirtualKey.Menu or VirtualKey.Shift or VirtualKey.LeftWindows or VirtualKey.RightWindows;
}
