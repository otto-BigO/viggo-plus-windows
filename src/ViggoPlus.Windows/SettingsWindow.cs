using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ViggoPlus.Core;

namespace ViggoPlus.Windows;

/// <summary>Indstillinger, laid out like the Mac app's SettingsView: your account at the top of a sidebar,
/// a coloured icon for each page, and grouped cards of switches on the right.
/// Only the pages that do something on Windows are here.</summary>
internal sealed class SettingsWindow : Window
{
    internal enum Page { Konto, Generelt, Panel, Ikonet, Timer, Egne, Venner, Notifikationer }

    private static readonly (Page Page, string Title, string Glyph, string Color)[] Pages =
    [
        (Page.Generelt, "Generelt", "", "#8E8E93"),
        (Page.Panel, "Panel", "", "#40C8E0"),
        (Page.Ikonet, "Ikonet", "", "#5E5CE6"),
        (Page.Timer, "Timer", "", "#FF375F"),
        (Page.Egne, "Egne punkter", "", "#30D158"),
        (Page.Venner, "Venner", "", "#0A84FF"),
        (Page.Notifikationer, "Notifikationer", "", "#FF453A"),
    ];

    private readonly AppState _state;
    private readonly Action _logout;
    private readonly Action _login;
    private readonly Action _testNotice;
    private readonly StackPanel _sidebar = new() { Margin = new Thickness(10, 14, 10, 10) };
    private readonly ScrollViewer _scroll;
    private Page _page;

    public SettingsWindow(AppState state, Action logout, Action testNotice, Action? login = null, Page page = Page.Konto)
    {
        _state = state;
        _logout = logout;
        _login = login ?? (() => { });
        _testNotice = testNotice;
        _page = page;
        Title = "Viggo+ · Indstillinger";
        Width = 760;
        Height = 560;
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Theme.Bg;
        Icon = TrayIcons.AppIconImage();
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        Ui.DarkTitleBar(this);

        _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(24, 20, 14, 24) };
        Ui.DarkScrollBar(_scroll);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var side = new Border { Background = Theme.Surface, BorderBrush = Theme.Line, BorderThickness = new Thickness(0, 0, 1, 0), Child = _sidebar };
        grid.Children.Add(side);
        Grid.SetColumn(_scroll, 1);
        grid.Children.Add(_scroll);
        Content = grid;
        Show(page);

