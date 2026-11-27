using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace ViggoPlus.Windows;

/// <summary>The small building blocks of the Mac app's grouped settings pages, drawn in the Rolig look:
/// switches, grouped cards with hairlines between rows, flat buttons, fields and steppers.</summary>
internal static class Ui
{
    /// <summary>A switch like the Mac's: accent track when on, a light knob that slides.</summary>
    public static ToggleButton Switch(bool on, Action<bool> set)
    {
        var t = new ToggleButton { IsChecked = on, Cursor = Cursors.Hand, Template = SwitchTemplate(), VerticalAlignment = VerticalAlignment.Center, Focusable = true };
        t.Checked += (_, _) => set(true);
        t.Unchecked += (_, _) => set(false);
        return t;
    }

    private static ControlTemplate SwitchTemplate()
    {
        var t = new ControlTemplate(typeof(ToggleButton));
        var track = new FrameworkElementFactory(typeof(Border), "track");
        track.SetValue(FrameworkElement.WidthProperty, 38.0);
        track.SetValue(FrameworkElement.HeightProperty, 22.0);
        track.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
        track.SetValue(Border.BackgroundProperty, Theme.Surface2);
        var knob = new FrameworkElementFactory(typeof(Border), "knob");
        knob.SetValue(FrameworkElement.WidthProperty, 18.0);
        knob.SetValue(FrameworkElement.HeightProperty, 18.0);
        knob.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        knob.SetValue(Border.BackgroundProperty, Theme.Hex("#D9D8D4"));
        knob.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        knob.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 0, 0, 0));
        track.AppendChild(knob);
        t.VisualTree = track;
        var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        on.Setters.Add(new Setter(Border.BackgroundProperty, Theme.Accent, "track"));
        on.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "knob"));
        on.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 0, 2, 0), "knob"));
        on.Setters.Add(new Setter(Border.BackgroundProperty, Brushes.White, "knob"));
        t.Triggers.Add(on);
        return t;
    }

    /// <summary>A page title: "Konto", "Panel" …</summary>
    public static TextBlock PageTitle(string text)
    {
        var t = Theme.T(text, 22, FontWeights.Bold);
        t.Margin = new Thickness(0, 0, 0, 14);
        return t;
    }

    /// <summary>A group's header above its card ("Vis i panelet").</summary>
    public static TextBlock Header(string text)
    {
        var t = Theme.T(text, 13, FontWeights.SemiBold);
        t.Margin = new Thickness(10, 18, 0, 8);
        return t;
    }

    /// <summary>Small grey text under a card.</summary>
    public static TextBlock Caption(string text)
    {
        var t = Theme.T(text, 11.5, color: Theme.Text2, wrap: true);
        t.Margin = new Thickness(10, 8, 10, 0);
        return t;
    }

    /// <summary>A grouped card: rows with a hairline between them.</summary>
    public static Border Group(params FrameworkElement[] rows)
    {
        var p = new StackPanel();
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0) p.Children.Add(new Border { Height = 1, Background = Theme.Line, Margin = new Thickness(10, 0, 10, 0) });
            p.Children.Add(rows[i]);
        }
        return new Border { Background = Theme.Surface, CornerRadius = new CornerRadius(12), Child = p, Padding = new Thickness(0, 2, 0, 2) };
    }

    /// <summary>A row: text on the left (with an optional line under it), a control on the right.</summary>
    public static FrameworkElement Row(string title, UIElement? right = null, string? sub = null, bool bold = false)
    {
        var d = new DockPanel { Margin = new Thickness(10, 9, 10, 9), MinHeight = 22 };
        if (right is FrameworkElement r)
        {
            r.Margin = new Thickness(12, 0, 0, 0);
            r.VerticalAlignment = sub is null ? VerticalAlignment.Center : VerticalAlignment.Top;
            DockPanel.SetDock(r, Dock.Right);
            d.Children.Add(r);
        }
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(Theme.T(title, 13, bold ? FontWeights.SemiBold : FontWeights.Normal, wrap: true));
        if (sub is not null)
        {
            var s = Theme.T(sub, 11.5, color: Theme.Text2, wrap: true);
            s.Margin = new Thickness(0, 3, 0, 0);
            left.Children.Add(s);
        }
        d.Children.Add(left);
        return d;
    }

    /// <summary>A row with a switch that saves at once.</summary>
    public static FrameworkElement SwitchRow(AppState state, string title, bool on, Action<bool> set, string? sub = null, bool bold = false) =>
        Row(title, Switch(on, v => { set(v); state.SaveSettings(); }), sub, bold);

    /// <summary>A flat grey button, like "Log ud" and "Fjern" on the Mac.</summary>
    public static Button Button(string text, Action click, Brush? fill = null, Brush? color = null)
    {
        var b = new Button
        {
            Content = Theme.T(text, 13, FontWeights.Medium, color ?? Theme.Text),
            Cursor = Cursors.Hand,
            Template = Flat(fill ?? Theme.Surface2, fill is null ? Theme.Hex("#363740") : Theme.Alpha((SolidColorBrush)fill, 0.8), 8, new Thickness(12, 5, 12, 5)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A button that is only its content on a fill, with a hover fill.</summary>
    public static ControlTemplate Flat(Brush fill, Brush hover, double radius, Thickness pad)
    {
        var t = new ControlTemplate(typeof(ButtonBase));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        bd.SetValue(Border.BackgroundProperty, fill);
        bd.SetValue(Border.PaddingProperty, pad);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        t.VisualTree = bd;
        var over = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Border.BackgroundProperty, hover, "bd"));
        t.Triggers.Add(over);
        var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "bd"));
        t.Triggers.Add(off);
        return t;
    }

    /// <summary>A dark text field. <paramref name="hint"/> shows in grey while it is empty.</summary>
    public static Grid Field(string text, string hint, Action<string>? changed = null, double size = 13, bool plain = false, FontWeight? weight = null)
    {
        var box = new TextBox
        {
            Text = text, FontFamily = Theme.Font, FontSize = size, FontWeight = weight ?? FontWeights.Normal,
            Foreground = Theme.Text, CaretBrush = Theme.Text, SelectionBrush = Theme.Accent,
            Background = plain ? Brushes.Transparent : Theme.Surface2, BorderThickness = new Thickness(0),
            Padding = plain ? new Thickness(0) : new Thickness(8, 5, 8, 5), VerticalContentAlignment = VerticalAlignment.Center,
        };
        box.Template = FieldTemplate(plain ? 0 : 7);
        var ghost = Theme.T(hint, size, weight, Theme.Text3);
        ghost.IsHitTestVisible = false;
        ghost.VerticalAlignment = VerticalAlignment.Center;
        ghost.Margin = plain ? new Thickness(2, 0, 0, 0) : new Thickness(10, 0, 0, 0);
        ghost.Visibility = text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) =>
        {
            ghost.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            changed?.Invoke(box.Text);
        };
        var g = new Grid();
        g.Children.Add(box);
        g.Children.Add(ghost);
        return g;
    }

    public static TextBox Box(Grid field) => (TextBox)field.Children[0];

    /// <summary>A text field without the light Windows border.</summary>
    public static ControlTemplate FieldTemplate(double radius)
    {
        var t = new ControlTemplate(typeof(TextBoxBase));
        var bd = new FrameworkElementFactory(typeof(Border));
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        bd.AppendChild(host);
        t.VisualTree = bd;
        return t;
    }

    public static PasswordBox Password()
    {
        var p = new PasswordBox
        {
            FontFamily = Theme.Font, FontSize = 13, Foreground = Theme.Text, CaretBrush = Theme.Text, SelectionBrush = Theme.Accent,
            Background = Theme.Surface2, BorderThickness = new Thickness(0), Padding = new Thickness(8, 5, 8, 5),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        p.Template = FieldTemplate(7);
        return p;
    }

    /// <summary>A value with up and down arrows, like the Mac's stepper: "19.00", "16.30".
    /// The wheel and the arrow keys step it too.</summary>
    public static Border Stepper(Func<string> text, Action<int> step)
    {
        var label = Theme.T(text(), 13);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(8, 0, 6, 0);
        var arrows = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        Button Arrow(string glyph, int dir)
        {
            var b = new Button
            {
                Content = Theme.Icon(glyph, 8, Theme.Text2), Cursor = Cursors.Hand, Width = 18, Height = 12,
                Template = Flat(Brushes.Transparent, Theme.SurfaceHover, 3, new Thickness(0)), Focusable = false,
            };
            b.Click += (_, _) => { step(dir); label.Text = text(); };
            return b;
        }
        arrows.Children.Add(Arrow("", 1));
        arrows.Children.Add(Arrow("", -1));
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(label);
        p.Children.Add(arrows);
        var bd = new Border
        {
            Child = p, BorderBrush = Theme.Hex("#3A3B43"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
            Padding = new Thickness(0, 2, 3, 2), Background = Brushes.Transparent, Focusable = true, VerticalAlignment = VerticalAlignment.Center,
        };
        bd.MouseWheel += (_, e) => { step(e.Delta > 0 ? 1 : -1); label.Text = text(); e.Handled = true; };
        bd.MouseLeftButtonDown += (_, _) => bd.Focus();
        bd.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Up or Key.Down) { step(e.Key == Key.Up ? 1 : -1); label.Text = text(); e.Handled = true; }
        };
        return bd;
    }

    /// <summary>A thin dark scroll bar, like the Mac's overlay one, for the ScrollViewers in the settings.</summary>
    public static void DarkScrollBar(FrameworkElement scope)
    {
        const string xaml = """
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ScrollBar">
              <Grid Background="Transparent" Width="10">
                <Track Name="PART_Track" IsDirectionReversed="True">
                  <Track.Thumb>
                    <Thumb>
                      <Thumb.Template>
                        <ControlTemplate TargetType="Thumb">
                          <Border CornerRadius="3" Background="#45464E" Margin="2,2,2,2" />
                        </ControlTemplate>
                      </Thumb.Template>
                    </Thumb>
                  </Track.Thumb>
                </Track>
              </Grid>
            </ControlTemplate>
            """;
        var style = new Style(typeof(ScrollBar));
        style.Setters.Add(new Setter(Control.TemplateProperty, (ControlTemplate)System.Windows.Markup.XamlReader.Parse(xaml)));
        style.Setters.Add(new Setter(FrameworkElement.WidthProperty, 10.0));
        style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 10.0));
        scope.Resources[typeof(ScrollBar)] = style;
    }

    // Dark title bar on Windows 10 (1809+) and 11, and the window's own colour behind it on 11.
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void DarkTitleBar(Window w)
    {
        w.SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(w).Handle;
            int on = 1;
            DwmSetWindowAttribute(h, 20, ref on, sizeof(int));
            var c = Theme.Surface.Color;
            int bgr = c.R | (c.G << 8) | (c.B << 16);
            DwmSetWindowAttribute(h, 35, ref bgr, sizeof(int));
        };
    }
}
