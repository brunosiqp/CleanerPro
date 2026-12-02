using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CleanerPro.Controls;

public enum MotionKind { None, Rise, Scale, GrowX, GrowY }

/// <summary>
/// Animações declarativas:
///  Motion.Entrance="Rise"  → anima sempre que o elemento fica visível (telas, overlays).
///  Motion.Stagger="Rise"   → anima ao carregar, com atraso pela posição do item na lista.
/// </summary>
public static class Motion
{
    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };

    public static readonly DependencyProperty EntranceProperty = DependencyProperty.RegisterAttached(
        "Entrance", typeof(MotionKind), typeof(Motion), new PropertyMetadata(MotionKind.None, OnEntranceChanged));

    public static readonly DependencyProperty StaggerProperty = DependencyProperty.RegisterAttached(
        "Stagger", typeof(MotionKind), typeof(Motion), new PropertyMetadata(MotionKind.None, OnStaggerChanged));

    public static readonly DependencyProperty StaggerStepProperty = DependencyProperty.RegisterAttached(
        "StaggerStep", typeof(double), typeof(Motion), new PropertyMetadata(35.0));

    public static MotionKind GetEntrance(DependencyObject d) => (MotionKind)d.GetValue(EntranceProperty);
    public static void SetEntrance(DependencyObject d, MotionKind v) => d.SetValue(EntranceProperty, v);
    public static MotionKind GetStagger(DependencyObject d) => (MotionKind)d.GetValue(StaggerProperty);
    public static void SetStagger(DependencyObject d, MotionKind v) => d.SetValue(StaggerProperty, v);
    public static double GetStaggerStep(DependencyObject d) => (double)d.GetValue(StaggerStepProperty);
    public static void SetStaggerStep(DependencyObject d, double v) => d.SetValue(StaggerStepProperty, v);

    private static void OnEntranceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe || e.NewValue is not MotionKind k || k == MotionKind.None) return;
        fe.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is true && GetEntrance(fe) is var kind && kind != MotionKind.None) Play(fe, kind, TimeSpan.Zero);
        };
    }

    private static void OnStaggerChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe || e.NewValue is not MotionKind k || k == MotionKind.None) return;
        void Run()
        {
            var kind = GetStagger(fe);
            if (kind == MotionKind.None || !fe.IsVisible) return;
            var index = IndexInItemsHost(fe);
            var delay = TimeSpan.FromMilliseconds(Math.Min(index, 18) * GetStaggerStep(fe));
            Play(fe, kind, delay);
        }
        fe.Loaded += (_, _) => Run();
        // Reexecuta quando a tela que contém a lista volta a ficar visível.
        fe.IsVisibleChanged += (_, args) => { if (args.NewValue is true) Run(); };
    }

    public static void Play(FrameworkElement fe, MotionKind kind, TimeSpan delay)
    {
        var duration = TimeSpan.FromMilliseconds(kind is MotionKind.GrowX or MotionKind.GrowY ? 750 : 420);

        if (kind is MotionKind.Rise or MotionKind.Scale)
        {
            fe.Opacity = 0;
            fe.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, duration) { BeginTime = delay, EasingFunction = Ease });
        }

        switch (kind)
        {
            case MotionKind.Rise:
            {
                var t = new TranslateTransform(0, 14);
                fe.RenderTransform = t;
                t.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(14, 0, duration) { BeginTime = delay, EasingFunction = Ease });
                break;
            }
            case MotionKind.Scale:
            {
                var s = new ScaleTransform(0.96, 0.96);
                fe.RenderTransformOrigin = new Point(0.5, 0.5);
                fe.RenderTransform = s;
                var a = new DoubleAnimation(0.96, 1, duration) { BeginTime = delay, EasingFunction = Spring };
                s.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                s.BeginAnimation(ScaleTransform.ScaleYProperty, a);
                break;
            }
            case MotionKind.GrowX:
            {
                var s = new ScaleTransform(0, 1);
                fe.RenderTransformOrigin = new Point(0, 0.5);
                fe.RenderTransform = s;
                s.BeginAnimation(ScaleTransform.ScaleXProperty,
                    new DoubleAnimation(0, 1, duration) { BeginTime = delay, EasingFunction = Ease });
                break;
            }
            case MotionKind.GrowY:
            {
                var s = new ScaleTransform(1, 0);
                fe.RenderTransformOrigin = new Point(0.5, 1);
                fe.RenderTransform = s;
                s.BeginAnimation(ScaleTransform.ScaleYProperty,
                    new DoubleAnimation(0, 1, duration) { BeginTime = delay, EasingFunction = Ease });
                break;
            }
        }
    }

    /// <summary>Posição do item dentro do painel do ItemsControl (para o atraso em cascata).</summary>
    private static int IndexInItemsHost(DependencyObject element)
    {
        var child = element;
        var parent = VisualTreeHelper.GetParent(child);
        int depth = 0;
        while (parent is not null && depth++ < 12)
        {
            if (parent is Panel { IsItemsHost: true } panel)
                return panel.Children.IndexOf((UIElement)child);
            child = parent;
            parent = VisualTreeHelper.GetParent(child);
        }
        return 0;
    }
}