        // The update row says what the updater is doing while the page is open.
        Action changed = () => Dispatcher.BeginInvoke(() => { if (_page == Page.Generelt) Refresh(); });
        Updater.Shared.Changed += changed;
        Closed += (_, _) => Updater.Shared.Changed -= changed;
    }

    /// <summary>Draws the page again where it is scrolled to.</summary>
    private void Refresh()
    {
        var off = _scroll.VerticalOffset;
        Show(_page);
        _scroll.UpdateLayout();
        _scroll.ScrollToVerticalOffset(off);
    }

    private void Show(Page page)
    {
        _page = page;
        BuildSidebar();
        var p = new StackPanel { MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Stretch };
        switch (page)
        {
            case Page.Konto: Konto(p); break;
            case Page.Generelt: Generelt(p); break;
            case Page.Panel: PanelPage(p); break;
            case Page.Ikonet: Ikonet(p); break;
            case Page.Timer: Timer(p); break;
            case Page.Egne: Egne(p); break;
            case Page.Venner: Venner(p); break;
            case Page.Notifikationer: Notifikationer(p); break;
        }
        _scroll.Content = p;
        _scroll.ScrollToTop();
    }

    // MARK: sidebar

    private void BuildSidebar()
    {
        _sidebar.Children.Clear();
        var name = _state.Profile?.Name ?? "Ikke logget ind";
        var me = new DockPanel();
        var avatar = Avatar(name, 34);
        DockPanel.SetDock(avatar, Dock.Left);
        me.Children.Add(avatar);
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        who.Children.Add(Theme.T(name, 13, FontWeights.SemiBold, _page == Page.Konto ? Brushes.White : Theme.Text));
        who.Children.Add(Theme.T("Viggo-konto", 11, color: _page == Page.Konto ? Theme.Alpha(Theme.Hex("#FFFFFF"), 0.75) : Theme.Text2));
        me.Children.Add(who);
        _sidebar.Children.Add(SideButton(me, Page.Konto, new Thickness(8, 8, 8, 8)));
        var gap = new Border { Height = 10 };
        _sidebar.Children.Add(gap);
        foreach (var (page, title, glyph, color) in Pages)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var square = new Border
            {
                Width = 24, Height = 24, CornerRadius = new CornerRadius(6), Background = Theme.Hex(color),
                Child = new TextBlock
                {
                    Text = glyph, FontFamily = Theme.Icons, FontSize = 12.5, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            row.Children.Add(square);
            var t = Theme.T(title, 13.5, color: _page == page ? Brushes.White : Theme.Text);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(t);
            _sidebar.Children.Add(SideButton(row, page, new Thickness(8, 5, 8, 5)));
        }
    }

    private Button SideButton(UIElement content, Page page, Thickness pad)
    {
        bool on = _page == page;
        var b = new Button
        {
            Content = content, Cursor = Cursors.Hand, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 1, 0, 1),
            Template = Ui.Flat(on ? Theme.Accent : Brushes.Transparent, on ? Theme.Accent : Theme.SurfaceHover, 8, pad),
        };
        b.Click += (_, _) => Show(page);
        return b;
    }

    /// <summary>A round picture with initials, orange like the Mac's own.</summary>
    private static Border Avatar(string name, double size)
    {
        var initials = string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetter(w[0])).Take(2).Select(w => char.ToUpperInvariant(w[0])));
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2),
            Background = new LinearGradientBrush(Color.FromRgb(0xFF, 0xB0, 0x4C), Color.FromRgb(0xFF, 0x86, 0x2E), 90),
            Child = new TextBlock
            {
                Text = initials.Length == 0 ? "V" : initials, FontFamily = Theme.Font, FontSize = size * 0.38, FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    private void Save() => _state.SaveSettings();

    // MARK: Konto

    private void Konto(StackPanel p)
    {
        var s = _state.Settings;
        p.Children.Add(Ui.PageTitle("Konto"));
        var me = new DockPanel { Margin = new Thickness(10) };
        var action = _state.NeedsLogin
            ? Ui.Button("Log ind", () => { Close(); _login(); }, Theme.Accent, Brushes.White)
            : Ui.Button("Log ud", () => { Close(); _logout(); });
        DockPanel.SetDock(action, Dock.Right);
        me.Children.Add(action);
        me.Children.Add(Avatar(_state.Profile?.Name ?? "", 48));
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        who.Children.Add(Theme.T(_state.Profile?.Name ?? "Ikke logget ind", 14, FontWeights.SemiBold));
        who.Children.Add(Theme.T(new Uri(s.SchoolUrl).Host, 11.5, color: Theme.Text2));
        me.Children.Add(who);
        p.Children.Add(Ui.Group(me));

        p.Children.Add(Ui.Header("Automatisk login"));
        if (LoginStore.IsSet)
        {
            var key = Theme.Icon("", 15, Theme.Text);
            var user = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            user.Children.Add(key);
            var u = Theme.T(LoginStore.User ?? "", 13);
            u.Margin = new Thickness(10, 0, 0, 0);
            u.VerticalAlignment = VerticalAlignment.Center;
            user.Children.Add(u);
            var row = new DockPanel { Margin = new Thickness(10, 8, 10, 8) };
            var remove = Ui.Button("Fjern", () => { LoginStore.Clear(); Show(Page.Konto); });
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(user);
            p.Children.Add(Ui.Group(row, Ui.SwitchRow(_state, "Log ind selv når sessionen udløber", s.AutoLogin, v => s.AutoLogin = v)));
            p.Children.Add(Ui.Caption("Viggo+ logger selv ind med SkoleIT, når sessionen udløber. Koden gemmes krypteret, så kun din Windows-bruger kan læse den."));
            return;
        }

        var form = new StackPanel { Margin = new Thickness(10) };
        form.Children.Add(Theme.T("Brugernavn", 11.5, color: Theme.Text2));
        var userField = Ui.Field("", "navn1234 eller navn1234@cloud.skoleit.dk");
        userField.Margin = new Thickness(0, 4, 0, 10);
        form.Children.Add(userField);
        form.Children.Add(Theme.T("Adgangskode", 11.5, color: Theme.Text2));
        var pass = Ui.Password();
        pass.Margin = new Thickness(0, 4, 0, 12);
        form.Children.Add(pass);
        var result = Theme.T("", 12, color: Theme.Text2, wrap: true);
        Button? save = null;
        save = Ui.Button("Gem og log ind", async () =>
        {
            var name = Ui.Box(userField).Text.Trim();
            if (name.Length == 0 || pass.Password.Length == 0) { result.Text = "Skriv brugernavn og adgangskode."; return; }
            LoginStore.Save(name, pass.Password);
            save!.IsEnabled = false;
            result.Foreground = Theme.Text2;
            result.Text = "Logger ind …";
            bool ok = await _state.TryAutoLogin(force: true, fresh: true);
            save.IsEnabled = true;
            if (ok) { pass.Clear(); Show(Page.Konto); return; }
            LoginStore.Clear();
            result.Foreground = Theme.Red;
            result.Text = $"Det virkede ikke: {_state.LastAutoLoginError}";
        }, Theme.Accent, Brushes.White);
        save.HorizontalAlignment = HorizontalAlignment.Left;
        form.Children.Add(save);
        result.Margin = new Thickness(0, 8, 0, 0);
        form.Children.Add(result);
        p.Children.Add(Ui.Group(form));
        p.Children.Add(Ui.Caption("Skriv dit SkoleIT-login, så logger Viggo+ selv ind igen, når Viggo logger dig ud. Koden gemmes krypteret, så kun din Windows-bruger kan læse den."));
    }

    // MARK: Generelt

    private void Generelt(StackPanel p)
    {
        var s = _state.Settings;
        p.Children.Add(Ui.PageTitle("Generelt"));
        p.Children.Add(Ui.Group(
            Ui.Row("Start Viggo+ når Windows starter", Ui.Switch(AutoStart.IsOn, v => { s.StartAtLogin = v; AutoStart.Set(v); Save(); }))));

        p.Children.Add(Ui.Header("Opdateringer"));
        var up = Updater.Shared;
        var install = Ui.SwitchRow(_state, "Installer dem selv, når pc'en ikke bruges", s.AutoInstall, v => s.AutoInstall = v);
        install.IsEnabled = s.AutoUpdate;
        install.Opacity = s.AutoUpdate ? 1 : 0.45;
        var action = up.ReadyVersion is { } ready
            ? Ui.Button($"Installer {ready}", up.Install, Theme.Accent, Brushes.White)
            : Ui.Button("Tjek nu", () => _ = up.Check(manual: true));
        p.Children.Add(Ui.Group(
            Ui.SwitchRow(_state, "Tjek automatisk for nye versioner", s.AutoUpdate, v => { s.AutoUpdate = v; Refresh(); }),
            install,
            Ui.Row($"Version {up.Current}", action, up.LastResult.Length > 0 ? up.LastResult : null)));
        p.Children.Add(Ui.Caption("Viggo+ henter nye versioner fra GitHub og opdaterer sig selv efter 5 minutter uden brug. Den starter igen i proceslinjen bagefter."));

        p.Children.Add(Ui.Header("Genvejstast"));
        p.Children.Add(Ui.Group(Ui.SwitchRow(_state, "Åbn panelet med Alt+V", s.Hotkey, v => s.Hotkey = v)));
        p.Children.Add(Ui.Caption("Gælder fra næste gang Viggo+ starter."));

        p.Children.Add(Ui.Header("Om"));
        var log = Ui.Button("Åbn log", () => PanelWindow.OpenUrl(Log.FilePath));
        var site = Ui.Button("GitHub", () => PanelWindow.OpenUrl(Updater.Repo));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(site);
        log.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(log);
        p.Children.Add(Ui.Group(Ui.Row("Viggo+ til Windows", buttons)));
        p.Children.Add(Ui.Caption("Viggo+ er ikke tilknyttet Viggo eller KOMiT."));
    }

    // MARK: Panel

    private void PanelPage(StackPanel p)
    {
        var s = _state.Settings;
        p.Children.Add(Ui.PageTitle("Panel"));
        p.Children.Add(Ui.Header("Vis i panelet"));
        p.Children.Add(Ui.Group(
            Ui.SwitchRow(_state, "Nu-kort (hvad sker der lige nu)", s.PanelNow, v => s.PanelNow = v),
            Ui.SwitchRow(_state, "Resten af dagen", s.PanelTimeline, v => s.PanelTimeline = v),
            Ui.SwitchRow(_state, "Middag og værelsestjek mellem timerne", s.PanelLunch, v => s.PanelLunch = v),
            Ui.SwitchRow(_state, "Pauser mellem klassens timer", s.PanelBreaks, v => s.PanelBreaks = v),
            Ui.SwitchRow(_state, "Dagens mad fra madplanen under Middag og Aftensmad", s.PanelMeals, v => s.PanelMeals = v),
            Ui.SwitchRow(_state, "I morgen", s.PanelTomorrow, v => s.PanelTomorrow = v),
            Ui.SwitchRow(_state, "Lektier", s.PanelHomework, v => s.PanelHomework = v),
            Ui.SwitchRow(_state, "Venner nu", s.PanelFriendsNow, v => s.PanelFriendsNow = v),
            Ui.SwitchRow(_state, "Fødselsdage", s.PanelBirthdays, v => s.PanelBirthdays = v),
            Ui.SwitchRow(_state, "Skjul det der er overstået", s.PanelHidePast, v => s.PanelHidePast = v)));

        var titles = _state.Schedule.RoutineTitles();
        if (titles.Count == 0) return;
        p.Children.Add(Ui.Header("Hverdag i løbet af dagen"));
        p.Children.Add(Ui.Group(titles.Select(t => Ui.SwitchRow(_state, t, s.IncludedRoutines.Contains(t), v =>
        {
            s.IncludedRoutines.Remove(t);
            if (v) s.IncludedRoutines.Add(t);
        })).ToArray()));
        p.Children.Add(Ui.Caption("Hverdagspunkter du slår til, står i panelet som almindelige punkter hele dagen."));
    }

    // MARK: Ikonet (the Mac's Menubar)

    private void Ikonet(StackPanel p)
    {
        var s = _state.Settings;
        var sched = _state.Schedule;
        p.Children.Add(Ui.PageTitle("Ikonet"));
        p.Children.Add(Ui.Group(
            Ui.SwitchRow(_state, "Vis hverdag efter skoletid", s.BarRoutine, v => s.BarRoutine = v,
                "Når dagens sidste time er slut, tæller ikonet ned til fx Aftensmad og Godnat.", bold: true),
            Ui.SwitchRow(_state, "Vis pauser mellem timerne", s.BarBreaks, v => s.BarBreaks = v,
                "I pausen mellem klassens timer tæller ikonet ned til næste time.", bold: true)));

        var titles = sched.RoutineTitles();
        if (titles.Count == 0) return;
        p.Children.Add(Ui.Header("Hvad skal vises"));
        p.Children.Add(Ui.Group(titles.Select(t => Ui.SwitchRow(_state, t, sched.InBar(t), v =>
        {
            // The first change turns the evening defaults into your own list.
            var picked = s.BarItems ?? titles.Where(sched.InBar).ToList();
            picked.Remove(t);
            if (v) picked.Add(t);
            s.BarItems = picked;
        })).ToArray()));
        p.Children.Add(Ui.Caption("Musen over ikonet viser fx \"Aftensmad → 18:00\"."));
    }

    // MARK: Timer

    private void Timer(StackPanel p)
    {
        var s = _state.Settings;
        p.Children.Add(Ui.PageTitle("Timer"));
        var intro = new Border { Background = Theme.Surface, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 12, 10) };
        intro.Child = Theme.T("Giv timer dine egne navne og farver. Navnet bruges i ikonet, panelet og notifikationerne.", 12, color: Theme.Text2, wrap: true);
        p.Children.Add(intro);

        var lessons = _state.Events.Where(e => e.Kind is EventKind.Lesson or EventKind.Event)
            .GroupBy(e => e.BaseTitle).Select(g => g.First())
            .OrderBy(e => e.BaseTitle, StringComparer.Create(Dk.Culture, true)).ToList();
        p.Children.Add(Ui.Header("Timer"));
        if (lessons.Count == 0)
        {
            p.Children.Add(Ui.Caption("Ingen timer endnu. De kommer, når Viggo+ har hentet dit skema."));
            return;
        }
        p.Children.Add(Ui.Group(lessons.Select(e =>
        {
            var g = new Grid { Margin = new Thickness(10, 7, 10, 7) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var swatch = Swatch(e);
            g.Children.Add(swatch);
            var name = Theme.T(e.BaseTitle, 13, color: Theme.Text2);
            name.VerticalAlignment = VerticalAlignment.Center;
            name.Margin = new Thickness(12, 0, 12, 0);
            Grid.SetColumn(name, 1);
            g.Children.Add(name);
            var own = Ui.Field(s.LessonNames.GetValueOrDefault(e.BaseTitle, ""), "Eget navn", v =>
            {
                if (v.Trim().Length == 0) s.LessonNames.Remove(e.BaseTitle);
                else s.LessonNames[e.BaseTitle] = v.Trim();
                Save();
            }, plain: true);
            own.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(own, 2);
            g.Children.Add(own);
            return (FrameworkElement)g;
        }).ToArray()));
    }

    private static readonly string[] Colors =
        ["#0A84FF", "#5E5CE6", "#BF5AF2", "#FF375F", "#FF453A", "#FF9F0A", "#FFD60A", "#30D158", "#63E6E2", "#64D2FF", "#AC8E68", "#98989D"];

    /// <summary>The lesson's colour as a capsule; a click opens the colours to pick from.</summary>
    private Button Swatch(ViggoEvent e)
    {
        var s = _state.Settings;
        var b = new Button
        {
            Cursor = Cursors.Hand, ToolTip = "Vælg farve",
            Template = Ui.Flat(Theme.Surface2, Theme.Hex("#363740"), 12, new Thickness(4)),
            Content = new Border { Width = 40, Height = 16, CornerRadius = new CornerRadius(8), Background = Theme.For(e, s) },
        };
        b.Click += (_, _) =>
        {
            var grid = new UniformGrid { Columns = 6 };
            var pop = new Popup { PlacementTarget = b, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4 };
            foreach (var c in Colors)
            {
                var dot = new Button
                {
                    Width = 26, Height = 26, Margin = new Thickness(3), Cursor = Cursors.Hand,
                    Template = Ui.Flat(Brushes.Transparent, Theme.SurfaceHover, 13, new Thickness(3)),
                    Content = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Theme.Hex(c) },
                };
                dot.Click += (_, _) => { s.LessonColors[e.BaseTitle] = c; Save(); pop.IsOpen = false; Show(Page.Timer); };
                grid.Children.Add(dot);
            }
            var panel = new StackPanel();
            panel.Children.Add(grid);
            var reset = Ui.Button("Standardfarve", () => { s.LessonColors.Remove(e.BaseTitle); Save(); pop.IsOpen = false; Show(Page.Timer); });
            reset.Margin = new Thickness(3, 6, 3, 2);
            reset.HorizontalAlignment = HorizontalAlignment.Stretch;
            panel.Children.Add(reset);
            pop.Child = new Border
            {
                Background = Theme.Surface, BorderBrush = Theme.Line, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), Padding = new Thickness(6), Child = panel,
            };
            pop.IsOpen = true;
        };
        return b;
    }

    // MARK: Egne punkter

    private void Egne(StackPanel p)
    {
        var s = _state.Settings;
        p.Children.Add(Ui.PageTitle("Egne punkter"));
        for (int i = 0; i < s.CustomItems.Count; i++)
        {
            p.Children.Add(CustomCard(i));
            p.Children.Add(new Border { Height = 10 });
        }

        p.Children.Add(Ui.Header("Tilføj"));
        var add = new DockPanel { Margin = new Thickness(10) };
        var other = Theme.T("Andet …", 13, color: Theme.Text2);
        other.Cursor = Cursors.Hand;
        other.VerticalAlignment = VerticalAlignment.Center;
        other.MouseLeftButtonUp += (_, _) => Add("Nyt punkt", 12 * 60, 13 * 60);
        DockPanel.SetDock(other, Dock.Right);
        add.Children.Add(other);
        var quick = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (title, a, b) in new[] { ("Frokost", 12 * 60, 12 * 60 + 30), ("Lektier", 19 * 60, 20 * 60) })
        {
            var btn = Ui.Button($"+  {title}", () => Add(title, a, b), Theme.Alpha(Theme.Green, 0.16));
            btn.Margin = new Thickness(0, 0, 8, 0);
            quick.Children.Add(btn);
        }
        add.Children.Add(quick);
        p.Children.Add(Ui.Group(add));
        p.Children.Add(Ui.Caption("Punkterne står i panelet og tæller ned i ikonet på de dage, du vælger, fx \"Frokost 12:00\"."));
    }

    private void Add(string title, int start, int end)
    {
        _state.Settings.CustomItems.Add(new CustomItem { Title = title, Start = start, End = end });
        Save();
        Show(Page.Egne);
    }

    private static string Clock(int minutes) => $"{minutes / 60:00}.{minutes % 60:00}";

    private FrameworkElement CustomCard(int index)
    {
        var s = _state.Settings;
        var item = s.CustomItems[index];
        void Put(CustomItem changed) { s.CustomItems[index] = changed; item = changed; Save(); }

        var top = new DockPanel();
        var trash = new Button
        {
            Content = Theme.Icon("", 14, Theme.Text2), Cursor = Cursors.Hand, ToolTip = "Slet",
            Template = Ui.Flat(Brushes.Transparent, Theme.SurfaceHover, 6, new Thickness(6)), Margin = new Thickness(8, 0, 0, 0),
        };
        trash.Click += (_, _) => { s.CustomItems.RemoveAt(index); Save(); Show(Page.Egne); };
        DockPanel.SetDock(trash, Dock.Right);
        top.Children.Add(trash);
        var times = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        times.Children.Add(Ui.Stepper(() => Clock(item.Start), d => Put(item with { Start = Math.Clamp(item.Start + d * 15, 0, 24 * 60 - 15), End = Math.Max(item.End, item.Start + d * 15 + 15) })));
        var til = Theme.T("til", 13, color: Theme.Text2);
        til.VerticalAlignment = VerticalAlignment.Center;
        til.Margin = new Thickness(8, 0, 8, 0);
        times.Children.Add(til);
        times.Children.Add(Ui.Stepper(() => Clock(item.End), d => Put(item with { End = Math.Clamp(item.End + d * 15, item.Start + 15, 24 * 60) })));
        DockPanel.SetDock(times, Dock.Right);
        top.Children.Add(times);
        var title = Ui.Field(item.Title, "Navn", v => { if (v.Trim().Length > 0) Put(item with { Title = v.Trim() }); }, 14, plain: true, weight: FontWeights.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(title);

        var days = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        string[] letters = ["M", "T", "O", "T", "F", "L", "S"];
        for (int d = 1; d <= 7; d++)
        {
            int day = d;
            bool on = item.Days.Contains(day);
            var chip = new Button
            {
                Width = 28, Height = 28, Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand,
                Template = Ui.Flat(on ? Theme.Green : Theme.Surface2, on ? Theme.Alpha(Theme.Green, 0.85) : Theme.Hex("#363740"), 14, new Thickness(0)),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Content = Theme.T(letters[d - 1], 12, FontWeights.SemiBold, on ? Theme.Hex("#0C2A1C") : Theme.Text2),
            };
            chip.Click += (_, _) =>
            {
                var set = new HashSet<int>(item.Days);
                if (!set.Remove(day)) set.Add(day);
                Put(item with { Days = set });
                Show(Page.Egne);
            };
            days.Children.Add(chip);
        }

        var p = new StackPanel();
        p.Children.Add(top);
        p.Children.Add(days);
        return new Border { Background = Theme.Surface, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 10, 12), Child = p };
    }

    // MARK: Venner

    private string _friendNote = "";
    /// <summary>Only for --shot: text already in the search field.</summary>
    internal static string? InitialSearch;

    private void Venner(StackPanel p)
    {
        var s = _state.Settings;
        p.Children.Add(Ui.PageTitle("Venner"));
        if (_state.Friends.Count > 0)
        {
            var rows = new List<FrameworkElement>();
            foreach (var f in _state.Friends.ToList())
            {
                var trash = new Button
                {
                    Content = Theme.Icon("", 14, Theme.Red), Cursor = Cursors.Hand, ToolTip = $"Fjern {f.FirstName}",
                    Template = Ui.Flat(Brushes.Transparent, Theme.SurfaceHover, 6, new Thickness(6)),
                };
                trash.Click += (_, _) => { _state.RemoveFriend(f); _friendNote = ""; Show(Page.Venner); };
                rows.Add(PersonRow(f.Image, f.Name, "Uden login, skema fra lokaleoversigten", 32, trash));
            }
            rows.Add(Ui.SwitchRow(_state, "Vis hvornår I har fri samtidig", s.FriendsFreeTogether, v => s.FriendsFreeTogether = v));
            p.Children.Add(Ui.Group([.. rows]));
        }

        p.Children.Add(Ui.Header("Tilføj ven fra Viggo"));
        var hits = new StackPanel();
        var field = Ui.Field(InitialSearch ?? "", "Søg efter navn", q => ShowHits(hits, q));
        if (InitialSearch is { } q0) ShowHits(hits, q0);
        InitialSearch = null;
        field.Margin = new Thickness(10, 10, 10, 10);
        var box = new StackPanel();
        box.Children.Add(field);
        box.Children.Add(hits);
        p.Children.Add(Ui.Group(box));
        if (_friendNote.Length > 0)
        {
            var note = Ui.Caption(_friendNote);
            note.Foreground = Theme.Green;
            p.Children.Add(note);
        }
        p.Children.Add(Ui.Caption("Uden login. Viggo+ finder vennens timer og lokaler i Viggos lokaleoversigt, ud fra holdene vennen går på. Lektier kræver at vennen logger ind."));

        if (_state.Directory.Members.Count == 0)
        {
            hits.Children.Add(Waiting("Henter Viggos adressebog …"));
            _ = LoadDirectory(hits, field);
        }
        Dispatcher.BeginInvoke(() => Ui.Box(field).Focus(), System.Windows.Threading.DispatcherPriority.Input);
    }

    private async Task LoadDirectory(StackPanel hits, Grid field)
    {
        await _state.SyncFriends(directory: true);
        if (_page != Page.Venner) return;
        if (_state.Directory.Members.Count == 0)
        {
            hits.Children.Clear();
            hits.Children.Add(Waiting(_state.NeedsLogin ? "Log ind for at søge i adressebogen" : "Kunne ikke hente adressebogen"));
        }
        else ShowHits(hits, Ui.Box(field).Text);
    }

    private static FrameworkElement Waiting(string text)
    {
        var t = Theme.T(text, 12, color: Theme.Text2);
        t.Margin = new Thickness(10, 0, 10, 10);
        return t;
    }

    private void ShowHits(StackPanel hits, string q)
    {
        if (_state.Directory.Members.Count == 0) return;
        hits.Children.Clear();
        var me = _state.Profile?.Id;
        foreach (var m in _state.Directory.SearchStudents(q, 7).Where(m => m.Id != me).Take(6))
        {
            hits.Children.Add(new Border { Height = 1, Background = Theme.Line, Margin = new Thickness(10, 0, 10, 0) });
            UIElement right;
            if (_state.Friends.Any(f => f.ViggoId == m.Id)) right = Theme.Icon("", 14, Theme.Green);
            else
            {
                var add = Ui.Button("Tilføj", () =>
                {
                    _friendNote = _state.AddFriend(m);
                    Show(Page.Venner);
                }, Theme.Accent, Brushes.White);
                right = add;
            }
            hits.Children.Add(PersonRow(m.Image, m.Name, _state.Directory.Summary(m), 28, right));
        }
    }

    /// <summary>A face, a name with a grey line under it, and something on the right.</summary>
    private static FrameworkElement PersonRow(string? image, string name, string sub, double size, UIElement right)
    {
        var d = new DockPanel { Margin = new Thickness(10, 7, 10, 7) };
        var face = Avatars.Make(image, name, size);
        face.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(face, Dock.Left);
        d.Children.Add(face);
        if (right is FrameworkElement r)
        {
            r.VerticalAlignment = VerticalAlignment.Center;
            r.Margin = new Thickness(10, 0, 0, 0);
        }
        DockPanel.SetDock(right, Dock.Right);
        d.Children.Add(right);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Theme.T(name, 13));
        var line = Theme.T(sub, 11.5, color: Theme.Text2);
        line.Margin = new Thickness(0, 1, 0, 0);
        text.Children.Add(line);
        d.Children.Add(text);
        return d;
    }

    // MARK: Notifikationer

    private void Notifikationer(StackPanel p)
    {
        var s = _state.Settings;
        var n = s.Notify;
        p.Children.Add(Ui.PageTitle("Notifikationer"));
        p.Children.Add(Ui.Group(Ui.SwitchRow(_state, "Notifikationer fra Viggo+", s.Notifications, v => s.Notifications = v)));

        p.Children.Add(Ui.Header("Giv besked om"));
        p.Children.Add(Ui.Group(
            Ui.SwitchRow(_state, "Flyttede eller aflyste timer og nye lokaler", n.Changes, v => n.Changes = v),
            Ui.SwitchRow(_state, "Nye lektier", n.Homework, v => n.Homework = v),
            Ui.SwitchRow(_state, "Nye beskeder", n.Messages, v => n.Messages = v),
            Ui.SwitchRow(_state, "Nye opslag på opslagstavlen", n.Bulletins, v => n.Bulletins = v),
            Ui.SwitchRow(_state, "Fødselsdage om morgenen", n.Birthdays, v => n.Birthdays = v)));

        p.Children.Add(Ui.Header("Påmindelse om aftenen"));
        p.Children.Add(Ui.Group(
            Ui.SwitchRow(_state, "Lektier til i morgen", n.HomeworkReminder, v => n.HomeworkReminder = v),
            Ui.Row("Kl.", Ui.Stepper(() => Clock(n.HomeworkReminderAt * 60), d => { n.HomeworkReminderAt = Math.Clamp(n.HomeworkReminderAt + d, 12, 23); Save(); }))));

        p.Children.Add(Ui.Header("Dagens overblik"));
        p.Children.Add(Ui.Group(
            Ui.SwitchRow(_state, "Godmorgen og godnat", n.Briefs, v => n.Briefs = v),
            Ui.Row("Godmorgen kl.", Ui.Stepper(() => Clock(n.MorningHour * 60), d => { n.MorningHour = Math.Clamp(n.MorningHour + d, 5, 11); Save(); })),
            Ui.Row("Godnat kl.", Ui.Stepper(() => Clock(n.EveningHour * 60), d => { n.EveningHour = Math.Clamp(n.EveningHour + d, 17, 23); Save(); }))));

        var test = Ui.Button("Prøv en notifikation", _testNotice);
        test.HorizontalAlignment = HorizontalAlignment.Left;
        test.Margin = new Thickness(0, 16, 0, 0);
        p.Children.Add(test);
    }
}
