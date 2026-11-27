using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ViggoPlus.Core;

namespace ViggoPlus.Windows;

/// <summary>The flat dark Fomo look from the Mac app: dark surfaces, white text, Viggo blue, green for done.</summary>
internal static class Theme
{
    public static readonly SolidColorBrush Bg = Hex("#16171A");
    public static readonly SolidColorBrush Surface = Hex("#222327");
    public static readonly SolidColorBrush SurfaceHover = Hex("#2B2C31");
    public static readonly SolidColorBrush Line = Hex("#2E2F34");
    public static readonly SolidColorBrush Text = Hex("#F4F4F5");
    public static readonly SolidColorBrush Text2 = Hex("#9C9DA3");
    public static readonly SolidColorBrush Text3 = Hex("#6B6C72");
    public static readonly SolidColorBrush Accent = Hex("#4C8DF6");
    public static readonly SolidColorBrush Viggo = Hex("#285FB0");
    public static readonly SolidColorBrush Green = Hex("#3DD68C");
    public static readonly SolidColorBrush Red = Hex("#FF6B6B");
    public static readonly SolidColorBrush Custom = Hex("#3DD68C");

    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI");
    public static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static SolidColorBrush Hex(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    /// <summary>The colour bar for a row: own colour from settings, green for own items, else by kind.</summary>
    public static Brush For(ViggoEvent e, Settings s)
    {
        if (s.LessonColors.TryGetValue(e.BaseTitle, out var hex))
        {
            try { return Hex(hex); }
            catch (FormatException) { }
        }
        return e.Kind switch
        {
            EventKind.Custom => Custom,
            EventKind.Routine or EventKind.Pause => Text3,
            EventKind.Event => Hex("#E9A23B"),
            _ => Accent,
        };
    }

    public static TextBlock T(string text, double size = 13, FontWeight? weight = null, Brush? color = null, bool wrap = false) => new()
    {
        Text = text,
        FontSize = size,
        FontFamily = size >= 18 ? Display : Font,
        FontWeight = weight ?? FontWeights.Normal,
        Foreground = color ?? Text,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
    };

    /// <summary>A Segoe Fluent icon glyph, like "" (refresh).</summary>
    public static TextBlock Icon(string glyph, double size = 13, Brush? color = null) => new()
    {
        Text = glyph, FontFamily = Icons, FontSize = size, Foreground = color ?? Text2,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public static Border Card(UIElement child, double pad = 12) => new()
    {
        Background = Surface, CornerRadius = new CornerRadius(12), Padding = new Thickness(pad), Child = child,
    };
}
