using System;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ViggoPlus.Core;

namespace ViggoPlus.Windows;

/// <summary>The Mac app's "Rolig" look (FomoTokens.swift): soft graphite, warm off-white text, calm colours,
/// one surface and no borders. Type is Inter, the closest free match for Apple's SF (which may not ship on Windows).</summary>
internal static class Theme
{
    public static readonly SolidColorBrush Bg = Hex("#16171B");
    public static readonly SolidColorBrush Surface = Hex("#202127");
    /// <summary>Tracks, chips and placeholders inside a surface.</summary>
    public static readonly SolidColorBrush Surface2 = Hex("#2C2D34");
    public static readonly SolidColorBrush SurfaceHover = Hex("#26272E");
    /// <summary>Hairlines: the "Efter skole" divider, the line above the tabs, the panel's edge.</summary>
    public static readonly SolidColorBrush Line = Hex("#2A2B31");
    public static readonly SolidColorBrush Text = Hex("#E8E7E3");
    /// <summary>SwiftUI's .secondary in the panel.</summary>
    public static readonly SolidColorBrush Text2 = Hex("#A2A2AA");
    /// <summary>SwiftUI's .tertiary: rooms, pauses, section headers.</summary>
    public static readonly SolidColorBrush Text3 = Hex("#66676E");
    public static readonly SolidColorBrush Accent = Hex("#5B83E8");
    public static readonly SolidColorBrush AccentSoft = Alpha(Accent, 0.16);
    public static readonly SolidColorBrush Green = Hex("#4FC08A");
    public static readonly SolidColorBrush Red = Hex("#EE6E62");
    public static readonly SolidColorBrush Warn = Hex("#EDA84D");

    private static readonly Uri Pack = new("pack://application:,,,/");
    public static readonly FontFamily Font = new(Pack, "./Fonts/#Inter");
    public static readonly FontFamily Display = new(Pack, "./Fonts/#Inter Display");
    public static readonly FontFamily Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static SolidColorBrush Hex(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    public static SolidColorBrush Alpha(SolidColorBrush c, double a)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(a * 255), c.Color.R, c.Color.G, c.Color.B));
        b.Freeze();
        return b;
    }

    // The Mac's system colours in dark mode, in the order its subject palette uses them.
    private static readonly SolidColorBrush[] Palette =
    [
        Hex("#0A84FF"), Hex("#BF5AF2"), Hex("#FF375F"), Hex("#5E5CE6"), Hex("#63E6E2"),
        Hex("#64D2FF"), Hex("#FF9F0A"), Hex("#6AC4DC"), Hex("#FF453A"), Hex("#AC8E68"),
    ];

    /// <summary>A lesson's colour, the same as on the Mac: your own colour, else by kind, else a hash of the
    /// subject's name into the palette (so Fysik is the same blue on both).</summary>
    public static Brush For(ViggoEvent e, Settings s)
    {
        if (s.LessonColors.TryGetValue(e.BaseTitle, out var hex))
        {
            try { return Hex(hex); }
            catch (FormatException) { }
        }
        switch (e.Kind)
        {
            case EventKind.Custom: return Hex("#30D158");
            case EventKind.Routine or EventKind.Pause: return Hex("#98989D");
            case EventKind.Event: return Hex("#FF9F0A");
            case EventKind.Birthday: return Hex("#FF375F");
        }
        int n = 0;
        foreach (var r in e.BaseTitle.EnumerateRunes()) n = (n * 31 + r.Value) & 0xffff;
        return Palette[n % Palette.Length];
    }

    public static TextBlock T(string text, double size = 13, FontWeight? weight = null, Brush? color = null, bool wrap = false)
    {
        var t = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontFamily = size >= 20 ? Display : Font,
            FontWeight = weight ?? FontWeights.Normal,
            Foreground = color ?? Text,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
        };
        // Digits all the same width, like the Mac's monospacedDigit(), so times line up and do not jump.
        // Only on text with digits and no hyphen: Inter's tabular forms make "-" as wide as a digit.
        if (text.Any(char.IsDigit) && !text.Contains('-'))
            System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
        return t;
    }

    /// <summary>Letter spacing for the small capitals headers (WPF has no tracking): hair spaces between letters.</summary>
    public static string Spaced(string s) => string.Join(" ", s.EnumerateRunes().Select(r => r.ToString()));

    /// <summary>A Segoe Fluent icon glyph, like "" (refresh).</summary>
    public static TextBlock Icon(string glyph, double size = 13, Brush? color = null) => new()
    {
        Text = glyph, FontFamily = Icons, FontSize = size, Foreground = color ?? Text2,
        VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A flat card on the surface colour: no border, no shadow.</summary>
    public static Border Card(UIElement child, double padX = 12, double padY = 12, double radius = 12) => new()
    {
        Background = Surface, CornerRadius = new CornerRadius(radius), Padding = new Thickness(padX, padY, padX, padY), Child = child,
    };
}
