using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using CleanerPro.Core;

namespace CleanerPro.Controls;

public enum NumberKind { Bytes, Integer, Percent }

/// <summary>Texto numérico que "conta" até o novo valor.</summary>
public sealed class AnimatedNumber : TextBlock
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(AnimatedNumber), new PropertyMetadata(0.0, OnValueChanged));

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(NumberKind), typeof(AnimatedNumber), new PropertyMetadata(NumberKind.Bytes, (d, _) => ((AnimatedNumber)d).Refresh()));

    public static readonly DependencyProperty DurationMsProperty = DependencyProperty.Register(
        nameof(DurationMs), typeof(double), typeof(AnimatedNumber), new PropertyMetadata(1100.0));

    private static readonly DependencyProperty CurrentProperty = DependencyProperty.Register(
        "Current", typeof(double), typeof(AnimatedNumber), new PropertyMetadata(0.0, (d, _) => ((AnimatedNumber)d).Refresh()));

    public AnimatedNumber()
    {
        System.Windows.Documents.Typography.SetNumeralAlignment(this, FontNumeralAlignment.Tabular);
        Loaded += (_, _) => Refresh();
    }

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public NumberKind Kind { get => (NumberKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double DurationMs { get => (double)GetValue(DurationMsProperty); set => SetValue(DurationMsProperty, value); }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var n = (AnimatedNumber)d;
        n.BeginAnimation(CurrentProperty, new DoubleAnimation((double)e.NewValue, TimeSpan.FromMilliseconds(n.DurationMs))
        {
            EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 }
        });
    }

    private void Refresh()
    {
        var v = (double)GetValue(CurrentProperty);
        Text = Kind switch
        {
            NumberKind.Bytes => ByteFormat.Format((long)Math.Round(v)),
            NumberKind.Percent => v.ToString("0", CultureInfo.CurrentCulture) + "%",
            _ => Math.Round(v).ToString("N0", CultureInfo.CurrentCulture)
        };
    }
}
