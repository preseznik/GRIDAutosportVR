using System.Runtime.InteropServices;

namespace GRIDAutosportVR;

// The binding window without its controls: one action, or the binding wizard's batches of them. It
// listens to a key or to the connected devices and says what to do next. The window shows it, hands it
// key presses, and calls Poll every PollInterval while it has the focus.
internal sealed class DrivingBinder : IDisposable
{
    public const int PollInterval = 40; // Milliseconds.
    public const string AllDevicesLabel = "Detect inputs from all connected devices";
    public static readonly string[] Sources = ["Controller / wheel / pedals", "Keyboard"];
    public static readonly string[] Filters = ["Automatic input", "Axis only", "Button / hat only"];

    private readonly DrivingWizard wizard;
    private readonly bool buttonOnly;
    private readonly Dictionary<string, DrivingCapture> captures = [];
    private IDrivingDevices? input;
    private string? inputError;
    private DrivingCapture? active;
    private DrivingBinding? pendingKey;
    private int held; // The key pressed for this step, until it is released.
    private long releaseAt = -1;
    private string status = "";

    // action: the only one to bind, or null for the wizard. buttonOnly: a controller or wheel button, as recentering needs.
    public DrivingBinder(string? action, bool keyboard, bool buttonOnly = false, bool allDevices = true)
    {
        wizard = new(action is null ? DrivingControls.WizardBatches : [new DrivingWizardBatch(action, action, [action])]);
        this.buttonOnly = buttonOnly;
        Keyboard = keyboard && !buttonOnly; AllDevices = allDevices; Filter = buttonOnly ? 2 : 0;
        BeginStep();
    }

    public bool Keyboard { get; private set; }
    public bool AllDevices { get; private set; }
    public DrivingInput.Device? Device { get; private set; } // The one listened to, unless all are.
    public int Filter { get; private set; }                  // Of Filters.
    public IReadOnlyList<DrivingInput.Device> Devices => input?.Devices ?? [];

    // ==== What the window says ====

    public bool Wizard => wizard.Batches.Count > 1;
    public bool Asking => wizard.Asking; // Whether to bind the next batch.
    public bool Done => wizard.Done;
    public string Batch => !Wizard ? "" : (Asking ? "Next: " : "") + wizard.Batch.Name + $" — batch {wizard.BatchIndex + 1} of {wizard.Batches.Count}";
    public string Title => wizard.Action ?? wizard.Batch.Name;
    public int Step => wizard.Step;
    public int Steps => wizard.Batch.Actions.Length;
    public string Accept => "Bind " + wizard.Batch.Name;
    public string Instruction { get; private set; } = "";
    public string Status { get => status; private set { if (status == value) return; status = value; Changed?.Invoke(); } }
    public event Action? Changed; // Any of these, or Done.

    // The finished batches: kept also when a later one is skipped or cancelled.
    public IReadOnlyList<DrivingBinding> Bindings => wizard.Bindings;
    public bool Accepted => wizard.FinishedBatches > 0;

    // ==== What the player does ====

    public void Listen(bool keyboard, bool allDevices, DrivingInput.Device? device, int filter)
    {
        (Keyboard, AllDevices, Device, Filter) = (keyboard, allDevices, device, filter);
        BeginStep();
    }

    // Finds the devices connected now. DirectInput needs a window.
    public void Refresh(nint window)
    {
        input?.Dispose(); input = null; inputError = null; Device = null;
        try { input = DrivingInput.Open(window); }
        catch (Exception error) { inputError = error.Message; }
        if (!AllDevices) Device = Devices.FirstOrDefault();
        BeginStep();
        if (inputError is not null && !Keyboard) Status = inputError;
    }

    public void Next(DrivingBinding? binding)
    {
        wizard.Record(binding);
        if (Done) End(); else BeginStep();
    }

    public void AcceptBatch() { wizard.Accept(); BeginStep(); }
    public void SkipBatch() { wizard.Skip(); if (Done) End(); else BeginStep(); }

    // Finish, Cancel and the last batch all end here.
    public void End() { wizard.Finish(); Changed?.Invoke(); }

