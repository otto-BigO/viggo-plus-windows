using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ViggoPlus.Core;

namespace ViggoPlus.Windows;

/// <summary>The week as a grid, like the Mac's WeekView: hours down the side, a column per day, each item a block
/// as tall as it lasts. Your own week (a week back, four ahead) or a friend's (this week and next).</summary>
internal sealed class WeekWindow : Window
{
    private const double HourHeight = 52, Gutter = 44, Gap = 6;

    private readonly AppState _state;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly Grid _head = new();
    private readonly Grid _top = new();
    private int _offset;
    private Guid? _person;
    private int _builtMinute = -1;
    private Popup? _popup;

    public WeekWindow(AppState state, Guid? person = null, int offset = 0)
    {
        _state = state;
        _person = person;
        _offset = offset;
        Title = "Viggo+ · Uge";
        Width = 1120;
        Height = 760;
        MinWidth = 860;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Theme.Bg;
        Icon = TrayIcons.AppIconImage();
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        Ui.DarkTitleBar(this);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        _top.Margin = new Thickness(20, 16, 20, 14);
        root.Children.Add(_top);
        _head.Margin = new Thickness(12, 0, 12, 0);
        Grid.SetRow(_head, 1);
        root.Children.Add(_head);
        _scroll.Margin = new Thickness(12, 0, 12, 12);
        Grid.SetRow(_scroll, 2);
        root.Children.Add(_scroll);
        Content = root;

        Action changed = () => { if (IsVisible) Build(); };
        state.Changed += changed;
        Closed += (_, _) => { state.Changed -= changed; _clock.Stop(); };
        _clock.Tick += (_, _) => { if (Dk.Now.Minute != _builtMinute) Build(); };
        _clock.Start();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Left && _offset > Range.Min) { _offset--; Build(); }
            else if (e.Key == Key.Right && _offset < Range.Max) { _offset++; Build(); }
            else if (e.Key == Key.Escape)
            {
                if (_popup is { IsOpen: true }) _popup.IsOpen = false;
                else Close();
            }
        };
        Build();
        Loaded += (_, _) => ScrollToNow();
    }

    private Friend? Person => _person is { } id ? _state.Friends.FirstOrDefault(f => f.Id == id) : null;
    private (int Min, int Max) Range => Person is null ? (-1, 4) : (0, 1);
    private Schedule Schedule => Person is { } f ? _state.FriendSchedule(f) : _state.Schedule;

    private void Build()
    {
        var now = Dk.Now;
        _builtMinute = now.Minute;
        if (_person is not null && Person is null) _person = null;
        _offset = Math.Clamp(_offset, Range.Min, Range.Max);
        var monday = Dk.MondayOf(now).AddDays(7 * _offset);
        var days = Enumerable.Range(0, 7).Select(i => monday.AddDays(i)).ToList();
        var s = Schedule;
        bool friend = Person is not null;
        var items = days.ToDictionary(d => d, d => s.WeekItems(d, friend));
        var hours = Schedule.GridHours(items.Values.SelectMany(x => x));

        BuildTop(monday);
        BuildHead(days, s, friend, now);

        var body = Columns();
        body.Margin = new Thickness(0, 8, 0, 0);
        var labels = new StackPanel();
        for (int h = hours.First; h <= hours.Last; h++)
        {
            var t = Theme.T($"{h:00}:00", 10, color: Theme.Alpha(Theme.Text2, 0.7));
            t.HorizontalAlignment = HorizontalAlignment.Right;
            t.VerticalAlignment = VerticalAlignment.Top;
            t.Height = HourHeight;
            t.Margin = new Thickness(0, -6, 0, 6);
            labels.Children.Add(t);
        }
        body.Children.Add(labels);
        for (int i = 0; i < 7; i++)
        {
            var col = DayColumn(days[i], items[days[i]], hours, now);
            Grid.SetColumn(col, i + 1);
            body.Children.Add(col);
        }
        _scroll.Content = body;
    }

    /// <summary>The gutter for the hours, then seven equal days, <see cref="Gap"/> apart.</summary>
    private static Grid Columns()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gutter) });
        for (int i = 0; i < 7; i++) g.ColumnDefinitions.Add(new ColumnDefinition());
        return g;
    }

    // MARK: the bar at the top

    private void BuildTop(DateTime monday)
    {
        _top.Children.Clear();
        var d = new DockPanel();
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (_state.Friends.Count > 0)
        {
            var who = new Button
            {
                Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 10, 0), ToolTip = "Hvis uge",
                Template = Ui.Flat(Theme.Surface2, Theme.Hex("#363740"), 8, new Thickness(10, 5, 10, 5)),
                Content = Row(Theme.T(Person?.FirstName ?? "Mig", 13, FontWeights.Medium), Theme.Icon("", 10, Theme.Text2)),
            };
            who.Click += (_, _) => PersonMenu(who);
            right.Children.Add(who);
        }
        var (min, max) = Range;
        right.Children.Add(NavButton("", _offset > min, _offset > min ? "Ugen før" : "Viggo+ har ikke flere uger tilbage", () => _offset--));
        var today = Ui.Button(_offset == 0 ? "Denne uge" : "I dag", () => { _offset = 0; Build(); ScrollToNow(); });
        today.IsEnabled = _offset != 0;
        today.Opacity = _offset == 0 ? 0.5 : 1;
        today.Margin = new Thickness(6, 0, 6, 0);
        right.Children.Add(today);
        right.Children.Add(NavButton("", _offset < max, _offset < max ? "Ugen efter" : Person is null ? "Viggo+ har ikke flere uger frem" : "Venners skema går kun en uge frem", () => _offset++));
        DockPanel.SetDock(right, Dock.Right);
        d.Children.Add(right);

        var week = System.Globalization.ISOWeek.GetWeekOfYear(monday);
        var title = Theme.T($"Uge {week}", 22, FontWeights.Bold);
        title.VerticalAlignment = VerticalAlignment.Center;
        var range = Theme.T($"{Dk.Day(monday)} til {Dk.Day(monday.AddDays(6))}", 13, color: Theme.Text2);
        range.VerticalAlignment = VerticalAlignment.Center;
        range.Margin = new Thickness(12, 3, 0, 0);
        d.Children.Add(Row(title, range));
        _top.Children.Add(d);
    }

    private static StackPanel Row(params UIElement[] items)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var i in items)
        {
            if (i is FrameworkElement f) f.VerticalAlignment = VerticalAlignment.Center;
            if (p.Children.Count > 0 && i is FrameworkElement g && g.Margin == default) g.Margin = new Thickness(6, 0, 0, 0);
            p.Children.Add(i);
        }
        return p;
    }

    private Button NavButton(string glyph, bool on, string tip, Action go)
    {
        var b = new Button
        {
            Content = Theme.Icon(glyph, 12, on ? Theme.Text : Theme.Text3), Cursor = on ? Cursors.Hand : Cursors.Arrow, ToolTip = tip,
            Template = Ui.Flat(Theme.Surface2, on ? Theme.Hex("#363740") : Theme.Surface2, 8, new Thickness(10, 7, 10, 7)),
        };
        ToolTipService.SetShowOnDisabled(b, true);
        b.Click += (_, _) => { if (on) { go(); Build(); } };
        return b;
    }

    private void PersonMenu(UIElement target)
    {
        var list = new StackPanel();
        var people = new List<(Guid? Id, string Name)> { (null, "Mig") };
        people.AddRange(_state.Friends.Select(f => ((Guid?)f.Id, f.Name)));
        foreach (var (id, name) in people)
        {
            bool on = id == _person;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var check = Theme.Icon(on ? "" : "", 12, Theme.Accent);
            check.Width = 16;
            row.Children.Add(check);
            var t = Theme.T(name, 12.5);
            t.Margin = new Thickness(6, 0, 0, 0);
            row.Children.Add(t);
            var b = new Button
            {
                Content = row, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Left,
                Template = Ui.Flat(Brushes.Transparent, Theme.SurfaceHover, 6, new Thickness(8, 6, 14, 6)),
            };
            b.Click += (_, _) => { _person = id; _popup!.IsOpen = false; Build(); ScrollToNow(); };
            list.Children.Add(b);
        }
        Pop(target, list, PlacementMode.Bottom);
    }

    private void Pop(UIElement target, UIElement content, PlacementMode where)
    {
        if (_popup is { IsOpen: true }) _popup.IsOpen = false;
        _popup = new Popup
        {
            PlacementTarget = target, Placement = where, StaysOpen = false, AllowsTransparency = true, HorizontalOffset = where == PlacementMode.Right ? 6 : 0,
            Child = Card(content),
        };
        _popup.IsOpen = true;
    }

    private static Border Card(UIElement content) => new()
    {
        Background = Theme.Surface2, CornerRadius = new CornerRadius(10), Padding = new Thickness(4), Child = content,
        BorderBrush = Theme.Line, BorderThickness = new Thickness(1),
    };

    /// <summary>For --shot --lesson: the card a click on that lesson opens, on its own.</summary>
    public FrameworkElement? DetailsCard(int id)
    {
        var e = _state.Events.FirstOrDefault(x => x.Id == id);
        return e is null ? null : Card(DetailsContent(e, (SolidColorBrush)Theme.For(e, _state.Settings)));
    }

    // MARK: day names, birthdays, duty and homework

    private void BuildHead(List<DateTime> days, Schedule s, bool friend, DateTime now)
    {
        _head.Children.Clear();
        var g = Columns();
        for (int i = 0; i < 7; i++)
        {
            var d = days[i];
            bool today = d.Date == now.Date;
            var p = new StackPanel { Margin = new Thickness(Gap + 6, 0, 6, 6) };
            var name = Theme.T(d.ToString("dddd", Dk.Culture).CapFirst(), 13, FontWeights.SemiBold);
            var num = Theme.T($"{d.Day}.", 13, color: today ? Brushes.White : Theme.Text2);
            UIElement numBox = today
                ? new Border { Background = Theme.Accent, CornerRadius = new CornerRadius(9), Padding = new Thickness(6, 1, 6, 1), Child = num }
                : num;
            var top = Row(name, numBox);
            ((FrameworkElement)top.Children[1]).Margin = new Thickness(5, 0, 0, 0);
            p.Children.Add(top);

            foreach (var b in s.Birthdays(d)) p.Children.Add(Note("🎂", b, "Fødselsdag", emoji: true));
            var duty = s.Duties(d);
            if (duty.Count > 0)
                p.Children.Add(Note("", $"{duty.Count} vagt{(duty.Count == 1 ? "" : "er")}",
                    string.Join("\n", duty.Select(x => $"{Dk.Hm(x.Start)}\u2013{Dk.Hm(x.End)} {x.Title}"))));
            if (!friend)
                foreach (var h in _state.Homework.Where(h => h.Due.Date == d.Date))
                {
                    var hw = Note(h.Done ? "" : "", h.Title, h.Group.Length > 0 ? h.Group : h.Title, color: h.Done ? Theme.Green : null, done: h.Done);
                    hw.Cursor = Cursors.Hand;
                    hw.MouseLeftButtonUp += (_, _) => PanelWindow.OpenUrl(h.Link(_state.Client.BaseUrl));
                    p.Children.Add(hw);
                }
            Grid.SetColumn(p, i + 1);
            g.Children.Add(p);
        }
        _head.Children.Add(g);
    }

    private static DockPanel Note(string glyph, string text, string tip, bool emoji = false, Brush? color = null, bool done = false)
    {
        var d = new DockPanel { Margin = new Thickness(0, 4, 0, 0), ToolTip = tip, Background = Brushes.Transparent };
        var icon = emoji ? Theme.T(glyph, 10) : Theme.Icon(glyph, 11, color ?? Theme.Text2);
        if (emoji) icon.FontFamily = new FontFamily("Segoe UI Emoji");
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 1, 5, 0);
        DockPanel.SetDock(icon, Dock.Left);
        d.Children.Add(icon);
        var t = Theme.T(text, 11, color: done ? Theme.Text2 : emoji || glyph == "" ? Theme.Text2 : Theme.Text, wrap: true);
        t.MaxHeight = 11 * 1.3 * 2;
        t.TextTrimming = TextTrimming.CharacterEllipsis;
        d.Children.Add(t);
        return d;
    }

    // MARK: the grid

    private FrameworkElement DayColumn(DateTime day, List<ViggoEvent> items, (int First, int Last) hours, DateTime now)
    {
        var top = day.Date.AddHours(hours.First);
        var bottom = hours.Last >= 24 ? day.Date.AddDays(1) : day.Date.AddHours(hours.Last);
        double Y(DateTime t) => (t - top).TotalHours * HourHeight;
        int count = hours.Last - hours.First + 1;

        var canvas = new Grid { Height = count * HourHeight };
        for (int h = 0; h < count; h++)
            canvas.Children.Add(new Border
            {
                Height = 1, Background = Theme.Alpha(Theme.Hex("#FFFFFF"), 0.05), VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, h * HourHeight, 0, 0), IsHitTestVisible = false,
            });

        var blocks = new List<(FrameworkElement El, int Lane, int Lanes)>();
        foreach (var (e, lane, lanes) in Schedule.Lanes(items))
        {
            var s = e.Start > top ? e.Start : top;
            var en = e.End < bottom ? e.End : bottom;
            double min = e.Kind == EventKind.Pause ? 6 : e.Kind == EventKind.Routine ? 13 : 20;
            double h = Math.Max(min, Y(en) - Y(s) - 2);
            var el = e.Kind == EventKind.Pause ? PauseBlock(e, h, now) : Block(e, h, now);
            el.HorizontalAlignment = HorizontalAlignment.Left;
            el.VerticalAlignment = VerticalAlignment.Top;
            el.Tag = Y(s) + 1;
            Panel.SetZIndex(el, e.Kind == EventKind.Pause ? 0 : 1);
            canvas.Children.Add(el);
            blocks.Add((el, lane, lanes));
        }
        // Widths need the column's width, so the blocks are placed when it is known.
        canvas.SizeChanged += (_, _) =>
        {
            double width = canvas.ActualWidth;
            foreach (var (el, lane, lanes) in blocks)
            {
                double w = Math.Max(10, (width - (lanes - 1) * 3) / lanes);
                el.Width = w;
                el.Margin = new Thickness(lane * (w + 3), (double)el.Tag, 0, 0);
            }
        };

        if (day.Date == now.Date && now > top && now < bottom)
        {
            var line = new Grid { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-4, Y(now) - 4, 0, 0), IsHitTestVisible = false };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Theme.Accent });
            var bar = new Border { Height = 1.5, Background = Theme.Accent, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(bar, 1);
            line.Children.Add(bar);
            Panel.SetZIndex(line, 10);
            canvas.Children.Add(line);
        }

        var col = new Border { Background = Theme.Surface, CornerRadius = new CornerRadius(10), Child = canvas, Margin = new Thickness(Gap, 0, 0, 0) };
        return col;
    }

    private static FrameworkElement PauseBlock(ViggoEvent e, double h, DateTime now)
    {
        var b = new Border
        {
            Height = h, CornerRadius = new CornerRadius(3), Background = Theme.Alpha(Theme.Hex("#8E8E93"), 0.14),
            Opacity = e.End < now ? 0.55 : 1, ToolTip = $"Pause {Dk.Hm(e.Start)}\u2013{Dk.Hm(e.End)}",
        };
        if (h >= 14)
        {
            var t = Theme.T("Pause", 9, FontWeights.Medium, Theme.Text3);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new Thickness(7, 0, 0, 0);
            b.Child = t;
        }
        return b;
    }

    private FrameworkElement Block(ViggoEvent e, double h, DateTime now)
    {
        var tint = (SolidColorBrush)Theme.For(e, _state.Settings);
        bool roomy = h >= 44;
        double size = h < 18 ? 9.5 : 11;
        int lines = h >= 96 ? 4 : h >= 70 ? 3 : roomy ? 2 : 1;

        var text = new StackPanel { Margin = new Thickness(10, roomy ? 4 : h < 18 ? 0 : 2, 4, 0) };
        var title = Theme.T(e.ShortTitle, size, FontWeights.SemiBold, wrap: lines > 1);
        title.MaxHeight = size * 1.3 * lines;
        // Whole words only: a narrow lane cuts a long word with "…" instead of breaking it in the middle.
        if (lines > 1) title.TextWrapping = TextWrapping.WrapWithOverflow;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        if (h < 18) title.VerticalAlignment = VerticalAlignment.Center;
        text.Children.Add(title);
        if (roomy) text.Children.Add(Theme.T($"{Dk.Hm(e.Start)}\u2013{Dk.Hm(e.End)}", 9.5, color: Theme.Text2));
        if (h >= 58 && e.Room.Length > 0) text.Children.Add(Theme.T(e.Room, 9.5, color: Theme.Text2));

        var g = new Grid();
        g.Children.Add(text);
        g.Children.Add(new Border
        {
            Width = 3, CornerRadius = new CornerRadius(2), Background = tint, HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, Math.Min(3, h / 4), 0, Math.Min(3, h / 4)),
        });
        if (e.HasInfo || e.Links.Count > 0)
        {
            var icon = Theme.Icon("", 9, tint);
            icon.FontWeight = FontWeights.Bold;
            icon.HorizontalAlignment = HorizontalAlignment.Right;
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(0, 4, 4, 0);
            g.Children.Add(icon);
        }
        var b = new Border
        {
            Height = h, CornerRadius = new CornerRadius(6), Background = Theme.Alpha(tint, 0.22), Child = g, ClipToBounds = true,
            Opacity = e.End < now ? 0.55 : 1, Cursor = Cursors.Hand,
            ToolTip = $"{e.Title}\n{Dk.Hm(e.Start)}\u2013{Dk.Hm(e.End)}{(e.Room.Length > 0 ? " · " + e.Room : "")}",
        };
        if (e.Kind is EventKind.Lesson or EventKind.Event or EventKind.Routine && e.Id > 0)
            b.MouseLeftButtonUp += (_, _) => Details(b, e, tint);
        return b;
    }

    /// <summary>The lesson's card: time, room, teachers, the teacher's note, links and "Åbn i Viggo".</summary>
    private void Details(UIElement target, ViggoEvent e, SolidColorBrush tint) => Pop(target, DetailsContent(e, tint), PlacementMode.Right);

    private StackPanel DetailsContent(ViggoEvent e, SolidColorBrush tint)
    {
        var p = new StackPanel { Width = 300, Margin = new Thickness(10, 8, 10, 10) };
        var head = new DockPanel();
        var bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Background = tint, Margin = new Thickness(0, 2, 8, 2) };
        DockPanel.SetDock(bar, Dock.Left);
        head.Children.Add(bar);
        var hp = new StackPanel();
        hp.Children.Add(Theme.T(e.Title, 14, FontWeights.SemiBold, wrap: true));
        var when = $"{e.Start.ToString("dddd d. MMM", Dk.Culture).CapFirst()} · {Dk.Hm(e.Start)}\u2013{Dk.Hm(e.End)}";
        var sub = Theme.T(when + (e.Room.Length > 0 ? " · " + e.Room : ""), 11.5, color: Theme.Text2, wrap: true);
        sub.Margin = new Thickness(0, 2, 0, 0);
        hp.Children.Add(sub);
        head.Children.Add(hp);
        p.Children.Add(head);
        if (e.Teachers.Count > 0)
        {
            var t = Theme.T(string.Join(", ", e.Teachers), 11.5, color: Theme.Text2, wrap: true);
            t.Margin = new Thickness(11, 6, 0, 0);
            p.Children.Add(t);
        }
        if (e.HasInfo)
        {
            var notes = new TextBox
            {
                Text = e.Notes, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
                Background = Brushes.Transparent, Foreground = Theme.Alpha(Theme.Text, 0.85), FontSize = 11.5, FontFamily = Theme.Font,
                SelectionBrush = Theme.Accent, CaretBrush = Brushes.Transparent, MaxHeight = 220,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(9, 8, 0, 0),
            };
            Ui.DarkScrollBar(notes);
            p.Children.Add(notes);
        }
        var links = new WrapPanel { Margin = new Thickness(11, 8, 0, 0) };
        foreach (var l in e.Links.Take(6))
        {
            var url = l;
            var label = Uri.TryCreate(l, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : l;
            links.Children.Add(Ui.Button("↗ " + label, () => PanelWindow.OpenUrl(url)));
            ((FrameworkElement)links.Children[^1]).Margin = new Thickness(0, 0, 6, 6);
        }
        links.Children.Add(Ui.Button("Åbn i Viggo", () => PanelWindow.OpenUrl(e.Link(_state.Client.BaseUrl)), Theme.Accent, Brushes.White));
        p.Children.Add(links);
        return p;
    }

    /// <summary>This week opens with the hour before now at the top, instead of 08:00.</summary>
    private void ScrollToNow()
    {
        if (_offset != 0) { _scroll.ScrollToTop(); return; }
        var items = Enumerable.Range(0, 7).Select(i => Dk.MondayOf(Dk.Now).AddDays(i)).SelectMany(d => Schedule.WeekItems(d, Person is not null));
        var (first, last) = Schedule.GridHours(items);
        int hr = Dk.Now.Hour - 1;
        _scroll.UpdateLayout();
        _scroll.ScrollToVerticalOffset(hr > first && hr <= last ? (hr - first) * HourHeight : 0);
    }
}
