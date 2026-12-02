using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CleanerPro.Controls;

/// <summary>
/// Barra de armazenamento: [ usado | recuperável (parte do usado) | livre ].
/// </summary>
public sealed class UsageBar : FrameworkElement
{
    public static readonly DependencyProperty UsedFractionProperty = DependencyProperty.Register(
        nameof(UsedFraction), typeof(double), typeof(UsageBar), new PropertyMetadata(0.0, OnFractionChanged));

    public static readonly DependencyProperty HighlightFractionProperty = DependencyProperty.Register(
        nameof(HighlightFraction), typeof(double), typeof(UsageBar), new PropertyMetadata(0.0, OnFractionChanged));

    private static readonly DependencyProperty AnimUsedProperty = DependencyProperty.Register(
        "AnimUsed", typeof(double), typeof(UsageBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty AnimHighlightProperty = DependencyProperty.Register(
        "AnimHighlight", typeof(double), typeof(UsageBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(UsageBar),
        new FrameworkPropertyMetadata(Brushes.DimGray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UsedBrushProperty = DependencyProperty.Register(
        nameof(UsedBrush), typeof(Brush), typeof(UsageBar),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HighlightBrushProperty = DependencyProperty.Register(
        nameof(HighlightBrush), typeof(Brush), typeof(UsageBar),
        new FrameworkPropertyMetadata(Brushes.MediumSeaGreen, FrameworkPropertyMetadataOptions.AffectsRender));

    public double UsedFraction { get => (double)GetValue(UsedFractionProperty); set => SetValue(UsedFractionProperty, value); }
    public double HighlightFraction { get => (double)GetValue(HighlightFractionProperty); set => SetValue(HighlightFractionProperty, value); }
    public Brush TrackBrush { get => (Brush)GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }
    public Brush UsedBrush { get => (Brush)GetValue(UsedBrushProperty); set => SetValue(UsedBrushProperty, value); }
    public Brush HighlightBrush { get => (Brush)GetValue(HighlightBrushProperty); set => SetValue(HighlightBrushProperty, value); }

    private static void OnFractionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var bar = (UsageBar)d;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(600);
        bar.BeginAnimation(AnimUsedProperty, new DoubleAnimation(Math.Clamp(bar.UsedFraction, 0, 1), duration) { EasingFunction = ease });
        bar.BeginAnimation(AnimHighlightProperty, new DoubleAnimation(Math.Clamp(bar.HighlightFraction, 0, 1), duration) { EasingFunction = ease });
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var radius = Math.Min(h / 2, 4);
        var bounds = new Rect(0, 0, w, h);
        dc.PushClip(new RectangleGeometry(bounds, radius, radius));
        dc.DrawRectangle(TrackBrush, null, bounds);

        var used = (double)GetValue(AnimUsedProperty);
        var highlight = Math.Min((double)GetValue(AnimHighlightProperty), used);
        if (used > 0)
            dc.DrawRectangle(UsedBrush, null, new Rect(0, 0, w * used, h));
        if (highlight > 0)
        {
            // Mínimo de 3px para que valores pequenos continuem visíveis.
            var hw = Math.Max(3, w * highlight);
            dc.DrawRectangle(HighlightBrush, null, new Rect(Math.Max(0, w * used - hw), 0, hw, h));
        }
        dc.Pop();
    }
}
