namespace GRIDAutosportVR.Wpf;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// The shapes the launcher draws itself: the logo's slashes, the slanted Launch VR, flags and the
// frame rate bar.

// Slanted strokes leaning like the logo's: three beside a page title, one beside the current page and
// each launch step.
internal sealed class Slashes : FrameworkElement
{
    private const double Lean = .325, Gap = 4; // Lean: 18 degrees.

    public static readonly DependencyProperty FillProperty = Affects(nameof(Fill), typeof(Brush), null);
    public static readonly DependencyProperty CountProperty = Affects(nameof(Count), typeof(int), 1);
    public static readonly DependencyProperty StrokeWidthProperty = Affects(nameof(StrokeWidth), typeof(double), 6d);
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public int Count { get => (int)GetValue(CountProperty); set => SetValue(CountProperty, value); }
    public double StrokeWidth { get => (double)GetValue(StrokeWidthProperty); set => SetValue(StrokeWidthProperty, value); }

    private static DependencyProperty Affects(string name, Type type, object? value) => DependencyProperty.Register(name, type, typeof(Slashes),
        new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    // Height is always set where one is used.
    protected override Size MeasureOverride(Size available) => new(Count * StrokeWidth + (Count - 1) * Gap + Height * Lean, Height);

    protected override void OnRender(DrawingContext context)
    {
        var lean = ActualHeight * Lean;
        for (var i = 0; i < Count; ++i)
        {
            var left = i * (StrokeWidth + Gap);
            context.DrawGeometry(Fill, null, Shape.Of(new(left + lean, 0), new(left + lean + StrokeWidth, 0), new(left + StrokeWidth, ActualHeight), new(left, ActualHeight)));
        }
    }
}

internal static class Shape
{
    internal static Geometry Of(params Point[] corners)
    {
        var geometry = new StreamGeometry();
        using (var draw = geometry.Open()) { draw.BeginFigure(corners[0], true, true); draw.PolyLineTo(corners[1..], true, false); }
        geometry.Freeze();
        return geometry;
    }
}

// The surface of Launch VR: its left edge leans by Cut. Only the shape itself takes clicks.
internal sealed class SlantedSurface : Decorator
{
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(SlantedSurface),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty EdgeProperty = DependencyProperty.Register(nameof(Edge), typeof(Brush), typeof(SlantedSurface),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty EdgeWidthProperty = DependencyProperty.Register(nameof(EdgeWidth), typeof(double), typeof(SlantedSurface),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Edge { get => (Brush?)GetValue(EdgeProperty); set => SetValue(EdgeProperty, value); }
    public double EdgeWidth { get => (double)GetValue(EdgeWidthProperty); set => SetValue(EdgeWidthProperty, value); }

    protected override void OnRender(DrawingContext context)
    {
        var cut = ActualHeight * .3;
        var inset = EdgeWidth / 2;
        context.DrawGeometry(Fill, Edge is null ? null : new Pen(Edge, EdgeWidth), Shape.Of(new(cut + inset, inset), new(ActualWidth - inset, inset), new(ActualWidth - inset, ActualHeight - inset), new(inset * 2, ActualHeight - inset)));
    }
}

// The race flag beside the status. The words next to it say the same, so it has no name of its own.
internal sealed class FlagMark : FrameworkElement
{
    public static readonly DependencyProperty FlagProperty = DependencyProperty.Register(nameof(Flag), typeof(LauncherFlag), typeof(FlagMark),
        new FrameworkPropertyMetadata(LauncherFlag.Green, FrameworkPropertyMetadataOptions.AffectsRender, (mark, _) => ((FlagMark)mark).Colour()));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(FlagMark),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public LauncherFlag Flag { get => (LauncherFlag)GetValue(FlagProperty); set => SetValue(FlagProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    public FlagMark() => Colour();
    private void Colour() { if (Flag != LauncherFlag.Chequered) SetResourceReference(FillProperty, "Flag" + Flag); }

    protected override void OnRender(DrawingContext context)
    {
        var area = new Rect(RenderSize);
        if (Flag != LauncherFlag.Chequered) { context.DrawRectangle(Fill, null, area); return; }
        context.DrawRectangle(Brushes.White, null, area);
        const int columns = 6, rows = 4;
        for (var i = 0; i < columns * rows; ++i)
            if ((i / columns + i % columns) % 2 == 0)
                context.DrawRectangle(Brushes.Black, null, new(i % columns * area.Width / columns, i / columns * area.Height / rows, area.Width / columns, area.Height / rows));
        context.DrawRectangle(null, new Pen(Brushes.Gray, 1), new(.5, .5, area.Width - 1, area.Height - 1));
    }
}

// The cells of segmented keys, together as wide as there is room for (the list's MaxWidth): equally
// wide, or by their words when one of them needs more than its share.
internal sealed class KeyCells : Panel
{
    protected override Size MeasureOverride(Size available)
    {
        var tallest = 0d;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new(double.PositiveInfinity, available.Height));
            tallest = Math.Max(tallest, child.DesiredSize.Height);
        }
        return new(double.IsInfinity(available.Width) ? InternalChildren.Count * Words().DefaultIfEmpty().Max() : available.Width, tallest);
    }

    private IEnumerable<double> Words() => InternalChildren.Cast<UIElement>().Select(child => child.DesiredSize.Width);

    protected override Size ArrangeOverride(Size size)
    {
        if (InternalChildren.Count == 0) return size;
        var share = size.Width / InternalChildren.Count;
        var spare = Words().Max() <= share ? (double?)null : (size.Width - Words().Sum()) / InternalChildren.Count;
        var left = 0d;
        foreach (UIElement child in InternalChildren)
        {
            var right = left + (spare is { } more ? child.DesiredSize.Width + more : share);
            // Whole pixels: the lines between the cells stay sharp.
            child.Arrange(new(Math.Round(left), 0, Math.Max(0, Math.Round(right) - Math.Round(left)), size.Height));
            left = right;
        }
        return size;
    }
}

// Cells filled up to Share: the seconds of the last session that held the headset's rate, or the steps
// done of the binding wizard.
internal sealed class RateBar : FrameworkElement
{
    private const double Gap = 3;
    public static readonly DependencyProperty CellsProperty = DependencyProperty.Register(nameof(Cells), typeof(int), typeof(RateBar),
        new FrameworkPropertyMetadata(10, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ShareProperty = DependencyProperty.Register(nameof(Share), typeof(double), typeof(RateBar),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(RateBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty EmptyProperty = DependencyProperty.Register(nameof(Empty), typeof(Brush), typeof(RateBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty EdgeProperty = DependencyProperty.Register(nameof(Edge), typeof(Brush), typeof(RateBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public int Cells { get => (int)GetValue(CellsProperty); set => SetValue(CellsProperty, value); }
    public double Share { get => (double)GetValue(ShareProperty); set => SetValue(ShareProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Empty { get => (Brush?)GetValue(EmptyProperty); set => SetValue(EmptyProperty, value); }
    public Brush? Edge { get => (Brush?)GetValue(EdgeProperty); set => SetValue(EdgeProperty, value); }

    internal static int Filled(double share, int cells = 10) => (int)Math.Clamp(Math.Floor(share * cells + 1e-9), 0, cells); // Rounded down: a full bar held every second.

    protected override void OnRender(DrawingContext context)
    {
        var width = (ActualWidth - Gap * (Cells - 1)) / Cells;
        if (width <= 0) return;
        var edge = Edge is null ? null : new Pen(Edge, 1);
        for (var i = 0; i < Cells; ++i)
            context.DrawRectangle(i < Filled(Share, Cells) ? Fill : Empty, edge, new(i * (width + Gap), 0, width, ActualHeight));
    }
}

// An input axis as it is now, drawn at once and never animated, with a mark where it rests: in the
// middle, or at the left end for a trigger (Positive). The number beside it says the same.
internal sealed class AxisMeter : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = Affects(nameof(Value), typeof(double?));
    public static readonly DependencyProperty TrackProperty = Affects(nameof(Track), typeof(Brush)), FillProperty = Affects(nameof(Fill), typeof(Brush)),
        RestProperty = Affects(nameof(Rest), typeof(Brush)), EdgeProperty = Affects(nameof(Edge), typeof(Brush));
    public double? Value { get => (double?)GetValue(ValueProperty); set => SetValue(ValueProperty, value); } // -1 to 1; null: no such axis.
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Rest { get => (Brush?)GetValue(RestProperty); set => SetValue(RestProperty, value); }
    public Brush? Edge { get => (Brush?)GetValue(EdgeProperty); set => SetValue(EdgeProperty, value); }
    public bool Positive { get; set; }

    private static DependencyProperty Affects(string name, Type type) => DependencyProperty.Register(name, type, typeof(AxisMeter),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    // The filled part, from its left end to its right one.
    internal static (double Left, double Right) Filled(double value, bool positive, double width)
    {
        var rest = positive ? 0 : width / 2;
        var now = (positive ? Math.Clamp(value, 0, 1) : (Math.Clamp(value, -1, 1) + 1) / 2) * width;
        return (Math.Min(rest, now), Math.Max(rest, now));
    }

    protected override void OnRender(DrawingContext context)
    {
        context.DrawRectangle(Track, Edge is null ? null : new Pen(Edge, 1), new(RenderSize));
        if (Value is not { } value) return;
        var (left, right) = Filled(value, Positive, ActualWidth);
        context.DrawRectangle(Fill, null, new(left, 0, right - left, ActualHeight));
        context.DrawRectangle(Rest, null, new(Positive ? 0 : Math.Round(ActualWidth / 2) - 1, 0, 2, ActualHeight));
    }
}
