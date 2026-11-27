using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using ViggoPlus.Core;

namespace ViggoPlus.Windows;

/// <summary>The panel above the tray: Nu card, the rest of the day, tomorrow, homework, counts.
/// Built in code and rebuilt on every change (it is small), like the Mac app's DayPanel.</summary>
internal sealed class PanelWindow : Window
{
    private const double PanelWidth = 372;
    private readonly AppState _state;
    private readonly StackPanel _content = new();
    private readonly ScrollViewer _scroll;
    private readonly Border _frame;
    private readonly HashSet<string> _expanded = [];

    public Action? OpenLogin { get; set; }

    private string? _loginStage;
    /// <summary>Shown while Viggo+ logs in by itself.</summary>
    public string? LoginStage
    {
        get => _loginStage;
        set { _loginStage = value; if (IsVisible) Rebuild(); }
    }
    public Action? OpenSettings { get; set; }

    public PanelWindow(AppState state)
    {
        _state = state;
        Title = "Viggo+";
        Width = PanelWidth;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = true;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        _scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,   // scrolls with the wheel; the default bar is light and wide
            Content = _content,
            Padding = new Thickness(14, 12, 14, 14),
        };
        _frame = new Border
        {
            Background = Theme.Bg,
            BorderBrush = Theme.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Child = _scroll,
            Margin = new Thickness(10),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45, Color = Colors.Black },
        };
        Content = _frame;

        Deactivated += (_, _) => HidePanel();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) HidePanel(); };
        state.Changed += () => { if (IsVisible) Rebuild(); };
    }

    public void Toggle()
    {
        if (IsVisible) HidePanel();
        else ShowPanel();
    }

    private DateTime _hiddenAt;

    public void ShowPanel()
    {
        // A click on the tray icon first takes focus away (hiding the panel), then toggles: don't reopen at once.
        if ((DateTime.Now - _hiddenAt).TotalMilliseconds < 250) return;
        Log.Info("Panel shown");
        Rebuild();
        var wa = SystemParameters.WorkArea;
        _scroll.MaxHeight = Math.Max(300, wa.Height - 60);
        Show();
        UpdateLayout();
        Left = wa.Right - ActualWidth - 4;
        Top = wa.Bottom - ActualHeight - 4;
        Activate();
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase() };
        var slide = new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase() };
        var t = new TranslateTransform();
        _frame.RenderTransform = t;
        _frame.BeginAnimation(OpacityProperty, fade);
        t.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    public void HidePanel()
    {
        if (!IsVisible) return;
        _hiddenAt = DateTime.Now;
        Log.Info("Panel hidden");
        Hide();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        if (IsVisible) Top = SystemParameters.WorkArea.Bottom - ActualHeight - 4;   // grow upwards
    }

    // MARK: building

    public void Rebuild()
    {
        var now = Dk.Now;
        var s = _state.Schedule;
        var set = _state.Settings;
        _content.Children.Clear();
        _content.Children.Add(Header(now));

        if (_loginStage is { } stage)
        {
            _content.Children.Add(Gap(10));
            _content.Children.Add(Theme.Card(Line(Theme.Icon("\uE72E", 14, Theme.Accent), Theme.T($"Logger ind … {stage}", 13))));
        }
        else if (_state.NeedsLogin)
        {
            _content.Children.Add(Gap(10));
            _content.Children.Add(LoginCard());
            if (_state.Events.Count == 0) return;
        }

        var all = s.Timeline(now);
        var (current, next) = Schedule.NowNextOf(all, now);
        var shown = set.PanelHidePast ? all.Where(e => e.End > now).ToList() : all;
        var schoolEnd = Schedule.SchoolDay(all).Select(e => e.End).DefaultIfEmpty(DateTime.MinValue).Max();
        var firstEvening = shown.FirstOrDefault(e => e.Kind is EventKind.Routine or EventKind.Custom && e.Start >= schoolEnd);
        bool hasSchool = shown.Any(e => e.Kind is EventKind.Lesson or EventKind.Event);

        if (_state.Events.Count > 0)
        {
            _content.Children.Add(Gap(10));
            _content.Children.Add(NowCard(current, next, now));
        }

        var bdays = s.Birthdays(now);
        if (bdays.Count > 0)
        {
            _content.Children.Add(Gap(10));
            _content.Children.Add(Theme.T($"🎂  Fødselsdag i dag: {string.Join(", ", bdays)}", 12, wrap: true));
        }

        if (shown.Count > 0)
        {
            _content.Children.Add(Gap(14));
            _content.Children.Add(Section("Resten af dagen"));
            foreach (var e in shown)
            {
                if (hasSchool && firstEvening is not null && e.Id == firstEvening.Id) _content.Children.Add(Divider("Efter skole"));
                _content.Children.Add(e.Kind == EventKind.Pause ? PauseRow(e, now) : Row(e, now));
            }
        }

        if (set.PanelTomorrow && s.NextDayFirst(now) is { } tf)
        {
            _content.Children.Add(Gap(12));
            var row = new DockPanel();
            var count = Theme.T($"{tf.Count} {(tf.Count == 1 ? "punkt" : "punkter")}", 11, color: Theme.Text3);
            DockPanel.SetDock(count, Dock.Right);
            row.Children.Add(count);
            row.Children.Add(Line(Theme.Icon("", 12), Theme.T($"{tf.Label}: {tf.First.ShortTitle} kl. {Dk.Hm(tf.First.Start)}", 12, color: Theme.Text2)));
            _content.Children.Add(row);
        }

        var hw = _state.Homework.Where(h => h.Day >= now.Date).ToList();
        if (set.PanelHomework && hw.Count > 0)
        {
            _content.Children.Add(Gap(14));
            _content.Children.Add(Section("Lektier"));
            foreach (var h in hw.Take(5)) _content.Children.Add(HomeworkRow(h));
        }

        if (_state.Questionnaires > 0)
        {
            _content.Children.Add(Gap(12));
            int q = _state.Questionnaires;
            _content.Children.Add(LinkRow("", $"{q} spørgeskema{(q == 1 ? "" : "er")} venter på dig", "/Shared/Questionnaire/Questionnaires"));
        }
        if (_state.Unread > 0)
        {
            _content.Children.Add(Gap(8));
            int u = _state.Unread;
            _content.Children.Add(LinkRow("", $"{u} ulæst{(u == 1 ? "" : "e")} besked{(u == 1 ? "" : "er")}", "/Basic/Message/Inbox"));
        }

        if (_state.Status.Length > 0)
        {
            _content.Children.Add(Gap(12));
            _content.Children.Add(Theme.T(_state.Status, 11, color: _state.Offline || _state.NeedsLogin ? Theme.Red : Theme.Text3, wrap: true));
        }
    }

    private static FrameworkElement Gap(double h) => new Border { Height = h };

    private static StackPanel Line(params UIElement[] items)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (i, n) in items.Select((x, n) => (x, n)))
        {
            if (n > 0 && i is FrameworkElement fe) fe.Margin = new Thickness(7, 0, 0, 0);
            p.Children.Add(i);
        }
        return p;
    }

    private UIElement Header(DateTime now)
    {
        var d = new DockPanel { LastChildFill = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(IconButton(_state.Syncing ? "" : "", "Opdater", async () => await _state.Sync()));
        buttons.Children.Add(IconButton("", "Åbn Viggo", () => Open("/")));
        buttons.Children.Add(IconButton("", "Indstillinger", () => { HidePanel(); OpenSettings?.Invoke(); }));
        DockPanel.SetDock(buttons, Dock.Right);
        d.Children.Add(buttons);

        var first = _state.Profile?.Name.Split(' ').FirstOrDefault();
        var title = new StackPanel();
        title.Children.Add(Theme.T(first is null ? "Viggo+" : $"Hej {first}", 18, FontWeights.SemiBold));
        string sub = Dk.LongDay(now).CapFirst();
        if (_state.LastSync is { } ls) sub += $" · opdateret {ls:HH:mm}";
        title.Children.Add(Theme.T(sub, 11, color: Theme.Text2));
        d.Children.Add(title);
        return d;
    }

    private Button IconButton(string glyph, string tip, Action click)
    {
        var b = new Button
        {
            Content = Theme.Icon(glyph, 14),
            ToolTip = tip,
            Width = 30, Height = 30,
            Margin = new Thickness(2, 0, 0, 0),
            Cursor = Cursors.Hand,
            Template = FlatTemplate(),
        };
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A button that is only its content, with a soft hover background.</summary>
    private static ControlTemplate FlatTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        t.VisualTree = bd;
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Theme.SurfaceHover, "bd"));
        t.Triggers.Add(hover);
        return t;
    }

    private UIElement LoginCard()
    {
        var p = new StackPanel();
        p.Children.Add(Theme.T("Log ind på Viggo", 15, FontWeights.SemiBold));
        p.Children.Add(Theme.T("Viggo+ bruger Viggos egen login-side (UNI-Login eller SkoleIT). Din adgangskode gemmes ikke.", 12, color: Theme.Text2, wrap: true));
        var b = new Button
        {
            Content = Theme.T("Log ind", 13, FontWeights.SemiBold),
            Margin = new Thickness(0, 10, 0, 0),
            Padding = new Thickness(14, 6, 14, 6),
            HorizontalAlignment = HorizontalAlignment.Left,
            Cursor = Cursors.Hand,
            Background = Theme.Viggo,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
        };
        b.Click += (_, _) => { HidePanel(); OpenLogin?.Invoke(); };
        p.Children.Add(b);
        return Theme.Card(p);
    }

    /// <summary>The big number and the word under it: "35" over "min tilbage", "1:05" over "timer tilbage".</summary>
    private static UIElement BigNumber(DateTime a, DateTime b, string suffix)
    {
        int m = Schedule.MinutesUntil(a, b);
        var (num, unit) = m >= 60 ? ($"{m / 60}:{m % 60:00}", "timer") : (m.ToString(), "min");
        var p = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var big = Theme.T(num, 26, FontWeights.SemiBold);
        big.HorizontalAlignment = HorizontalAlignment.Right;
        p.Children.Add(big);
        var small = Theme.T($"{unit} {suffix}", 10, FontWeights.Medium, Theme.Text2);
        small.HorizontalAlignment = HorizontalAlignment.Right;
        p.Children.Add(small);
        return p;
    }

    private UIElement NowCard(ViggoEvent? current, ViggoEvent? next, DateTime now)
    {
        var p = new StackPanel();
        if (current is not null)
        {
            var top = new DockPanel();
            var num = BigNumber(now, current.End, "tilbage");
            DockPanel.SetDock(num, Dock.Right);
            top.Children.Add(num);
            var left = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            left.Children.Add(Theme.T("Nu", 10, FontWeights.SemiBold, Theme.Text2));
            left.Children.Add(Theme.T(current.ShortTitle, 17, FontWeights.Bold, wrap: true));
            if (current.Room.Length > 0) left.Children.Add(Theme.T(current.Room, 11, color: Theme.Text2));
            top.Children.Add(left);
            p.Children.Add(top);

            double frac = Math.Clamp((now - current.Start).TotalSeconds / Math.Max(1, (current.End - current.Start).TotalSeconds), 0, 1);
            var bar = new Grid { Height = 4, Margin = new Thickness(0, 10, 0, 6) };
            bar.Children.Add(new Border { Background = Theme.Line, CornerRadius = new CornerRadius(2) });
            var fill = new Border { Background = Theme.For(current, _state.Settings), CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
            bar.SizeChanged += (_, _) => fill.Width = bar.ActualWidth * frac;
            bar.Children.Add(fill);
            p.Children.Add(bar);

            var times = new DockPanel();
            var end = Theme.T(Dk.Hm(current.End), 10, FontWeights.Medium, Theme.Text2);
            DockPanel.SetDock(end, Dock.Right);
            times.Children.Add(end);
            times.Children.Add(Theme.T(Dk.Hm(current.Start), 10, FontWeights.Medium, Theme.Text2));
            p.Children.Add(times);
        }
        else if (next is not null)
        {
            var top = new DockPanel();
            var num = BigNumber(now, next.Start, "til start");
            DockPanel.SetDock(num, Dock.Right);
            top.Children.Add(num);
            var left = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            left.Children.Add(Theme.T("Fri", 10, FontWeights.SemiBold, Theme.Text2));
            left.Children.Add(Theme.T(next.ShortTitle, 17, FontWeights.Bold, wrap: true));
            left.Children.Add(Theme.T(next.Room.Length == 0 ? $"kl. {Dk.Hm(next.Start)}" : $"kl. {Dk.Hm(next.Start)} · {next.Room}", 11, color: Theme.Text2));
            top.Children.Add(left);
            p.Children.Add(top);
        }
        else
        {
            p.Children.Add(Theme.T("Fri resten af dagen", 15, FontWeights.SemiBold));
        }

        if ((current ?? next) is { HasInfo: true } info)
        {
            var note = Line(Theme.Icon("", 11, Theme.Accent), Theme.T(info.Notes.Replace('\n', ' '), 11, color: Theme.Text2));
            note.Margin = new Thickness(0, 8, 0, 0);
            note.Cursor = Cursors.Hand;
            note.ToolTip = "Se info fra læreren";
            note.MouseLeftButtonUp += (_, _) => { _expanded.Add(info.Key); Rebuild(); };
            p.Children.Add(note);
        }

        if (current is not null && next is not null)
        {
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var t = Theme.T(Dk.Hm(next.Start), 12, FontWeights.Medium, Theme.Text2);
            DockPanel.SetDock(t, Dock.Right);
            row.Children.Add(t);
            row.Children.Add(Line(Theme.T("Næste", 11, color: Theme.Text2), Theme.T(next.ShortTitle, 12, FontWeights.Medium)));
            p.Children.Add(row);
        }
        return Theme.Card(p, 13);
    }

    private static UIElement Section(string title)
    {
        var t = Theme.T(title.ToUpperInvariant(), 10, FontWeights.SemiBold, Theme.Text3);
        t.Margin = new Thickness(2, 0, 0, 6);
        return t;
    }

    private static UIElement Divider(string text)
    {
        var g = new Grid { Margin = new Thickness(0, 8, 0, 6) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(Theme.T(text, 10, FontWeights.SemiBold, Theme.Text3));
        var line = new Border { Height = 1, Background = Theme.Line, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        Grid.SetColumn(line, 1);
        g.Children.Add(line);
        return g;
    }

    private UIElement PauseRow(ViggoEvent e, DateTime now)
    {
        bool cur = e.Start <= now && e.End > now;
        var t = Theme.T($"Pause · {e.MinutesLong} min", 10.5, cur ? FontWeights.SemiBold : FontWeights.Normal, cur ? Theme.Text2 : Theme.Text3);
        t.Margin = new Thickness(62, 1, 0, 3);
        return t;
    }

    private UIElement Row(ViggoEvent e, DateTime now)
    {
        bool cur = e.Start <= now && e.End > now;
        bool quiet = e.Kind == EventKind.Routine;
        var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        g.ColumnDefinitions.Add(new ColumnDefinition());

        var times = new StackPanel();
        times.Children.Add(Theme.T(Dk.Hm(e.Start), quiet ? 11.5 : 12.5, cur ? FontWeights.SemiBold : FontWeights.Normal, cur ? Theme.Text : Theme.Text2));
        if (!quiet) times.Children.Add(Theme.T(Dk.Until(e.Start, e.End), 10.5, color: Theme.Text3));
        g.Children.Add(times);

        var bar = new Border
        {
            Width = 3, CornerRadius = new CornerRadius(1.5), Background = Theme.For(e, _state.Settings),
            Opacity = quiet ? 0.5 : 1, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 2),
        };
        Grid.SetColumn(bar, 1);
        g.Children.Add(bar);

        var body = new StackPanel();
        var titleLine = Line(Theme.T(e.ShortTitle, quiet ? 12 : 13, cur ? FontWeights.SemiBold : FontWeights.Normal, quiet && !cur ? Theme.Text2 : Theme.Text));
        if (e.HasInfo && e.Kind != EventKind.Routine) titleLine.Children.Add(new Border { Margin = new Thickness(6, 0, 0, 0), Child = Theme.Icon("", 10, Theme.Text3) });
        body.Children.Add(titleLine);
        var sub = new List<string>();
        if (e.Room.Length > 0) sub.Add(e.Room);
        if (e.Teachers.Count > 0 && e.Kind == EventKind.Lesson) sub.Add(e.Teachers[0]);
        if (sub.Count > 0) body.Children.Add(Theme.T(string.Join(" · ", sub), 11, color: Theme.Text3));
        if (e.Kind == EventKind.Routine && e.Notes.Length > 0)
            body.Children.Add(Line(Theme.Icon("", 10, Theme.Text3), Theme.T(e.Notes, 11, color: Theme.Text3)));

        if (e.HasInfo && e.Kind != EventKind.Routine && _expanded.Contains(e.Key))
        {
            var note = new TextBox
            {
                Text = e.Notes, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, Foreground = Theme.Text2, FontSize = 11.5, FontFamily = Theme.Font,
                Margin = new Thickness(0, 4, 0, 2), Padding = new Thickness(0),
            };
            body.Children.Add(note);
            if (e.Links.Count > 0)
            {
                var links = new WrapPanel();
                foreach (var l in e.Links.Take(6)) links.Children.Add(Pill(LinkLabel(l), () => OpenUrl(l)));
                body.Children.Add(links);
            }
            body.Children.Add(Pill("Åbn i Viggo", () => OpenUrl(e.Link(_state.Client.BaseUrl))));
        }
        Grid.SetColumn(body, 2);
        g.Children.Add(body);

        var row = new Border { Child = g, Padding = new Thickness(4, 3, 4, 3), CornerRadius = new CornerRadius(8), Background = Brushes.Transparent };
        if (e.Kind is EventKind.Lesson or EventKind.Event)
        {
            row.Cursor = Cursors.Hand;
            row.MouseEnter += (_, _) => row.Background = Theme.Surface;
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (_, ev) =>
            {
                if (ev.OriginalSource is DependencyObject d && FindParent<TextBox>(d) is not null) return;
                if (!e.HasInfo) { OpenUrl(e.Link(_state.Client.BaseUrl)); return; }
                if (!_expanded.Remove(e.Key)) _expanded.Add(e.Key);
                Rebuild();
            };
        }
        return row;
    }

    private static T? FindParent<T>(DependencyObject d) where T : DependencyObject
    {
        for (var x = d; x is not null; x = VisualTreeHelper.GetParent(x)) if (x is T t) return t;
        return null;
    }

    private static string LinkLabel(string url)
    {
        var u = url.ToLowerInvariant();
        if (u.Contains("youtu")) return "YouTube";
        if (u.Contains("drive.google") || u.Contains("docs.google")) return "Google Drev";
        try { return new Uri(url).Host.Replace("www.", ""); }
        catch (UriFormatException) { return "Link"; }
    }

    private static Button Pill(string text, Action click)
    {
        var b = new Button
        {
            Content = Theme.T(text, 11, FontWeights.Medium, Theme.Accent),
            Margin = new Thickness(0, 4, 6, 0),
            Padding = new Thickness(9, 3, 9, 3),
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Left,
            Template = PillTemplate(),
        };
        b.Click += (_, _) => click();
        return b;
    }

    private static ControlTemplate PillTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        bd.SetValue(Border.BackgroundProperty, Theme.Surface);
        bd.SetValue(Border.PaddingProperty, new Thickness(9, 3, 9, 3));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        bd.AppendChild(cp);
        t.VisualTree = bd;
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, Theme.SurfaceHover, "bd"));
        t.Triggers.Add(hover);
        return t;
    }

    private UIElement HomeworkRow(Homework h)
    {
        var d = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var check = new Button
        {
            Content = Theme.Icon(h.Done ? "" : "", 14, h.Done ? Theme.Green : Theme.Text2),
            Width = 24, Height = 24, Cursor = Cursors.Hand, Template = FlatTemplate(),
            ToolTip = h.Done ? "Markér som ikke færdig" : "Markér som færdig",
        };
        check.Click += async (_, _) => await _state.ToggleHomework(h);
        DockPanel.SetDock(check, Dock.Left);
        d.Children.Add(check);
        var due = Theme.T(Dk.Day(h.Due), 11, color: Theme.Text2);
        due.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(due, Dock.Right);
        d.Children.Add(due);
        var title = Theme.T(h.Title, 13, color: h.Done ? Theme.Text2 : Theme.Text);
        if (h.Done) title.TextDecorations = TextDecorations.Strikethrough;
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(6, 0, 8, 0);
        title.Cursor = Cursors.Hand;
        title.ToolTip = h.Group.Length > 0 ? h.Group : null;
        title.MouseLeftButtonUp += (_, _) => OpenUrl(h.Link(_state.Client.BaseUrl));
        d.Children.Add(title);
        return d;
    }

    private UIElement LinkRow(string glyph, string text, string path)
    {
        var d = new DockPanel { Cursor = Cursors.Hand, Background = Brushes.Transparent };
        var chev = Theme.Icon("", 10, Theme.Text3);
        DockPanel.SetDock(chev, Dock.Right);
        d.Children.Add(chev);
        d.Children.Add(Line(Theme.Icon(glyph, 13, Theme.Accent), Theme.T(text, 12)));
        d.MouseLeftButtonUp += (_, _) => Open(path);
        return d;
    }

    private void Open(string path) => OpenUrl(_state.Client.BaseUrl + path);

    internal static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Log.Error($"Could not open {url}", ex); }
    }
}
