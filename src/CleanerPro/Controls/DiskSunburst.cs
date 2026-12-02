using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CleanerPro.Controls;

public sealed record SunburstSegment(string Label, string ValueText, double Value, Color Color);

/// <summary>
/// Visualização radial do disco:
///  • anel externo  — uso do disco (usado / recuperável / livre)
///  • anel de progresso — durante a limpeza
///  • anel interno  — categorias recuperáveis, coloridas por grupo, com destaque ao passar o mouse
///  • varredura giratória durante a análise
/// </summary>
public sealed class DiskSunburst : FrameworkElement
{
    // ─────────── Entradas ───────────
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(IEnumerable), typeof(DiskSunburst), new PropertyMetadata(null, OnSegmentsChanged));

    public static readonly DependencyProperty UsedFractionProperty = DependencyProperty.Register(
        nameof(UsedFraction), typeof(double), typeof(DiskSunburst), new PropertyMetadata(0.0, OnAnimatedInputChanged));

    public static readonly DependencyProperty RecoverableFractionProperty = DependencyProperty.Register(
        nameof(RecoverableFraction), typeof(double), typeof(DiskSunburst), new PropertyMetadata(0.0, OnAnimatedInputChanged));

    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(DiskSunburst), new PropertyMetadata(0.0, OnAnimatedInputChanged));

    public static readonly DependencyProperty ShowProgressProperty = DependencyProperty.Register(
        nameof(ShowProgress), typeof(bool), typeof(DiskSunburst), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowDiskRingProperty = DependencyProperty.Register(
        nameof(ShowDiskRing), typeof(bool), typeof(DiskSunburst), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsScanningProperty = DependencyProperty.Register(
        nameof(IsScanning), typeof(bool), typeof(DiskSunburst), new PropertyMetadata(false, OnScanningChanged));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(DiskSunburst), new FrameworkPropertyMetadata(Solid(Color.FromArgb(18, 255, 255, 255)), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UsedBrushProperty = DependencyProperty.Register(
        nameof(UsedBrush), typeof(Brush), typeof(DiskSunburst), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HighlightColorProperty = DependencyProperty.Register(
        nameof(HighlightColor), typeof(Color), typeof(DiskSunburst), new FrameworkPropertyMetadata(Colors.MediumAquamarine, FrameworkPropertyMetadataOptions.AffectsRender));

    // ─────────── Saídas (hover) ───────────
    public static readonly DependencyProperty HoveredLabelProperty = DependencyProperty.Register(
        nameof(HoveredLabel), typeof(string), typeof(DiskSunburst), new PropertyMetadata(""));
    public static readonly DependencyProperty HoveredValueProperty = DependencyProperty.Register(
        nameof(HoveredValue), typeof(string), typeof(DiskSunburst), new PropertyMetadata(""));
    public static readonly DependencyProperty HoveredShareProperty = DependencyProperty.Register(
        nameof(HoveredShare), typeof(string), typeof(DiskSunburst), new PropertyMetadata(""));
    public static readonly DependencyProperty HasHoverProperty = DependencyProperty.Register(
        nameof(HasHover), typeof(bool), typeof(DiskSunburst), new PropertyMetadata(false));

    // ─────────── Estado interno animado ───────────
    private static readonly DependencyProperty RevealProperty = Internal("Reveal", 1.0);
    private static readonly DependencyProperty SweepProperty = Internal("Sweep", -90.0);
    private static readonly DependencyProperty AnimUsedProperty = Internal("AnimUsed", 0.0);
    private static readonly DependencyProperty AnimRecoverableProperty = Internal("AnimRecoverable", 0.0);
    private static readonly DependencyProperty AnimProgressProperty = Internal("AnimProgress", 0.0);
    private static readonly DependencyProperty HoverGrowProperty = Internal("HoverGrow", 0.0);

    private static DependencyProperty Internal(string name, double initial) =>
        DependencyProperty.Register(name, typeof(double), typeof(DiskSunburst),
            new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));

    private List<SunburstSegment> _items = [];
    private int _hover = -1;

    public IEnumerable? Segments { get => (IEnumerable?)GetValue(SegmentsProperty); set => SetValue(SegmentsProperty, value); }
    public double UsedFraction { get => (double)GetValue(UsedFractionProperty); set => SetValue(UsedFractionProperty, value); }
    public double RecoverableFraction { get => (double)GetValue(RecoverableFractionProperty); set => SetValue(RecoverableFractionProperty, value); }
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public bool ShowProgress { get => (bool)GetValue(ShowProgressProperty); set => SetValue(ShowProgressProperty, value); }
    public bool ShowDiskRing { get => (bool)GetValue(ShowDiskRingProperty); set => SetValue(ShowDiskRingProperty, value); }
    public bool IsScanning { get => (bool)GetValue(IsScanningProperty); set => SetValue(IsScanningProperty, value); }
    public Brush TrackBrush { get => (Brush)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public Brush UsedBrush { get => (Brush)GetValue(UsedBrushProperty); set => SetValue(UsedBrushProperty, value); }
    public Color HighlightColor { get => (Color)GetValue(HighlightColorProperty); set => SetValue(HighlightColorProperty, value); }
    public string HoveredLabel { get => (string)GetValue(HoveredLabelProperty); private set => SetValue(HoveredLabelProperty, value); }
    public string HoveredValue { get => (string)GetValue(HoveredValueProperty); private set => SetValue(HoveredValueProperty, value); }
    public string HoveredShare { get => (string)GetValue(HoveredShareProperty); private set => SetValue(HoveredShareProperty, value); }
    public bool HasHover { get => (bool)GetValue(HasHoverProperty); private set => SetValue(HasHoverProperty, value); }

    private static readonly IEasingFunction EaseOut = new QuarticEase { EasingMode = EasingMode.EaseOut };

    // ═════════════ Reações às entradas ═════════════

    private static void OnSegmentsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var s = (DiskSunburst)d;
        var hadItems = s._items.Count > 0;
        s._items = (e.NewValue as IEnumerable)?.OfType<SunburstSegment>().Where(x => x.Value > 0).ToList() ?? [];

        if (!hadItems && s._items.Count > 0)
            s.BeginAnimation(RevealProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1400)) { EasingFunction = EaseOut });

        if (s._hover >= s._items.Count) s.SetHover(-1);
        else if (s._hover >= 0) s.SetHover(s._hover);
        s.InvalidateVisual();
    }

    private static void OnAnimatedInputChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var s = (DiskSunburst)d;
        var target = e.Property == UsedFractionProperty ? AnimUsedProperty
                   : e.Property == RecoverableFractionProperty ? AnimRecoverableProperty
                   : AnimProgressProperty;
        var ms = e.Property == ProgressProperty ? 350 : 1100;
        s.BeginAnimation(target, new DoubleAnimation(Math.Clamp((double)e.NewValue, 0, 1), TimeSpan.FromMilliseconds(ms)) { EasingFunction = EaseOut });
    }

    private static void OnScanningChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var s = (DiskSunburst)d;
        if (e.NewValue is true)
            s.BeginAnimation(SweepProperty, new DoubleAnimation(-90, 270, TimeSpan.FromSeconds(1.5)) { RepeatBehavior = RepeatBehavior.Forever });
        else
            s.BeginAnimation(SweepProperty, null);
        s.InvalidateVisual();
    }

    // ═════════════ Geometria ═════════════

    private double Radius => Math.Max(0, Math.Min(ActualWidth, ActualHeight) / 2 - 2);
    private Point Center => new(ActualWidth / 2, ActualHeight / 2);

    private const double CatInner = 0.58, CatOuter = 0.82, ProgressR = 0.885, DiskR = 0.955;

    protected override void OnRender(DrawingContext dc)
    {
        var R = Radius;
        if (R <= 0) return;
        var c = Center;

        dc.DrawEllipse(Brushes.Transparent, null, c, R, R); // área de hit-test

        // ── Anel do disco ──
        if (ShowDiskRing)
        {
            var t = Math.Max(3, R * 0.03);
            var r = R * DiskR;
            dc.DrawEllipse(null, new Pen(TrackBrush, t), c, r, r);
            var used = (double)GetValue(AnimUsedProperty);
            var rec = Math.Min((double)GetValue(AnimRecoverableProperty), used);
            if (used > 0) DrawArc(dc, new Pen(UsedBrush, t), c, r, -90, 360 * used);
            if (rec > 0) DrawArc(dc, new Pen(Solid(HighlightColor), t), c, r, -90 + 360 * (used - rec), Math.Max(1.5, 360 * rec));
        }

        // ── Anel de progresso ──
        if (ShowProgress)
        {
            var t = Math.Max(2, R * 0.014);
            var r = R * ProgressR;
            dc.DrawEllipse(null, new Pen(TrackBrush, t), c, r, r);
            var p = (double)GetValue(AnimProgressProperty);
            if (p > 0)
                DrawArc(dc, new Pen(Solid(HighlightColor), t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, c, r, -90, 360 * p);
        }

        // ── Trilho das categorias ──
        var r0 = R * CatInner;
        var r1 = R * CatOuter;
        dc.DrawGeometry(TrackBrush, null, Sector(c, r0, r1, -90, 359.99));

        // ── Categorias ──
        if (_items.Count > 0)
        {
            var total = _items.Sum(x => x.Value);
            var reveal = (double)GetValue(RevealProperty);
            var gap = _items.Count > 1 ? 1.2 : 0;
            var cursor = -90.0;
            var grow = (double)GetValue(HoverGrowProperty);

            for (int i = 0; i < _items.Count; i++)
            {
                var sweep = 360 * reveal * _items[i].Value / total;
                var visible = sweep - gap;
                if (visible > 0.15)
                {
                    var hovered = i == _hover;
                    var outer = hovered ? r1 + R * 0.05 * grow : r1;
                    var inner = hovered ? r0 - R * 0.02 * grow : r0;
                    var color = _items[i].Color;
                    if (_hover >= 0 && !hovered) color = Color.FromArgb(90, color.R, color.G, color.B);
                    dc.DrawGeometry(Solid(color), null, Sector(c, inner, outer, cursor + gap / 2, visible));
                }
                cursor += sweep;
            }
        }

        // ── Varredura (análise) ──
        if (IsScanning)
        {
            var head = (double)GetValue(SweepProperty);
            const int steps = 40;
            for (int i = 0; i < steps; i++)
            {
                var alpha = (byte)(Math.Pow(1 - i / (double)steps, 2.2) * 150);
                var hc = HighlightColor;
                dc.DrawGeometry(Solid(Color.FromArgb(alpha, hc.R, hc.G, hc.B)), null,
                    Sector(c, r0, r1, head - (i + 1) * 2.4, 2.6));
            }
        }
    }

    private static SolidColorBrush Solid(Color color)
    {
        var b = new SolidColorBrush(color);
        b.Freeze();
        return b;
    }

    private static Point Polar(Point c, double r, double deg)
    {
        var rad = deg * Math.PI / 180;
        return new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad));
    }

    private static void DrawArc(DrawingContext dc, Pen pen, Point c, double r, double start, double sweep)
    {
        if (sweep >= 359.9) { dc.DrawEllipse(null, pen, c, r, r); return; }
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(Polar(c, r, start), false, false);
            ctx.ArcTo(Polar(c, r, start + sweep), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }

    private static Geometry Sector(Point c, double r0, double r1, double start, double sweep)
    {
        if (sweep >= 359.9)
        {
            var ring = new GeometryGroup { FillRule = FillRule.EvenOdd };
            ring.Children.Add(new EllipseGeometry(c, r1, r1));
            ring.Children.Add(new EllipseGeometry(c, r0, r0));
            ring.Freeze();
            return ring;
        }
        var end = start + sweep;
        var large = sweep > 180;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(Polar(c, r1, start), true, true);
            ctx.ArcTo(Polar(c, r1, end), new Size(r1, r1), 0, large, SweepDirection.Clockwise, true, false);
            ctx.LineTo(Polar(c, r0, end), true, false);
            ctx.ArcTo(Polar(c, r0, start), new Size(r0, r0), 0, large, SweepDirection.Counterclockwise, true, false);
        }
        g.Freeze();
        return g;
    }

    // ═════════════ Interação ═════════════

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_items.Count == 0) return;

        var R = Radius;
        var p = e.GetPosition(this);
        var c = Center;
        var dx = p.X - c.X;
        var dy = p.Y - c.Y;
        var dist = Math.Sqrt(dx * dx + dy * dy);

        var index = -1;
        if (dist >= R * (CatInner - 0.03) && dist <= R * (CatOuter + 0.06))
        {
            var angle = (Math.Atan2(dy, dx) * 180 / Math.PI + 90 + 360) % 360;
            var total = _items.Sum(x => x.Value);
            var acc = 0.0;
            for (int i = 0; i < _items.Count; i++)
            {
                acc += 360 * _items[i].Value / total;
                if (angle <= acc) { index = i; break; }
            }
        }
        if (index != _hover) SetHover(index);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(-1);
    }

    private void SetHover(int index)
    {
        var changed = index != _hover;
        _hover = index;
        Cursor = index >= 0 ? Cursors.Hand : null;

        if (index >= 0 && index < _items.Count)
        {
            var item = _items[index];
            var total = _items.Sum(x => x.Value);
            HoveredLabel = item.Label;
            HoveredValue = item.ValueText;
            HoveredShare = (item.Value / total).ToString("P0", CultureInfo.CurrentCulture) + " do recuperável";
            HasHover = true;
            if (changed)
                BeginAnimation(HoverGrowProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260))
                    { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.6 } });
        }
        else
        {
            HasHover = false;
        }
        InvalidateVisual();
    }
}
