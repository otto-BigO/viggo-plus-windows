using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ViggoPlus.Windows;

/// <summary>A small settings window for the MVP: the switches that change what you see, start at login, log out.</summary>
internal sealed class SettingsWindow : Window
{
    private readonly AppState _state;

    public SettingsWindow(AppState state, Action logout)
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

        var info = Theme.T($"Viggo+ {typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3)} · ikke tilknyttet Viggo/KOMiT", 11, color: Theme.Text3, wrap: true);
        info.Margin = new Thickness(0, 18, 0, 0);
        p.Children.Add(info);
        Content = p;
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