    // Also when the window loses the focus: a gesture made meanwhile was not meant for it.
    public void BeginStep()
    {
        captures.Clear(); active = null; held = 0; pendingKey = null; releaseAt = -1;
        if (Done) return;
        if (Asking)
        {
            Instruction = $"Bind {wizard.Batch.Summary} next ({Steps} actions)? Skip batch keeps their current bindings. Finished batches are kept, even if you cancel a later one.";
            status = "";
        }
        else
        {
            var action = wizard.Action!;
            Instruction = buttonOnly ? "Release buttons and hats, wait a moment, then press and release the button or hat direction you want to use for recentering."
                : Keyboard ? "Press and release a key. Escape can be assigned; use Cancel to leave."
                : action.StartsWith("Gear ", StringComparison.Ordinal) && action is not ("Gear Up" or "Gear Down")
                    ? "Leave the shifter in neutral, select this gear, then return to neutral. Skip gears your shifter does not have. A separate USB shifter works with all-device detection."
                : "Center steering and release pedals. Keep still for a moment, then move the desired input and return it to rest.";
            status = Keyboard ? "Ready" : "Waiting for stable rest…";
        }
        Changed?.Invoke();
    }

    // A pressed key, as its virtual-key code. False: it is the window's own, as Tab is. The game knows a
    // Shift, Ctrl or Alt by its left key.
    public bool Press(int key)
    {
        if (!Keyboard || wizard.Action is not { } action) return false;
        if (held != 0) return true;
        if (key == VirtualKey.Tab) return false;
        var (bound, watched) = key switch
        {
            VirtualKey.Shift or VirtualKey.LeftShift or VirtualKey.RightShift => (VirtualKey.LeftShift, VirtualKey.Shift),
            VirtualKey.Control or VirtualKey.LeftControl or VirtualKey.RightControl => (VirtualKey.LeftControl, VirtualKey.Control),
            VirtualKey.Menu or VirtualKey.LeftMenu or VirtualKey.RightMenu => (VirtualKey.LeftMenu, VirtualKey.Menu),
            _ => (key, key),
        };
        if (DrivingControls.KeyInput(bound) is not { } native) { Status = "That key is not supported. Try another."; return true; }
        held = watched; releaseAt = -1;
        pendingKey = new() { Action = action, Device = "Keyboard", DeviceType = "keyboard", DeviceId = "keyboard", Input = native };
        Status = DrivingInput.Description(pendingKey) + " — release to continue.";
        return true;
    }

    public void Poll() => Poll(Environment.TickCount64, key => GetAsyncKeyState(key) < 0);

    internal void Poll(long now, Func<int, bool> down)
    {
        if (wizard.Action is not { } action) return;
        if (Keyboard)
        {
            if (held == 0) return;
            if (down(held)) { releaseAt = -1; return; }
            if (releaseAt < 0) releaseAt = now;
            if (now - releaseAt >= 160) Next(pendingKey);
            return;
        }
        if (input is null || input.Devices.Count == 0) { Status = inputError ?? "Connect a device and Refresh, or choose Keyboard."; return; }
        if (!AllDevices && Device is null) { Status = "Select a device, or enable all-device detection."; return; }
        int ready = 0, axesReady = 0, connected = 0;
        foreach (var device in input.Devices)
        {
            if (!AllDevices && Device!.Id != device.Id) continue;
            if (!captures.TryGetValue(device.Id, out var capture)) captures[device.Id] = capture = new(device, action) { AxesOnly = Filter == 1, ButtonsOnly = Filter == 2 };
            var sample = input.Read(device); capture.Update(sample, now);
            if (sample.Connected != 0) ++connected;
            if (ReferenceEquals(active, capture) && sample.Connected == 0) { BeginStep(); Status = "Device disconnected. Reconnect and Refresh."; return; }
            if (capture.Ready) ++ready;
            if (capture.AxesReady) ++axesReady;
        }
        // Sample every device before choosing a candidate. A deliberate button
        // press must win over unrelated pedal/wheel movement in the same poll.
        active = DrivingCapture.ChooseActive(captures.Values, active);
        if (active is not null)
        {
            Status = DrivingInput.Description(active.Detected) + " — release / return to rest.";
            if (active.Completed is not null) Next(active.Completed);
        }
        else Status = ready > 0 ? Filter == 0 && axesReady == 0 ? "Buttons / hats ready — keep axes still briefly." : "Ready — move an axis or press a button."
            : connected > 0 ? "Waiting for stable rest…" : "Device disconnected. Reconnect and Refresh.";
    }

    public void Dispose() { input?.Dispose(); input = null; }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
}
