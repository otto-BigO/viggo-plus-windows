using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ViggoPlus.Windows;

/// <summary>Round profile pictures like the Mac's Avatar: the photo from Viggo's CDN when it has one,
/// else initials on a colour picked from the name. Photos are kept on disk for a week, so the panel
/// shows them at once next time (the Mac's AvatarCache).</summary>
internal static class Avatars
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly Dictionary<string, ImageSource> Loaded = [];
    private static readonly Dictionary<string, Task<ImageSource?>> Loading = [];
    private static string Dir => Path.Combine(AppPaths.Local, "avatars");

    // SwiftUI's .blue, .purple, .pink, .orange, .teal, .indigo, .green in dark mode, in the Mac's order.
    private static readonly Color[] Tints =
        [C("#0A84FF"), C("#BF5AF2"), C("#FF375F"), C("#FF9F0A"), C("#40C8E0"), C("#5E5CE6"), C("#30D158")];

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static string Initials(string? name) =>
        string.Concat((name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));

    /// <summary>A circle <paramref name="size"/> wide. <paramref name="ring"/> draws a thin edge in that colour,
    /// so overlapping faces in a stack stay apart.</summary>
    public static Border Make(string? url, string? name, double size, Brush? ring = null, double ringWidth = 1.5)
    {
        int h = 0;
        foreach (var r in (name ?? "").EnumerateRunes()) h = (h * 31 + r.Value) & 0xffff;
        var tint = Tints[h % Tints.Length];
        var light = Color.FromRgb((byte)Math.Min(255, tint.R + 30), (byte)Math.Min(255, tint.G + 30), (byte)Math.Min(255, tint.B + 30));
        var initials = Initials(name);
        var face = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2),
            Background = new LinearGradientBrush(light, tint, 90),
            Child = new TextBlock
            {
                Text = initials.Length == 0 ? "?" : initials, FontFamily = Theme.Font, FontSize = size * 0.38, FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        if (ring is not null)
        {
            face.BorderBrush = ring;
            face.BorderThickness = new Thickness(ringWidth);
        }
        if (url is { Length: > 0 } && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https")
        {
            if (Loaded.TryGetValue(url, out var img)) Show(face, img);
            else _ = LoadInto(face, url);
        }
        return face;
    }

    private static void Show(Border face, ImageSource img)
    {
        face.Child = null;
        face.Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
    }

    private static async Task LoadInto(Border face, string url)
    {
        if (!Loading.TryGetValue(url, out var t)) Loading[url] = t = Load(url);
        if (await t is { } img) Show(face, img);
    }

    private static async Task<ImageSource?> Load(string url)
    {
        try
        {
            var file = Path.Combine(Dir, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url)))[..16] + ".jpg");
            byte[] bytes;
            if (File.Exists(file) && DateTime.Now - File.GetLastWriteTime(file) < TimeSpan.FromDays(7))
                bytes = await File.ReadAllBytesAsync(file);
            else
            {
                bytes = await Http.GetByteArrayAsync(url);
                Directory.CreateDirectory(Dir);
                await File.WriteAllBytesAsync(file, bytes);
            }
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 96;
            bmp.StreamSource = new MemoryStream(bytes);
            bmp.EndInit();
            bmp.Freeze();
            Loaded[url] = bmp;
            return bmp;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
        finally { Loading.Remove(url); }
    }

    /// <summary>Faces overlapping left to right, like the Mac's AvatarStack ("2 fri" and the picker).</summary>
    public static FrameworkElement Stack(IEnumerable<(string? Url, string? Name)> people, double size, Brush ring, double overlap = 0.22)
    {
        var canvas = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        int i = 0;
        var list = people.ToList();
        foreach (var (url, name) in list)
        {
            var a = Make(url, name, size, ring);
            a.HorizontalAlignment = HorizontalAlignment.Left;
            a.Margin = new Thickness(i * size * (1 - overlap), 0, 0, 0);
            Panel.SetZIndex(a, list.Count - i);
            canvas.Children.Add(a);
            i++;
        }
        return canvas;
    }
}
