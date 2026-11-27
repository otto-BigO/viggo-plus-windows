using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ViggoPlus.Windows;

/// <summary>A small settings window for the MVP: the switches that change what you see, start at login, log out.</summary>
internal sealed class SettingsWindow : Window
{
    private readonly AppState _state;

    public SettingsWindow(AppState state, Action logout, Action testNotice)
    {
        _state = state;
        Title = "Viggo+ · Indstillinger";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Theme.Bg;
        Icon = TrayIcons.AppIconImage();

        var s = state.Settings;
        var p = new StackPanel { Margin = new Thickness(20) };
        p.Children.Add(Theme.T("Konto", 11, FontWeights.SemiBold, Theme.Text3));
        p.Children.Add(Theme.T(state.Profile is { } pr ? $"Logget ind som {pr.Name}" : "Ikke logget ind", 13, wrap: true));
        var school = Theme.T(s.SchoolUrl, 11, color: Theme.Text2);
        school.Margin = new Thickness(0, 2, 0, 0);
        p.Children.Add(school);
        var out_ = new Button { Content = "Log ud", Margin = new Thickness(0, 8, 0, 16), Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left };
        out_.Click += (_, _) => { Close(); logout(); };
        p.Children.Add(out_);

        p.Children.Add(Theme.T("Log ind selv med SkoleIT", 11, FontWeights.SemiBold, Theme.Text3));
        p.Children.Add(Theme.T("Når Viggo logger dig ud, logger Viggo+ ind igen i baggrunden. Login gemmes krypteret, så kun din Windows-bruger kan læse det.", 12, color: Theme.Text2, wrap: true));
        var user = new TextBox { Margin = new Thickness(0, 2, 0, 6), Padding = new Thickness(6, 4, 6, 4), Background = Theme.Surface, Foreground = Theme.Text, BorderBrush = Theme.Line, CaretBrush = Theme.Text, FontSize = 13, Text = LoginStore.User ?? "", ToolTip = "Brugernavn, fx navn1234 eller navn1234@cloud.skoleit.dk" };
        var pass = new PasswordBox { Margin = new Thickness(0, 2, 0, 0), Padding = new Thickness(6, 4, 6, 4), Background = Theme.Surface, Foreground = Theme.Text, BorderBrush = Theme.Line, CaretBrush = Theme.Text, FontSize = 13, ToolTip = "Adgangskode til SkoleIT" };
        if (LoginStore.IsSet) pass.Password = "********";
        bool passTouched = false;
        pass.PasswordChanged += (_, _) => passTouched = true;
        var ul = Theme.T("Brugernavn", 11, color: Theme.Text2); ul.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(ul);
        p.Children.Add(user);
        p.Children.Add(Theme.T("Adgangskode", 11, color: Theme.Text2));
        p.Children.Add(pass);
        var result = Theme.T("", 12, color: Theme.Text2, wrap: true);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var save = new Button { Content = "Gem og log ind", Padding = new Thickness(12, 4, 12, 4) };
        var forget = new Button { Content = "Glem login", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), IsEnabled = LoginStore.IsSet };
        save.Click += async (_, _) =>
        {
            if (user.Text.Trim().Length == 0 || (!passTouched && !LoginStore.IsSet) || (passTouched && pass.Password.Length == 0))
            {
                result.Text = "Skriv brugernavn og adgangskode.";
                return;
            }
            var old = LoginStore.Get();
            LoginStore.Save(user.Text, passTouched ? pass.Password : old?.Pass ?? "");
            save.IsEnabled = false;
            result.Text = "Logger ind …";
            bool ok = await state.TryAutoLogin(force: true, fresh: true);
            result.Text = ok ? "Logget ind. Login er gemt." : $"Det virkede ikke: {state.LastAutoLoginError}";
            result.Foreground = ok ? Theme.Green : Theme.Red;
            if (!ok && old is null) LoginStore.Clear();
            else if (!ok && old is { } o) LoginStore.Save(o.User, o.Pass);
            forget.IsEnabled = LoginStore.IsSet;
            save.IsEnabled = true;
        };
        forget.Click += (_, _) => { LoginStore.Clear(); user.Text = ""; pass.Password = ""; passTouched = false; forget.IsEnabled = false; result.Text = "Login er glemt."; result.Foreground = Theme.Text2; };
        buttons.Children.Add(save);
        buttons.Children.Add(forget);
        p.Children.Add(buttons);
        p.Children.Add(result);
        p.Children.Add(Check("Log ind selv når sessionen udløber", s.AutoLogin, v => s.AutoLogin = v));
        p.Children.Add(Gap());

