// The in-game seat / HUD panel's controls (bridge/seat.cpp), set under Controls -> Seat -> Panel
// controls: one row per action, with a keyboard key (SeatKeys), an Xbox controller button
// (PanelPad) and a wheel button (PanelWheel). All three work at once. The bridge reads keyboard and
// controller itself; the launcher watches the wheel buttons during a VR session and writes the
// actions they hold to the session folder (panel-wheel.state), as it does for the recenter button.
using System.Globalization;
using System.Text.Json;

namespace GRIDAutosportVR;

internal static class PanelControls
{
    // bridge_api.h PanelAction order.
    public static readonly string[] Actions =
    [
        "Open / save and close", "Up", "Down", "Back / closer", "Forward / further", "Sideways left", "Sideways right",
        "HUD smaller", "HUD larger", "Seat / HUD page", "Save and close", "Cancel", "Reset this page",
    ];
    public const int Count = 13, Save = 10, Cancel = 11, Reset = 12;
    // The keyboard's own keys for save, cancel and reset (not rebindable).
    public static readonly string[] FixedKeys = ["Enter", "Esc", "Backspace"];

    public const string DefaultsNotice = "Panel keys and controller buttons reset (Tab, the arrows, - and +, H; left stick click, D-pad, LB / RB, LT / RT, X, A, B, Y). Save settings or launch to keep them.",
        XboxOnWheelNotice = "That is an Xbox controller button: the Xbox controller column already reads it, and wheel column buttons are not kept from the game.";
    public static string MovedNotice(string button, int from, int to) => $"{button} moved from {Actions[from]} to {Actions[to]}.";
}

// Xbox controller buttons per action, as short names (or "none"), in PanelControls.Actions order.
internal static class PanelPad
{
    public const string None = "none";
    public const string Default = "ls,up,down,left,right,lb,rb,lt,rt,x,a,b,y";
    // Name, label and the bridge's mask (XINPUT_GAMEPAD buttons; 0x10000 / 0x20000 the triggers).
    public static readonly (string Name, string Label, int Mask)[] Buttons =
    [
        (None, "None", 0), ("a", "A", 0x1000), ("b", "B", 0x2000), ("x", "X", 0x4000), ("y", "Y", 0x8000),
        ("lb", "LB", 0x100), ("rb", "RB", 0x200), ("lt", "LT", 0x10000), ("rt", "RT", 0x20000),
        ("up", "D-pad up", 0x1), ("down", "D-pad down", 0x2), ("left", "D-pad left", 0x4), ("right", "D-pad right", 0x8),
        ("view", "View", 0x20), ("menu", "Menu", 0x10), ("ls", "Left stick click", 0x40), ("rs", "Right stick click", 0x80),
    ];

    public static string[] Parse(string value)
    {
        var names = value.Split(',');
        if (names.Length != PanelControls.Count || !names.All(n => Buttons.Any(b => b.Name == n)))
            throw new FormatException("Unsupported controller buttons for the seat panel.");
        var bound = names.Where(n => n != None).ToArray();
        if (bound.Distinct().Count() != bound.Length) throw new FormatException("A controller button is used twice in the seat panel.");
        return names;
    }
    public static bool TryParse(string value, out string[] names)
    {
        try { names = Parse(value); return true; }
        catch (FormatException) { names = []; return false; }
    }
    public static string Format(IEnumerable<string> names) => string.Join(',', names);
    public static string Label(string name) => Buttons.First(b => b.Name == name).Label;
    // A button chosen for one action leaves the action that had it (MovedFrom, or -1).
    public static (string[] Names, int MovedFrom) Assign(IEnumerable<string> names, int index, string name)
    {
        var assigned = names.ToArray();
        assigned[index] = None;
        var from = name == None ? -1 : Array.IndexOf(assigned, name);
        if (from >= 0) assigned[from] = None;
        assigned[index] = name;
        return (assigned, from);
    }
    // -gasvrpanelpad: one hex mask per action.
    public static string Argument(string value) =>
        "-gasvrpanelpad=" + string.Join(',', Parse(value).Select(n => Buttons.First(b => b.Name == n).Mask.ToString("x", CultureInfo.InvariantCulture)));
}

// Wheel (or any DirectInput controller) buttons and D-pad directions per action, kept in the settings
// as a JSON array of bindings or nulls; "" when none is bound.
internal static class PanelWheel
{
    internal const string StateFile = "panel-wheel.state";

    public static DrivingBinding?[] Parse(string value)
    {
        if (value.Length == 0) return new DrivingBinding?[PanelControls.Count];
        if (value.Length > 32768) throw new JsonException("panelWheel exceeds its size limit.");
        var bindings = JsonSerializer.Deserialize<DrivingBinding?[]>(value) ?? throw new JsonException("panelWheel is empty.");
        if (bindings.Length != PanelControls.Count) throw new JsonException("panelWheel needs one entry per panel action.");
        foreach (var binding in bindings) if (binding is not null) Validate(binding);
        return bindings;
    }
    public static string Format(DrivingBinding?[] bindings) =>
        bindings.All(b => b is null) ? "" : JsonSerializer.Serialize(bindings);
    public static bool Any(string value) => value.Length != 0 && Parse(value).Any(b => b is not null);

    public static void Validate(DrivingBinding binding)
    {
        try { new DrivingControls { Bindings = [binding with { Action = "Change View" }] }.Validate(); }
        catch (IOException error) { throw new JsonException(error.Message); }
        if (binding.Keyboard || DrivingInput.IsAxis(binding))
            throw new JsonException("Seat panel wheel controls need a wheel or controller button or D-pad direction.");
    }

