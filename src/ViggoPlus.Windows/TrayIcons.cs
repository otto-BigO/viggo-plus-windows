using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using ViggoPlus.Core;

namespace ViggoPlus.Windows;

/// <summary>Draws the tray icon: the V on Viggo blue, or the minutes as a number (time in the icon).</summary>
internal static class TrayIcons
{
    private static readonly Color Blue = Color.FromArgb(0x28, 0x5F, 0xB0);
    private static readonly Color Green = Color.FromArgb(0x2F, 0xB5, 0x74);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    public static Icon AppIcon()
    {
        using var s = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/ViggoPlus.ico"))!.Stream;
        return new Icon(s, System.Windows.Forms.SystemInformation.SmallIconSize);
    }

    public static BitmapFrame AppIconImage() => BitmapFrame.Create(new Uri("pack://application:,,,/ViggoPlus.ico"));

    /// <summary>The icon for a badge. Running: white number on blue. Upcoming: blue number on white.
    /// Logged out: the V greyed. The caller owns the icon and must Dispose it.</summary>
    public static Icon Draw(TrayBadge badge, bool loggedOut, int size)
    {
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            bool running = badge.Minutes is not null && badge.Running;
            bool upcoming = badge.Minutes is not null && !badge.Running;
            var fill = loggedOut ? Color.FromArgb(0x70, 0x72, 0x78) : running ? Blue : upcoming ? Color.White : Blue;
            var ink = upcoming ? Blue : Color.White;
            float r = size * 0.24f;
            using (var path = Rounded(new RectangleF(0.5f, 0.5f, size - 1, size - 1), r))
            using (var b = new SolidBrush(fill))
                g.FillPath(b, path);
            if (upcoming)
            {
                using var pen = new Pen(Blue, Math.Max(1f, size / 16f));
                using var path = Rounded(new RectangleF(0.5f + pen.Width / 2, 0.5f + pen.Width / 2, size - 1 - pen.Width, size - 1 - pen.Width), r);
                g.DrawPath(pen, path);
            }

            string text = badge.Minutes is int m ? (m < 100 ? m.ToString() : $"{m / 60}t") : "V";
            // As big as fits: two digits fill the width, one digit and the V a bit less.
            float em = text.Length >= 2 ? size * 0.66f : size * 0.78f;
            using var font = new Font("Segoe UI", em, text == "V" ? FontStyle.Bold : FontStyle.Bold, GraphicsUnit.Pixel);
            using var fmt = new StringFormat(StringFormat.GenericTypographic)
            {
                Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip,
            };
            using var brush = new SolidBrush(ink);
            // Shrink until the text fits inside the square.
            var f = font;
            for (int i = 0; i < 6; i++)
            {
                var sz = g.MeasureString(text, f, int.MaxValue, fmt);
                if (sz.Width <= size * 0.92f) break;
                var smaller = new Font(f.FontFamily, f.Size * 0.88f, f.Style, GraphicsUnit.Pixel);
                if (!ReferenceEquals(f, font)) f.Dispose();
                f = smaller;
            }
            g.DrawString(text, f, brush, new RectangleF(0, size * 0.04f, size, size), fmt);
            if (!ReferenceEquals(f, font)) f.Dispose();
            if (loggedOut)
            {
                using var dot = new SolidBrush(Color.FromArgb(0xFF, 0x5A, 0x5A));
                float d = size * 0.34f;
                g.FillEllipse(dot, size - d, 0, d, d);
            }
        }
        IntPtr h = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(h);
            return (Icon)tmp.Clone();
        }
        finally { DestroyIcon(h); }
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