        p.Children.Add(Theme.T("Generelt", 11, FontWeights.SemiBold, Theme.Text3));
        p.Children.Add(Check("Start Viggo+ når du logger på Windows", AutoStart.IsOn, v => { s.StartAtLogin = v; AutoStart.Set(v); }));
        p.Children.Add(Check("Alt+V åbner panelet (efter genstart)", s.Hotkey, v => s.Hotkey = v));

        p.Children.Add(Gap());
        p.Children.Add(Theme.T("Panel", 11, FontWeights.SemiBold, Theme.Text3));
        p.Children.Add(Check("Middag og værelsestjek mellem timerne", s.PanelLunch, v => s.PanelLunch = v));
        p.Children.Add(Check("Pauser mellem klassens timer", s.PanelBreaks, v => s.PanelBreaks = v));
        p.Children.Add(Check("Dagens mad på Middag og Aftensmad", s.PanelMeals, v => s.PanelMeals = v));
        p.Children.Add(Check("Skjul det der er overstået", s.PanelHidePast, v => s.PanelHidePast = v));
        p.Children.Add(Check("I morgen", s.PanelTomorrow, v => s.PanelTomorrow = v));
        p.Children.Add(Check("Lektier", s.PanelHomework, v => s.PanelHomework = v));

        p.Children.Add(Gap());
        p.Children.Add(Theme.T("Ikonet", 11, FontWeights.SemiBold, Theme.Text3));
        p.Children.Add(Check("Vis pauser i ikonet", s.BarBreaks, v => s.BarBreaks = v));
        p.Children.Add(Check("Vis aftenens punkter efter skole (Aftensmad, Stilletime, Godnat …)", s.BarRoutine, v => s.BarRoutine = v));

        p.Children.Add(Gap());
        p.Children.Add(Theme.T("Notifikationer", 11, FontWeights.SemiBold, Theme.Text3));
        var n = s.Notify;
        p.Children.Add(Check("Notifikationer fra Viggo+", s.Notifications, v => s.Notifications = v));
        p.Children.Add(Check("Flyttede og aflyste timer, nyt lokale, nye begivenheder", n.Changes, v => n.Changes = v));
        p.Children.Add(Check("Nye lektier", n.Homework, v => n.Homework = v));
        p.Children.Add(Check("Nye beskeder", n.Messages, v => n.Messages = v));
        p.Children.Add(Check("Nye opslag", n.Bulletins, v => n.Bulletins = v));
        p.Children.Add(Check("Fødselsdage om morgenen", n.Birthdays, v => n.Birthdays = v));
        p.Children.Add(Check($"Lektier til i morgen (kl. {n.HomeworkReminderAt})", n.HomeworkReminder, v => n.HomeworkReminder = v));
        p.Children.Add(Check($"Godmorgen og godnat med dagens overblik (kl. {n.MorningHour} og {n.EveningHour})", n.Briefs, v => n.Briefs = v));
        var test = new Button { Content = "Prøv en notifikation", Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(12, 4, 12, 4), HorizontalAlignment = HorizontalAlignment.Left };
        test.Click += (_, _) => testNotice();
        p.Children.Add(test);

        var info = Theme.T($"Viggo+ {typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3)} · ikke tilknyttet Viggo/KOMiT", 11, color: Theme.Text3, wrap: true);
        info.Margin = new Thickness(0, 18, 0, 0);
        p.Children.Add(info);
        Content = new ScrollViewer { Content = p, Background = Theme.Bg, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Min(860, SystemParameters.WorkArea.Height - 80) };
    }

    private static FrameworkElement Gap() => new Border { Height = 12 };

    private CheckBox Check(string text, bool value, Action<bool> set)
    {
        var c = new CheckBox
        {
            Content = Theme.T(text, 13, wrap: true),
            IsChecked = value,
            Margin = new Thickness(0, 6, 0, 0),
            Foreground = Theme.Text,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        c.Checked += (_, _) => { set(true); _state.SaveSettings(); };
        c.Unchecked += (_, _) => { set(false); _state.SaveSettings(); };
        return c;
    }
}