    // The bindings with a wheel button for one action; another action with the same button loses it.
    public static DrivingBinding?[] Bind(DrivingBinding?[] bindings, int index, DrivingBinding button)
    {
        var binding = button with { Action = "Seat panel: " + PanelControls.Actions[index] };
        Validate(binding);
        var bound = bindings.Select(b => b is not null && b.DeviceId == binding.DeviceId && b.Input == binding.Input ? null : b).ToArray();
        bound[index] = binding;
        return bound;
    }

    // As shown: a value that cannot be read binds nothing.
    public static DrivingBinding?[] Shown(string value)
    {
        try { return Parse(value); }
        catch (Exception error) when (error is JsonException or IOException) { return new DrivingBinding?[PanelControls.Count]; }
    }

    // The D-pad of the first connected wheel or other DirectInput controller, and the message. No
    // bindings: none is connected, or it cannot be used.
    public static (DrivingBinding?[]? Bindings, string Notice) BindConnectedDpad(DrivingBinding?[] bindings, nint window)
    {
        try
        {
            using var input = new DrivingInput(window);
            if (input.Devices.FirstOrDefault(device => !device.Xbox) is not { } device) return (null, "No wheel is connected. Connect it, then try again.");
            return (BindDpad(bindings, device.Id, device.Name, device.Product),
                $"{device.Name}: its D-pad moves the seat and HUD. Bind open, save and cancel to spare buttons below, or use the keyboard or controller for them.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or DllNotFoundException) { return (null, "Wheel D-pad: " + error.Message); }
    }

    // The bindings with a device's D-pad (hat) as up, down, back and forward.
    public static DrivingBinding?[] BindDpad(DrivingBinding?[] bindings, string deviceId, string device, string product)
    {
        var bound = bindings.ToArray();
        foreach (var (direction, i) in new[] { "up", "down", "left", "right" }.Select((d, i) => (d, i)))
        {
            var binding = new DrivingBinding
            {
                Action = "Seat panel: " + PanelControls.Actions[1 + i], DeviceId = deviceId, Device = device, DeviceType = product, Input = "di_dpad_0_" + direction,
            };
            Validate(binding);
            bound[1 + i] = binding;
        }
        return bound;
    }

    // The actions held now, one bit per action (the bridge's panel-wheel.state mask).
    public static int Held(DrivingBinding?[] bindings, Func<DrivingBinding, bool> down)
    {
        var mask = 0;
        for (var i = 0; i < bindings.Length; ++i) if (bindings[i] is { } binding && down(binding)) mask |= 1 << i;
        return mask;
    }

    // Polls the bound devices every 20 ms until disposed and writes "SEQUENCE MASK" to the session's
    // panel-wheel.state whenever the actions held change. Read-only, nonexclusive input.
    public static IDisposable Watch(string sessionFolder, DrivingBinding?[] bindings, Action<string> record)
    {
        var stop = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            int presses = 0, sequence = 0, last = 0;
            var path = Path.Combine(sessionFolder, StateFile);
            try
            {
                using var window = DesktopServices.Current.CreateHiddenWindow(); // DirectInput needs a window handle.
                var handle = window.Handle;
                DrivingInput? input = null;
                var devices = new Dictionary<string, DrivingInput.Device?>(StringComparer.OrdinalIgnoreCase);
                long refreshAt = 0;
                try
                {
                    while (!stop.IsSet)
                    {
                        var now = Environment.TickCount64;
                        if (now >= refreshAt && bindings.Any(b => b is not null && devices.GetValueOrDefault(Key(b)) is null))
                        {
                            input?.Dispose(); input = new DrivingInput(handle); devices.Clear();
                            foreach (var binding in bindings.OfType<DrivingBinding>())
                                devices[Key(binding)] = input.Devices.FirstOrDefault(d => d.Id.Equals(binding.DeviceId, StringComparison.OrdinalIgnoreCase) &&
                                                                                         d.Product.Equals(binding.DeviceType, StringComparison.OrdinalIgnoreCase));
                            refreshAt = now + 2000;
                        }
                        var samples = new Dictionary<string, DrivingInput.Sample>(StringComparer.OrdinalIgnoreCase);
                        foreach (var (key, device) in devices)
                            if (device is not null && input is not null)
                            {
                                var sample = input.Read(device);
                                samples[key] = sample;
                                if (sample.Connected == 0) devices[key] = null;
                            }
                        var held = Held(bindings, b => samples.TryGetValue(Key(b), out var s) && DeviceRecenter.Down(b, s));
                        if (held != last)
                        {
                            presses += System.Numerics.BitOperations.PopCount((uint)(held & ~last));
                            last = held;
                            try
                            {
                                var temporary = path + ".tmp";
                                File.WriteAllText(temporary, string.Create(CultureInfo.InvariantCulture, $"{++sequence} {held}"));
                                File.Move(temporary, path, true);
                            }
                            catch (IOException) { last = -1; } // The bridge is reading it: written again next time.
                            catch (UnauthorizedAccessException) { last = -1; }
                        }
                        window.HandleMessages();
                        stop.Wait(20);
                    }
                }
                finally { input?.Dispose(); }
                record($"Seat panel wheel controls: {presses} press(es).");
            }
            catch (Exception error) { record("Seat panel wheel controls stopped: " + error.Message); }
        }) { IsBackground = true, Name = "Seat panel wheel controls" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return new Stopper(() => { stop.Set(); thread.Join(2000); });
    }

    private static string Key(DrivingBinding binding) => binding.DeviceId + "|" + binding.DeviceType;

    private sealed class Stopper(Action stop) : IDisposable
    {
        private Action? pending = stop;
        public void Dispose() { Interlocked.Exchange(ref pending, null)?.Invoke(); }
    }
}
