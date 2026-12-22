namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// What the next VR launch will do: the size it renders, on which headset, with which preset and career.
// During a launch its steps come first, and the last session's frame rate makes room for them.
internal sealed partial class NextLaunchPanel : UserControl
{
    internal sealed record Step(string Text, bool Done, bool Now);

    public NextLaunchPanel()
    {
        InitializeComponent();
        RefreshHeadset.ToolTip = "Read the connected headset's recommended resolution through the 32-bit OpenXR runtime.";
        RefreshHeadset.Click += (_, _) => Refresh?.Invoke();
    }

    public event Action? Refresh;

    // steps: null when no launch is running and none has just failed.
    public void ShowLaunch(string title, IReadOnlyList<LaunchStep>? steps, string tips, bool failed)
    {
        Launch.Visibility = Shown(steps is not null);
        Measured.Visibility = Shown(steps is null || failed);
        LaunchTitle.Text = title;
        Steps.ItemsSource = steps?.Select(step => new Step(step.Text, step.State == LaunchStepState.Done, step.State is LaunchStepState.Current or LaunchStepState.Failed)).ToArray();
        Tips.Text = tips; Tips.Visibility = Shown(tips.Length > 0);
    }

    public void ShowSettings(HeadsetResolution? headset, Choices choices)
    {
        Preset.Text = GraphicsPresetEditor.PresetName(choices);
        var limits = headset?.Limits(choices.VrRenderScale, choices.FieldOfViewX, choices.FieldOfViewY) ?? [];
        Limits.Text = string.Join(Environment.NewLine, limits); Limits.Visibility = Shown(limits.Count > 0);
        Size.Visibility = Shown(headset is not null);
        if (headset is null)
        {
            SizeNote.Text = HeadsetResolution.NotRead;
            Headset.Text = "Not read yet";
            return;
        }
        var render = headset.LaunchRender(choices.VrRenderScale, choices.FieldOfViewX, choices.FieldOfViewY);
        Size.Text = $"{render.Width} × {render.Height}";
        SizeNote.Text = $"Pixels rendered per eye, at {render.Scale}% scale" + (!render.Cropped ? "" : render.FovX == render.FovY ? $" and {render.FovX}% field of view"
            : $" and a field of view {render.FovX}% wide and {render.FovY}% high");
        Headset.Text = $"{headset.Headset} · {headset.Runtime}";
    }

    public void ShowCareer(string? name, string? problem)
    {
        Career.Text = name; Career.Visibility = Shown(name is not null);
        CareerProblem.Text = problem; CareerProblem.Visibility = Shown(problem is not null);
    }

    public void ShowLast(VrPerformance? last)
    {
        Rate.Visibility = Shown(last is { Usable: true });
        if (last is not { Usable: true })
        {
            LastSession.Text = last?.Describe() ?? VrPerformance.LastSession(null);
            return;
        }
        Fps.Text = $"{last.FpsMedian:0}"; FpsNote.Text = $"FPS median, headset {last.DisplayHz:0} Hz";
        Held.Share = 1 - last.DipShare;
        LastSession.Text = char.ToUpperInvariant(last.Verdict[0]) + last.Verdict[1..] + ".";
        LastSession.ToolTip = VrPerformance.LastSession(last);
    }

    private static Visibility Shown(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
}
