namespace GRIDAutosportVR.Wpf;

using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

// Keys, buttons, force feedback, the cockpit's wheel, and the seat with the panel that adjusts it in the car.
internal sealed partial class ControlsPage : LauncherPage
{
    // One row of Panel controls: an action of the in-game seat / HUD panel. The last ones have fixed keys.
    private sealed record PanelRow(KeyButton? Key, ComboBox Pad, Button Wheel, Button Clear);
    private readonly PanelRow[] panel;
    private int[] seatKeys = SeatKeys.Parse(SeatKeys.Default);
    private DrivingBinding?[] panelWheel = new DrivingBinding?[PanelControls.Count];
    private DrivingBinding? recenterDevice, flatDevice;

    public ControlsPage()
    {
        InitializeComponent();
        Include(Shortcuts, Driving);

        Join(choices =>
        {
            (recenterDevice, flatDevice) = (choices.RecenterDevice, choices.FlatDevice);
            RecenterDeviceName.Text = DeviceRecenter.Describe(recenterDevice); FlatDeviceName.Text = DeviceRecenter.Describe(flatDevice);
        }, choices => choices with { RecenterDevice = recenterDevice, FlatDevice = flatDevice });
        BindFlat.ToolTip = SettingHelp.For(nameof(Choices.FlatDevice));
        BindRecenter.Click += (_, _) => Bind("Recenter", "Recenter button: ", button => Host.Choices with { RecenterDevice = DeviceRecenter.For(button) });
        BindFlat.Click += (_, _) => Bind(FlatScreen.Action, "Flat screen button: ", button => Host.Choices with { FlatDevice = DeviceRecenter.For(button, FlatScreen.Action) });
        ClearRecenter.Click += (_, _) => Host.Change(Host.Choices with { RecenterDevice = null });
        ClearFlat.Click += (_, _) => Host.Change(Host.Choices with { FlatDevice = null });
        Join(KeepHorizonLevel, nameof(Choices.KeepHorizonLevel), c => c.KeepHorizonLevel, (c, value) => c with { KeepHorizonLevel = value });

        ForceFeedbackWeight.Range(Choices.FfbMinimumWeight, 100); ForceFeedbackStrength.Range(0, 100); ForceFeedbackVibration.Range(0, 100);
        RumbleStrength.Range(Choices.MinRumble, Choices.MaxRumble, Choices.RumbleStep); RumbleStrength.LargeStep = 50;
        EngineRumble.Range(0, 100, Choices.EffectStep); BrakeRumble.Range(0, 100, Choices.EffectStep);
        Join(ForceFeedbackOverride, nameof(Choices.ForceFeedbackOverride), c => c.ForceFeedbackOverride, (c, value) => c with { ForceFeedbackOverride = value });
        Join(ForceFeedbackWeight, nameof(Choices.ForceFeedbackWeight), c => c.ForceFeedbackWeight, (c, value) => c with { ForceFeedbackWeight = (int)value });
        Join(ForceFeedbackStrength, nameof(Choices.ForceFeedbackStrength), c => c.ForceFeedbackStrength, (c, value) => c with { ForceFeedbackStrength = (int)value });
        Join(ForceFeedbackVibration, nameof(Choices.ForceFeedbackVibration), c => c.ForceFeedbackVibration, (c, value) => c with { ForceFeedbackVibration = (int)value });
        Join(RumbleStrength, nameof(Choices.RumbleStrength), c => c.RumbleStrength, (c, value) => c with { RumbleStrength = (int)value });
        Join(EngineRumble, nameof(Choices.EngineRumble), c => c.EngineRumble, (c, value) => c with { EngineRumble = (int)value });
        Join(BrakeRumble, nameof(Choices.BrakeRumble), c => c.BrakeRumble, (c, value) => c with { BrakeRumble = (int)value });

        CockpitWheel.Fill(CockpitWheels.Labels);
        WheelRotation.Range(CockpitWheels.MinRotation, CockpitWheels.MaxRotation, 10);
        Join(CockpitWheel, nameof(Choices.CockpitWheel), c => c.CockpitWheel, (c, value) => c with { CockpitWheel = value });
        Join(WheelRotation, nameof(Choices.WheelRotation), c => c.WheelRotation, (c, value) => c with { WheelRotation = (int)value });
        Join(RemoveSteeringCorrections, nameof(Choices.RemoveSteeringCorrections), c => c.RemoveSteeringCorrections, (c, value) => c with { RemoveSteeringCorrections = value });

        foreach (var number in new[] { SeatRight, SeatForward, SeatUp })
        {
            number.Range(-SeatOffset.Limit / 10m, SeatOffset.Limit / 10m, .5m);
            number.ValueChanged += SeatEdited;
        }
        SeatCar.SelectionChanged += (_, _) => ShowSeat();
        ResetSeat.Click += (_, _) => { Fill(() => SeatRight.Value = SeatForward.Value = SeatUp.Value = 0); SeatEdited(); };
        ResetAllSeats.Click += (_, _) => { Host.Notice = SeatAdjustments.TryResetAll(); ShowSeat(); };

        panel = [.. Enumerable.Range(0, PanelControls.Count).Select(BuildPanelRow)];
        Join(ShowPanel, choices => choices with
        {
            SeatKeys = SeatKeys.Format(seatKeys), PanelPad = PanelPad.Format(panel.Select(row => row.Pad.Id())), PanelWheel = PanelWheel.Format(panelWheel),
        });
        PanelDefaults.Click += (_, _) => Host.Change(Host.Choices with { SeatKeys = SeatKeys.Default, PanelPad = PanelPad.Default }, PanelControls.DefaultsNotice);
        PanelWheelDpad.Click += (_, _) =>
        {
            var (bindings, message) = PanelWheel.BindConnectedDpad(panelWheel, Host.Handle);
            if (bindings is not null) Host.Change(Host.Choices with { PanelWheel = PanelWheel.Format(bindings) });
            Host.Notice = message;
        };

        foreach (var (note, text) in new[]
        {
            (ShortcutNote, SettingHelp.ShortcutNotes), (DeviceButtonNote, SettingHelp.DeviceButtonNotes), (AlignmentNote, SettingHelp.AlignmentNotes), (DrivingRuntimeNote, DrivingControls.RuntimeNotice),
            (DrivingNote, SettingHelp.DrivingNotes), (ForceFeedbackNote, SettingHelp.ForceFeedbackNotes), (RumbleNote, SettingHelp.RumbleNotes), (RumbleEffectNote, SettingHelp.RumbleEffectNotes),
            (CockpitWheelNote, SettingHelp.CockpitWheelNotes), (SteeringNote, SettingHelp.SteeringCorrectionNotes), (SeatNote, SettingHelp.SeatNotes), (PanelNote, SettingHelp.PanelNotes),
        }) note.Note = text;
    }

