using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using ViggoPlus.Core;

namespace ViggoPlus.Windows;

/// <summary>The panel above the tray, laid out like the Mac app's MenuView and DayPanel (PanelViews.swift):
/// header, Nu card, the rest of the day, tomorrow, homework, and tabs at the bottom.
/// Built in code and rebuilt on every change (it is small).</summary>
internal sealed class PanelWindow : Window
{
    /// <summary>The Mac panel is 320 wide; the rest is room for the shadow.</summary>
    private const double PanelWidth = 320, ShadowRoom = 10;
    /// <summary>Where every title starts: the time column (42), the colour bar (3) and the gaps (10 + 10).</summary>
    private const double TitleInset = 65;

    private readonly AppState _state;
    private readonly StackPanel _header = new();
    private readonly StackPanel _content = new();
    private readonly ScrollViewer _scroll;
    private readonly Border _frame;
    private readonly Grid _footer = new();
    private readonly HashSet<string> _expanded = [];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(15) };
    private int _builtMinute = -1;

    public Action? OpenLogin { get; set; }
    public Action? OpenSettings { get; set; }

    private string? _loginStage;
    /// <summary>Shown while Viggo+ logs in by itself.</summary>
    public string? LoginStage
    {
        get => _loginStage;
        set { _loginStage = value; if (IsVisible) Rebuild(); }
    }

    public PanelWindow(AppState state)
    {
        _state = state;
        Title = "Viggo+";
        Width = PanelWidth + 2 * ShadowRoom;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = true;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

        _scroll = new ScrollViewer
        {
            // No scroll bar, like the Mac panel: it scrolls with the wheel.
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            Content = _content,
            Margin = new Thickness(0, 10, 0, 0),
        };
        var layout = new Grid { Margin = new Thickness(14, 12, 14, 8) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.Children.Add(_header);
        Grid.SetRow(_scroll, 1);
        layout.Children.Add(_scroll);
        Grid.SetRow(_footer, 2);
        layout.Children.Add(_footer);

        _frame = new Border
        {
            Background = Theme.Bg,
            BorderBrush = Theme.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Child = layout,
            Margin = new Thickness(ShadowRoom),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.45, Color = Colors.Black },
        };
        Content = _frame;

        Deactivated += (_, _) => { if (_more is not { IsOpen: true }) HidePanel(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) HidePanel(); };
        state.Changed += () => { if (IsVisible) Rebuild(); };
        // The minutes in the Nu card and the progress bar follow the clock while the panel is open.
        _clock.Tick += (_, _) => { if (IsVisible && Dk.Now.Minute != _builtMinute) Rebuild(); };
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
        _scroll.MaxHeight = Math.Max(260, wa.Height - 180);
        Show();
        UpdateLayout();
        Left = wa.Right - ActualWidth - 4;
        Top = wa.Bottom - ActualHeight - 4;
        Activate();
        _clock.Start();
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
        _clock.Stop();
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
        _builtMinute = now.Minute;
        BuildHeader(now);
        BuildFooter();
        _content.Children.Clear();
        if (_state.NeedsLogin && _state.Events.Count == 0 && _loginStage is null) return;

        var s = _state.Schedule;
        var set = _state.Settings;
        var all = s.Timeline(now);
        var (current, next) = Schedule.NowNextOf(all, now);
        var shown = set.PanelHidePast ? all.Where(e => e.End > now).ToList() : all;
        var schoolEnd = Schedule.SchoolDay(all).Select(e => e.End).DefaultIfEmpty(DateTime.MinValue).Max();
        var firstEvening = shown.FirstOrDefault(e => e.Kind is EventKind.Routine or EventKind.Custom && e.Start >= schoolEnd);
        bool hasSchool = shown.Any(e => e.Kind is EventKind.Lesson or EventKind.Event);

        if (set.PanelNow && _state.Events.Count > 0) Add(NowCard(current, next, now));

        var bdays = s.Birthdays(now);
        if (set.PanelBirthdays && bdays.Count > 0)
        {
            var b = new DockPanel();
            var cake = Theme.T("🎂", 14);
            cake.FontFamily = new FontFamily("Segoe UI Emoji");
            cake.Margin = new Thickness(0, 0, 8, 0);
            b.Children.Add(cake);
            b.Children.Add(Theme.T($"Fødselsdag i dag: {string.Join(", ", bdays)}", 12, wrap: true));
            Add(b);
        }

        if (set.PanelTimeline && shown.Count > 0)
        {
            var sec = Section("Resten af dagen");
            foreach (var e in shown)
                sec.Children.Add(e.Kind == EventKind.Pause ? PauseRow(e, now) : Row(e, now, hasSchool && firstEvening is not null && e.Id == firstEvening.Id));
            Add(sec);
        }

        if (set.PanelTomorrow && s.NextDayFirst(now) is { } tf)
        {
            var row = new DockPanel();
            var count = Theme.T($"{tf.Count} {(tf.Count == 1 ? "punkt" : "punkter")}", 11, color: Theme.Text3);
            count.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(count, Dock.Right);
            row.Children.Add(count);
            var sun = Theme.Icon("", 14, Theme.Text2);
            sun.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(sun);
            row.Children.Add(Theme.T($"{tf.Label}: {tf.First.ShortTitle} kl. {Dk.Hm(tf.First.Start)}", 12));
            Add(row);
        }

        var hw = _state.Homework.Where(h => h.Day >= now.Date).ToList();
        if (set.PanelHomework && hw.Count > 0)
        {
            var sec = Section("Lektier");
            foreach (var h in hw.Take(5)) sec.Children.Add(HomeworkRow(h));
            Add(sec);
        }

        if (_state.Questionnaires > 0)
        {
            int q = _state.Questionnaires;
            Add(LinkRow("", $"{q} spørgeskema{(q == 1 ? "" : "er")} venter på dig", "/Shared/Questionnaire/Questionnaires"));
        }

        if (_state.Offline || _state.Status.StartsWith("Fejl", StringComparison.Ordinal))
            Add(Theme.T(_state.Status, 11, color: Theme.Red, wrap: true));
    }

    /// <summary>The day's parts sit 10 apart, like the Mac's VStack(spacing: 10).</summary>
    private void Add(FrameworkElement e)
    {
        if (_content.Children.Count > 0) e.Margin = new Thickness(e.Margin.Left, e.Margin.Top + 10, e.Margin.Right, e.Margin.Bottom);
        _content.Children.Add(e);
    }

    /// <summary>A stack whose children sit <paramref name="gap"/> apart.</summary>
    private sealed class Stack(double gap) : StackPanel
    {
        protected override void OnVisualChildrenChanged(DependencyObject added, DependencyObject removed)
        {
            base.OnVisualChildrenChanged(added, removed);
            if (added is FrameworkElement f && Children.IndexOf(f) > 0)
                f.Margin = new Thickness(f.Margin.Left, f.Margin.Top + gap, f.Margin.Right, f.Margin.Bottom);
        }
    }

    private void BuildHeader(DateTime now)
    {
        _header.Children.Clear();
        var first = _state.Profile?.Name.Split(' ').FirstOrDefault();
        _header.Children.Add(Theme.T(first is null ? "Viggo+" : $"Hej {first}", 14, FontWeights.Bold));
        _header.Children.Add(Theme.T(Dk.LongDay(now).CapFirst(), 10.5, color: Theme.Text2));

        if (_loginStage is { } stage)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Theme.Icon("", 12, Theme.Accent));
            var t = Theme.T($"Logger ind … {stage}", 12);
            t.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(t);
            var card = Theme.Card(row, 10, 8, 10);
            card.Margin = new Thickness(0, 10, 0, 0);
            _header.Children.Add(card);
        }
        else if (_state.NeedsLogin)
        {
            _header.Children.Add(LoginCard());
        }
    }

    private UIElement LoginCard()
    {
        var d = new DockPanel();
        var b = new Button
        {
            Content = Theme.T("Log ind", 12, FontWeights.SemiBold, Brushes.White),
            Cursor = Cursors.Hand,
            Template = PillTemplate(Theme.Accent, Theme.Hex("#6E92EE"), 12, new Thickness(12, 4, 12, 4)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        b.Click += (_, _) => { HidePanel(); OpenLogin?.Invoke(); };
        DockPanel.SetDock(b, Dock.Right);
        d.Children.Add(b);
        var icon = Theme.Icon("", 13, Theme.Red);
        icon.Margin = new Thickness(0, 0, 8, 0);
        d.Children.Add(icon);
        d.Children.Add(Theme.T("Du er logget ud af Viggo", 12));
        var card = Theme.Card(d, 10, 8, 10);
        card.Margin = new Thickness(0, 10, 0, 0);
        return card;
    }

    // MARK: Nu card

    /// <summary>The big number and the small word under it: "35" over "min tilbage", "1:05" over "timer tilbage".</summary>
    private static UIElement BigNumber(DateTime a, DateTime b, string suffix)
    {
        int m = Schedule.MinutesUntil(a, b);
        var (num, unit) = m >= 60 ? ($"{m / 60}:{m % 60:00}", "timer") : (m.ToString(), "min");
        var p = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(8, 0, 0, 0) };
        var big = Theme.T(num, 26, FontWeights.SemiBold);
        big.HorizontalAlignment = HorizontalAlignment.Right;
        big.Margin = new Thickness(0, -4, 0, -2);
        p.Children.Add(big);
        var small = Theme.T($"{unit} {suffix}", 10, FontWeights.Medium, Theme.Text2);
        small.HorizontalAlignment = HorizontalAlignment.Right;
        p.Children.Add(small);
        return p;
    }

    private FrameworkElement NowCard(ViggoEvent? current, ViggoEvent? next, DateTime now)
    {
        var p = new Stack(8);
        if (current is not null)
        {
            var top = new DockPanel();
            var num = BigNumber(now, current.End, "tilbage");
            DockPanel.SetDock(num, Dock.Right);
            top.Children.Add(num);
            top.Children.Add(TitleBlock("Nu", current.ShortTitle, current.Room));
            p.Children.Add(top);

            double frac = Math.Clamp((now - current.Start).TotalSeconds / Math.Max(1, (current.End - current.Start).TotalSeconds), 0, 1);
            var bar = new Grid { Height = 4 };
            bar.Children.Add(new Border { Background = Theme.Surface2, CornerRadius = new CornerRadius(2) });
            var fill = new Border { Background = Theme.For(current, _state.Settings), CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
            bar.SizeChanged += (_, _) => fill.Width = Math.Max(4, bar.ActualWidth * frac);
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
            top.Children.Add(TitleBlock("Fri", next.ShortTitle, next.Room.Length == 0 ? $"kl. {Dk.Hm(next.Start)}" : $"kl. {Dk.Hm(next.Start)} · {next.Room}"));
            p.Children.Add(top);
        }
        else
        {
            p.Children.Add(Theme.T("Fri resten af dagen", 15, FontWeights.SemiBold));
        }

        if ((current ?? next) is { HasInfo: true } info)
        {
            var note = new DockPanel { Cursor = Cursors.Hand, Background = Brushes.Transparent, ToolTip = "Se info fra læreren" };
            var icon = Theme.Icon("", 10, Theme.Accent);
            icon.FontWeight = FontWeights.Bold;
            icon.Margin = new Thickness(0, 1, 6, 0);
            icon.VerticalAlignment = VerticalAlignment.Top;
            note.Children.Add(icon);
            note.Children.Add(Theme.T(info.Notes.Replace('\n', ' '), 11, color: Theme.Text2));
            note.MouseLeftButtonUp += (_, _) => { _expanded.Add(info.Key); Rebuild(); };
            p.Children.Add(note);
        }

        if (current is not null && next is not null)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
            var t = Theme.T(Dk.Hm(next.Start), 12, FontWeights.Medium, Theme.Text2);
            DockPanel.SetDock(t, Dock.Right);
            row.Children.Add(t);
            var label = Theme.T("Næste", 11, color: Theme.Text2);
            label.Margin = new Thickness(0, 0, 8, 0);
            label.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(label);
            var title = Theme.T(next.ShortTitle, 12, FontWeights.Medium);
            title.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(title);
            p.Children.Add(row);
        }
        return Theme.Card(p, 13, 11, 12);
    }

    private static StackPanel TitleBlock(string label, string title, string sub)
    {
        var left = new StackPanel();
        left.Children.Add(Theme.T(label, 10, FontWeights.SemiBold, Theme.Text2));
        var t = Theme.T(title, 17, FontWeights.Bold, wrap: true);
        t.Margin = new Thickness(0, 3, 0, 0);
        left.Children.Add(t);
        if (sub.Length > 0)
        {
            var r = Theme.T(sub, 11, color: Theme.Text2);
            r.Margin = new Thickness(0, 3, 0, 0);
            left.Children.Add(r);
        }
        return left;
    }

    // MARK: the day

    /// <summary>A small capitals header ("RESTEN AF DAGEN") with the rows under it, 6 apart.</summary>
    private static StackPanel Section(string title)
    {
        var p = new Stack(6);
        var t = Theme.T(Theme.Spaced(title.ToUpperInvariant()), 10, FontWeights.SemiBold, Theme.Text3);
        t.Margin = new Thickness(0, 4, 0, 0);
        p.Children.Add(t);
        return p;
    }

    private static Grid RowGrid()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        return g;
    }

    private static T At<T>(T e, int col) where T : UIElement
    {
        Grid.SetColumn(e, col);
        return e;
    }

    /// <summary>A break between lessons: quiet, just the time and how long.</summary>
    private static FrameworkElement PauseRow(ViggoEvent e, DateTime now)
    {
        bool cur = e.Start <= now && e.End > now;
        var g = RowGrid();
        g.Children.Add(At(Theme.T(Dk.Hm(e.Start), 10.5, color: cur ? Theme.Text : Theme.Alpha(Theme.Text2, 0.7)), 0));
        g.Children.Add(At(Theme.T($"Pause · {e.MinutesLong} min", 10.5, cur ? FontWeights.SemiBold : FontWeights.Normal, cur ? Theme.Text2 : Theme.Text3), 4));
        if (e.End <= now) g.Opacity = 0.35;
        return g;
    }

    private static bool IsFood(ViggoEvent e)
    {
        var t = e.Title.ToLowerInvariant();
        return e.Kind == EventKind.Routine && e.HasInfo && (t.StartsWith("middag") || t.StartsWith("aftensmad"));
    }

    private FrameworkElement Row(ViggoEvent e, DateTime now, bool dividerAbove)
    {
        bool cur = e.Start <= now && e.End > now;
        bool past = e.End <= now;
        bool quiet = e.Kind == EventKind.Routine;
        bool food = IsFood(e);
        bool hasNote = e.HasInfo || e.Links.Count > 0;
        bool open = _expanded.Contains(e.Key);
        var color = Theme.For(e, _state.Settings);

        var p = new Stack(4);
        if (dividerAbove) p.Children.Add(Divider("Efter skole"));

        var g = RowGrid();
        g.Background = Brushes.Transparent;   // the whole line takes clicks
        var time = Theme.T(Dk.Hm(e.Start), quiet ? 11 : 12, color: cur ? color : Theme.Text2);
        time.Margin = new Thickness(0, quiet ? 1 : 1, 0, 0);
        g.Children.Add(At(time, 0));
        // Routines get an empty slot where lessons have their colour bar, so every title starts at the same line.
        g.Children.Add(At(new Border
        {
            Width = 3, Height = 13, CornerRadius = new CornerRadius(1.5), Background = quiet ? Brushes.Transparent : color,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 0, 0),
        }, 2));
        var title = Theme.T(e.ShortTitle, quiet ? 12 : 13, cur ? FontWeights.SemiBold : FontWeights.Normal, quiet && !cur ? Theme.Text2 : Theme.Text, wrap: true);
        title.MaxHeight = (quiet ? 12 : 13) * 1.35 * 3;
        g.Children.Add(At(title, 4));
        if (hasNote && !food)
        {
            var icon = Theme.Icon(open ? "" : "", 10, Theme.Accent);
            icon.FontWeight = FontWeights.Bold;
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(8, 4, 0, 0);
            g.Children.Add(At(icon, 5));
        }
        if (e.Room.Length > 0)
        {
            var room = Theme.T(e.Room, 11, color: Theme.Text3);
            room.VerticalAlignment = VerticalAlignment.Top;
            room.Margin = new Thickness(10, 2, 0, 0);
            g.Children.Add(At(room, 6));
        }
        if (past) g.Opacity = 0.35;
        p.Children.Add(g);

        if (food)
        {
            var line = new DockPanel { Margin = new Thickness(TitleInset, 0, 0, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            var fork = Theme.T("\U0001F374", 9, color: Theme.Text3);
            fork.FontFamily = new FontFamily("Segoe UI Symbol");
            fork.VerticalAlignment = VerticalAlignment.Top;
            fork.Margin = new Thickness(0, 2, 5, 0);
            line.Children.Add(fork);
            line.Children.Add(Theme.T(e.Notes, 11, color: Theme.Text2, wrap: open));
            line.ToolTip = "Dagens mad fra madplanen";
            line.MouseLeftButtonUp += (_, _) => Flip(e);
            if (past) line.Opacity = 0.35;
            p.Children.Add(line);
        }
        else if (open && hasNote)
        {
            p.Children.Add(NoteBox(e));
        }

        if (food) { }
        else if (hasNote)
        {
            g.Cursor = Cursors.Hand;
            g.ToolTip = open ? null : "Læs info fra læreren";
            g.MouseLeftButtonUp += (_, _) => Flip(e);
        }
        else if (e.Kind is EventKind.Lesson or EventKind.Event)
        {
            g.Cursor = Cursors.Hand;
            g.ToolTip = "Åbn i Viggo";
            g.MouseLeftButtonUp += (_, _) => OpenUrl(e.Link(_state.Client.BaseUrl));
        }
        return p;
    }

    private void Flip(ViggoEvent e)
    {
        if (!_expanded.Remove(e.Key)) _expanded.Add(e.Key);
        Rebuild();
    }

    /// <summary>The teacher's note, folded out under the row: the text, the links as pills, and Viggo.</summary>
    private FrameworkElement NoteBox(ViggoEvent e)
    {
        var p = new Stack(8);
        if (e.HasInfo)
        {
            p.Children.Add(new TextBox
            {
                Text = e.Notes, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, Foreground = Theme.Alpha(Theme.Text, 0.85), FontSize = 11.5, FontFamily = Theme.Font,
                Padding = new Thickness(-2, 0, 0, 0), SelectionBrush = Theme.Accent, CaretBrush = Brushes.Transparent,
            });
        }
        var bottom = new DockPanel();
        var viggo = Theme.T("Åbn i Viggo", 10.5, color: Theme.Text2);
        viggo.Cursor = Cursors.Hand;
        viggo.VerticalAlignment = VerticalAlignment.Center;
        viggo.MouseLeftButtonUp += (_, _) => OpenUrl(e.Link(_state.Client.BaseUrl));
        DockPanel.SetDock(viggo, Dock.Right);
        bottom.Children.Add(viggo);
        var links = new WrapPanel();
        foreach (var l in e.Links.Take(6)) links.Children.Add(LinkPill(LinkLabel(l), () => OpenUrl(l)));
        bottom.Children.Add(links);
        p.Children.Add(bottom);
        var box = Theme.Card(p, 10, 10, 10);
        box.Margin = new Thickness(TitleInset, 0, 0, 2);
        return box;
    }

    private static FrameworkElement Divider(string text)
    {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.Children.Add(At(new Border { Height = 1, Background = Theme.Line, VerticalAlignment = VerticalAlignment.Center }, 0));
        var t = Theme.T(text, 9, FontWeights.Medium, Theme.Text3);
        t.Margin = new Thickness(6, 0, 6, 0);
        g.Children.Add(At(t, 1));
        g.Children.Add(At(new Border { Height = 1, Background = Theme.Line, VerticalAlignment = VerticalAlignment.Center }, 2));
        return g;
    }

    private static string LinkLabel(string url)
    {
        var u = url.ToLowerInvariant();
        if (u.Contains("youtu")) return "YouTube";
        if (u.Contains("drive.google") || u.Contains("docs.google")) return "Drev";
        try { return new Uri(url).Host.Replace("www.", ""); }
        catch (UriFormatException) { return "Link"; }
    }

    private static Button LinkPill(string text, Action click)
    {
        var b = new Button
        {
            Content = Theme.T($"↗ {text}", 10.5, FontWeights.Medium, Theme.Accent),
            Margin = new Thickness(0, 0, 6, 0),
            Cursor = Cursors.Hand,
            Template = PillTemplate(Theme.AccentSoft, Theme.Alpha(Theme.Accent, 0.26), 9, new Thickness(7, 3, 7, 3)),
        };
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A rounded button that is only its content, a fill and a hover fill.</summary>
    private static ControlTemplate PillTemplate(Brush fill, Brush hover, double radius, Thickness pad)
    {
        var t = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border), "bd");
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        bd.SetValue(Border.BackgroundProperty, fill);
        bd.SetValue(Border.PaddingProperty, pad);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        bd.AppendChild(cp);
        t.VisualTree = bd;
        var over = new Trigger { Property = IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter(Border.BackgroundProperty, hover, "bd"));
        t.Triggers.Add(over);
        return t;
    }

    private FrameworkElement HomeworkRow(Homework h)
    {
        var d = new DockPanel();
        var check = new Button
        {
            Content = Theme.Icon(h.Done ? "" : "", 15, h.Done ? Theme.Green : Theme.Text2),
            Cursor = Cursors.Hand,
            Template = PillTemplate(Brushes.Transparent, Brushes.Transparent, 8, new Thickness(0)),
            ToolTip = h.Done ? "Markér som ikke færdig" : "Markér som færdig",
            VerticalAlignment = VerticalAlignment.Center,
        };
        check.Click += async (_, _) => await _state.ToggleHomework(h);
        d.Children.Add(check);
        var due = Theme.T(Dk.Day(h.Due), 11, color: Theme.Text2);
        due.VerticalAlignment = VerticalAlignment.Center;
        due.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(due, Dock.Right);
        d.Children.Add(due);
        var title = Theme.T(h.Title, 13, color: h.Done ? Theme.Text2 : Theme.Text);
        if (h.Done) title.TextDecorations = TextDecorations.Strikethrough;
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(8, 0, 0, 0);
        title.Cursor = Cursors.Hand;
        title.ToolTip = h.Group.Length > 0 ? h.Group : null;
        title.MouseLeftButtonUp += (_, _) => OpenUrl(h.Link(_state.Client.BaseUrl));
        d.Children.Add(title);
        return d;
    }

    private FrameworkElement LinkRow(string glyph, string text, string path)
    {
        var d = new DockPanel { Cursor = Cursors.Hand, Background = Brushes.Transparent };
        var chev = Theme.Icon("", 10, Theme.Text3);
        DockPanel.SetDock(chev, Dock.Right);
        d.Children.Add(chev);
        var icon = Theme.Icon(glyph, 13, Theme.Accent);
        icon.Margin = new Thickness(0, 0, 8, 0);
        d.Children.Add(icon);
        d.Children.Add(Theme.T(text, 12));
        d.MouseLeftButtonUp += (_, _) => Open(path);
        return d;
    }

    // MARK: tabs at the bottom (the Mac's "Faner")

    private Popup? _more;

    private void BuildFooter()
    {
        _footer.Children.Clear();
        _footer.ColumnDefinitions.Clear();
        _footer.Margin = new Thickness(0, 6, 0, 0);
        var line = new Border { Height = 1, Background = Theme.Line, VerticalAlignment = VerticalAlignment.Top };
        Grid.SetColumnSpan(line, 4);
        _footer.Children.Add(line);
        var tabs = new (string Icon, string Title, Action Go, int Badge)[]
        {
            ("", "Viggo", () => Open("/"), 0),
            ("", "Beskeder", () => Open("/Basic/Message/Inbox"), _state.Unread),
            (_state.Syncing ? "" : "", _state.Syncing ? "Henter" : "Opdater", async () => await _state.Sync(), 0),
            ("", "Mere", ShowMore, 0),
        };
        for (int i = 0; i < tabs.Length; i++)
        {
            _footer.ColumnDefinitions.Add(new ColumnDefinition());
            var (icon, title, go, badge) = tabs[i];
            var tab = Tab(icon, title, go, badge);
            Grid.SetColumn(tab, i);
            _footer.Children.Add(tab);
        }
    }

    private static Button Tab(string glyph, string title, Action go, int badge)
    {
        var p = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var icon = Theme.Icon(glyph, 15, Theme.Text2);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.Height = 18;
        var top = new Grid();
        top.Children.Add(icon);
        if (badge > 0)
        {
            var b = new Border
            {
                Background = Theme.Red, CornerRadius = new CornerRadius(7), MinWidth = 14, Height = 14, Padding = new Thickness(4, 0, 4, 0),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(22, -5, 0, 0),
                Child = new TextBlock
                {
                    Text = badge > 99 ? "99+" : badge.ToString(), FontFamily = Theme.Font, FontSize = 9, FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            top.Children.Add(b);
        }
        p.Children.Add(top);
        var t = Theme.T(title, 9.5, FontWeights.Medium, Theme.Text2);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.Margin = new Thickness(0, 3, 0, 0);
        p.Children.Add(t);
        var btn = new Button
        {
            Content = p,
            Cursor = Cursors.Hand,
            ToolTip = title,
            Template = PillTemplate(Brushes.Transparent, Theme.SurfaceHover, 8, new Thickness(0, 6, 0, 5)),
            Margin = new Thickness(1, 5, 1, 0),
        };
        btn.Click += (_, _) => go();
        return btn;
    }

    /// <summary>"Mere": the rest of the tray menu, as a small dark card over the tabs.</summary>
    private void ShowMore()
    {
        var list = new StackPanel();
        void Item(string glyph, string text, Action go)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Theme.Icon(glyph, 13, Theme.Text2));
            var t = Theme.T(text, 12.5);
            t.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(t);
            var b = new Button
            {
                Content = row, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Left,
                Template = PillTemplate(Brushes.Transparent, Theme.SurfaceHover, 7, new Thickness(10, 7, 14, 7)),
            };
            b.Click += (_, _) => { if (_more is not null) _more.IsOpen = false; go(); };
            list.Children.Add(b);
        }
        Item("", "Indstillinger", () => { HidePanel(); OpenSettings?.Invoke(); });
        Item("", _state.NeedsLogin ? "Log ind" : "Log ind igen", () => { HidePanel(); OpenLogin?.Invoke(); });
        Item("", "Afslut Viggo+", () => Application.Current.Shutdown());
        var card = new Border
        {
            Background = Theme.Surface, BorderBrush = Theme.Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10), Padding = new Thickness(4), Child = list,
        };
        _more = new Popup
        {
            Child = card, PlacementTarget = _footer, Placement = PlacementMode.Top, HorizontalOffset = PanelWidth - 28 - 170,
            AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.Fade,
        };
        TextOptions.SetTextFormattingMode(_more, TextFormattingMode.Ideal);
        _more.Closed += (_, _) => { if (!IsActive) HidePanel(); };
        _more.IsOpen = true;
    }

    private void Open(string path) => OpenUrl(_state.Client.BaseUrl + path);

    internal static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Log.Error($"Could not open {url}", ex); }
    }
}