    public override string Title => "Controls";
    public override string Top => "Keyboard shortcuts";
    public override IReadOnlyList<Section> Sections => [ButtonsSection, AlignmentSection, DrivingSection, FeedbackSection, WheelSection, SeatSection, PanelSection];
    public override string Lead => "Keys and buttons that work while the game runs, your wheel's feel, and where you sit.";

    public override void ShowState(LauncherActions can, Choices choices)
    {
        base.ShowState(can, choices);
        BindRecenter.IsEnabled = BindFlat.IsEnabled = can.Idle;
        ClearRecenter.IsEnabled = can.Idle && recenterDevice is not null;
        ClearFlat.IsEnabled = can.Idle && flatDevice is not null;
        ForceFeedback.IsEnabled = choices.ForceFeedbackOverride;
        WheelRotation.IsEnabled = choices.CockpitWheel != CockpitWheels.Game;
        Seat.IsEnabled = can.Seat;
        PanelRows.IsEnabled = PanelActions.IsEnabled = can.Editable;
    }

    // A controller or wheel button from the binding window becomes part of the choices.
    private void Bind(string action, string trouble, Func<DrivingBinding, Choices> set, Func<DrivingBinding, string?>? notice = null)
    {
        try { if (Host.Dialogs.Button(action) is { } button) Host.Change(set(button), notice?.Invoke(button)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { Host.Notice = trouble + error.Message; }
    }

    // ==== Seat: saved for the chosen car as soon as a value changes, apart from the launcher's settings ====

    public override void ShowCatalog(ContentCatalog catalog)
    {
        base.ShowCatalog(catalog);
        Fill(() => { SeatCar.ItemsSource = catalog.Cars; SeatCar.SelectedItem = catalog.Cars.FirstOrDefault(car => car.Id == Host.Choices.Car) ?? catalog.Cars.FirstOrDefault(); });
    }

    public override void Refresh() { base.Refresh(); ShowSeat(); }

    private void ShowSeat() => Fill(() =>
    {
        var (saved, summary) = SeatAdjustments.Describe((SeatCar.SelectedItem as CarItem)?.Id);
        SeatSummary.Text = summary;
        if (saved is not { } offset) return;
        SeatRight.Value = offset.Right / 10m; SeatForward.Value = offset.Forward / 10m; SeatUp.Value = offset.Up / 10m;
    });

    private void SeatEdited()
    {
        if (Showing || SeatCar.SelectedItem is not CarItem car) return;
        if (SeatAdjustments.TrySet(car.Id, SeatOffset.FromCentimetres(SeatRight.Value, SeatUp.Value, SeatForward.Value)) is { } problem) Host.Notice = problem;
        ShowSeat();
    }

    // ==== Panel controls: a key, an Xbox button and a wheel button for each action, all working at once ====

    private PanelRow BuildPanelRow(int index)
    {
        if (index == 0) PanelRows.Children.Add(Row("", Heading("Keyboard"), Heading("Xbox controller"), Heading("Wheel"), null));
        var action = PanelControls.Actions[index];
        var key = index >= SeatKeys.Count ? null : new KeyButton
        {
            Name = "SeatKey" + index, MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new(4, 0, 4, 0), Purpose = action + " key", Prompt = ShortcutCapture.SeatPrompt(index), Pressed = (code, modifiers) => Take(ShortcutCapture.Seat(Host.Choices, index, code, modifiers)),
        };
        var pad = new ComboBox { Name = "PanelPad" + index };
        pad.Fill(PanelPad.Buttons.Select(button => (button.Name, button.Label)));
        pad.SelectionChanged += (_, _) => PadEdited(index);
        AutomationProperties.SetName(pad, action + " controller button");
        var wheel = new Button { Name = "PanelWheel" + index, Padding = new(8, 0, 8, 0) };
        wheel.Click += (_, _) => Bind(action, "Wheel button: ", button => Host.Choices with { PanelWheel = PanelWheel.Format(PanelWheel.Bind(panelWheel, index, button)) },
            button => button.DeviceType == "xinput_pad" ? PanelControls.XboxOnWheelNotice : null);
        var clear = new Button { Name = "PanelWheelClear" + index, ToolTip = "Clear", Padding = new() };
        clear.SetResourceReference(StyleProperty, "Symbol"); clear.Content = "\uE711";
        AutomationProperties.SetName(clear, "Clear " + action + " wheel button");
        clear.Click += (_, _) =>
        {
            var left = panelWheel.ToArray(); left[index] = null;
            Host.Change(Host.Choices with { PanelWheel = PanelWheel.Format(left) });
        };
        PanelRows.Children.Add(Row(action, key ?? (FrameworkElement)new TextBlock { Text = PanelControls.FixedKeys[index - SeatKeys.Count], VerticalAlignment = VerticalAlignment.Center, Margin = new(9, 0, 0, 0) }, pad, wheel, clear));
        return new(key, pad, wheel, clear);

        static TextBlock Heading(string text) { var heading = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Bottom }; heading.SetResourceReference(StyleProperty, "Hint"); return heading; }

        static SettingRow Row(string label, FrameworkElement key, FrameworkElement pad, FrameworkElement wheel, FrameworkElement? clear)
        {
            var cells = new Grid();
            foreach (var width in new[] { new GridLength(1.15, GridUnitType.Star), new(8), new(1.35, GridUnitType.Star), new(8), new(1.2, GridUnitType.Star), new(4), new(34) }) cells.ColumnDefinitions.Add(new() { Width = width });
            foreach (var (part, column) in new[] { (key, 0), (pad, 2), (wheel, 4), (clear, 6) })
                if (part is not null) { Grid.SetColumn(part, column); cells.Children.Add(part); }
            return new() { Label = label, Content = cells, Margin = new(0, 0, 0, 6) };
        }
    }

    private void ShowPanel(Choices choices)
    {
        seatKeys = SeatKeys.TryParse(choices.SeatKeys, out var keys) ? keys : SeatKeys.Parse(SeatKeys.Default);
        var pads = PanelPad.TryParse(choices.PanelPad, out var names) ? names : PanelPad.Parse(PanelPad.Default);
        panelWheel = PanelWheel.Shown(choices.PanelWheel);
        for (var i = 0; i < panel.Length; ++i)
        {
            var (key, pad, wheel, clear) = panel[i];
            if (key is not null) key.Label = SeatKeys.Label(seatKeys[i]);
            pad.Pick(pads[i]);
            var bound = panelWheel[i] is { } binding ? DrivingInput.Description(binding) : null;
            wheel.Content = new TextBlock { Text = bound ?? "Bind…", TextTrimming = TextTrimming.CharacterEllipsis };
            wheel.ToolTip = bound; clear.IsEnabled = bound is not null;
            AutomationProperties.SetName(wheel, PanelControls.Actions[i] + " wheel button: " + (bound ?? "none"));
        }
    }

    // A button works for one action: chosen for another, it moves there.
    private void PadEdited(int index)
    {
        if (Showing) return;
        var chosen = panel[index].Pad.Id();
        var (names, from) = PanelPad.Assign(panel.Select(row => row.Pad.Id()), index, chosen);
        if (from >= 0) Host.Change(Host.Choices with { PanelPad = PanelPad.Format(names) }, PanelControls.MovedNotice(PanelPad.Label(chosen), from, index));
        else Edit();
    }
}
