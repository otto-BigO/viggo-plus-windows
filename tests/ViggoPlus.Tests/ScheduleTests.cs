using ViggoPlus.Core;
using static ViggoPlus.Tests.H;

namespace ViggoPlus.Tests;

public class ScheduleTests
{
    /// <summary>A normal Friday: class lessons with a break, Middag and værelsestjek, a linjefag, the evening.</summary>
    private static List<ViggoEvent> Friday() =>
    [
        E("104 Dansk", "08:15", "09:45"),
        E("104 Matematik", "10:05", "11:35"),
        E("104 Engelsk", "11:35", "12:10"),
        R("Middag", "12:10", "13:00"),
        R("Tjek af værelser", "13:00", "13:10"),
        E("Musik linje", "13:15", "14:45"),
        E("Musik linje", "15:00", "16:30"),
        R("Aftensmad", "18:00", "18:45"),
        R("Stilletime", "19:30", "20:30"),
        R("Tjek af rengøring", "21:00", "21:10"),
        R("Godnat", "22:15", "22:30"),
        E("Niels - 7.00 - 8.00 Morgenvagt (07:00-08:00)", "07:00", "08:00", EventKind.Duty),
        E("Ida Holm (27/11)", "00:00", "23:59", EventKind.Birthday),
    ];

    private static Schedule S(List<ViggoEvent>? ev = null, Settings? s = null, Dictionary<DateTime, MealDay>? meals = null) =>
        new(ev ?? Friday(), s ?? new Settings(), meals);

    [Fact]
    public void Lunch_takes_middag_and_what_follows_right_after()
    {
        var l = S().Lunch(At("09:00"));
        Assert.Equal(["Middag", "Tjek af værelser"], l.Select(e => e.RawName));
    }

    [Fact]
    public void Lunch_always_shows_middag_even_after_short_days()
    {
        var ev = new List<ViggoEvent> { E("104 Dansk", "08:15", "11:30"), R("Middag", "12:10", "13:00"), R("Tjek af værelser", "13:00", "13:10") };
        Assert.Equal(["Middag", "Tjek af værelser"], S(ev).Lunch(At("09:00")).Select(e => e.RawName));
    }

    [Fact]
    public void Lunch_off_in_settings_gives_nothing()
    {
        Assert.Empty(S(s: new Settings { PanelLunch = false }).Lunch(At("09:00")));
    }

    [Fact]
    public void Breaks_only_between_class_lessons_and_only_short_gaps()
    {
        var b = S().Breaks(At("09:00"));
        // Dansk 09:45 to Matematik 10:05 is a break. Engelsk to the linjefag has Middag in between, and
        // the two linjefag blocks are not class lessons.
        var only = Assert.Single(b);
        Assert.Equal(At("09:45"), only.Start);
        Assert.Equal(At("10:05"), only.End);
        Assert.Equal(EventKind.Pause, only.Kind);
    }

    [Fact]
    public void Breaks_in_the_tray_follow_their_own_setting()
    {
        Assert.Empty(S().Breaks(At("09:00"), bar: true));
        Assert.Single(S(s: new Settings { BarBreaks = true }).Breaks(At("09:00"), bar: true));
    }

    [Fact]
    public void Breaks_skip_gaps_over_30_minutes()
    {
        var ev = new List<ViggoEvent> { E("104 Dansk", "08:00", "09:00"), E("104 Tysk", "09:31", "10:00") };
        Assert.Empty(S(ev).Breaks(At("08:00")));
    }

    [Fact]
    public void Timeline_has_lessons_lunch_breaks_and_evening_but_not_duty_or_room_checks_at_night()
    {
        var t = S().Timeline(At("07:30")).Select(e => e.Kind == EventKind.Pause ? "Pause" : e.RawName).ToList();
        Assert.Equal(
        [
            "104 Dansk", "Pause", "104 Matematik", "104 Engelsk", "Middag", "Tjek af værelser",
            "Musik linje", "Musik linje", "Aftensmad", "Stilletime", "Godnat",
        ], t);
    }

    [Fact]
    public void NowNext_skips_pauses_for_next()
    {
        var t = S().Timeline(At("09:30"));
        var nn = Schedule.NowNextOf(t, At("09:30"));
        Assert.Equal("104 Dansk", nn.Current?.RawName);
        Assert.Equal("104 Matematik", nn.Next?.RawName);
    }

    [Theory]
    [InlineData("07:30", "Dansk 08:15")]
    [InlineData("08:30", "Dansk → 09:45")]
    [InlineData("09:50", "Matematik 10:05")]
    [InlineData("12:30", "Middag → 13:00")]
    [InlineData("13:05", "Værelsestjek → 13:10")]
    [InlineData("16:00", "Musik linje → 16:30")]
    [InlineData("17:00", "Aftensmad 18:00")]
    [InlineData("18:10", "Aftensmad → 18:45")]
    [InlineData("19:00", "Stilletime 19:30")]
    [InlineData("22:20", "Godnat → 22:30")]
    [InlineData("23:00", "")]
    public void BarText_matches_the_mac_menubar(string at, string expected)
    {
        Assert.Equal(expected, S().BarText(At(at)));
    }

    [Fact]
    public void BarText_shows_pause_when_turned_on()
    {
        Assert.Equal("Pause → 10:05", S(s: new Settings { BarBreaks = true }).BarText(At("09:50")));
    }

    [Fact]
    public void Badge_counts_minutes_left_or_to_start()
    {
        var s = S();
        Assert.Equal(new TrayBadge(35, true), s.Badge(At("09:10")));
        Assert.Equal(new TrayBadge(15, false), s.Badge(At("08:00")));
        Assert.Equal(new TrayBadge(null, false), s.Badge(At("06:00")));
        // 30 seconds into a minute still shows the whole minute.
        Assert.Equal(new TrayBadge(35, true), s.Badge(At("09:10:30")));
    }

    [Fact]
    public void Food_goes_on_middag_and_aftensmad()
    {
        var meals = new Dictionary<DateTime, MealDay> { [new DateTime(2026, 11, 27)] = new("Lasagne", "Kold buffet") };
        var t = S(meals: meals).Timeline(At("07:00"));
        Assert.Equal("Lasagne", t.Single(e => e.RawName == "Middag").Notes);
        Assert.Equal("Kold buffet", t.Single(e => e.RawName == "Aftensmad").Notes);
    }

    [Fact]
    public void Own_names_replace_viggos()
    {
        ViggoEvent.OwnNames = new Dictionary<string, string> { ["Musik linje"] = "Musik" };
        try { Assert.Equal("Musik → 16:30", S().BarText(At("16:00"))); }
        finally { ViggoEvent.OwnNames = new Dictionary<string, string>(); }
    }

    [Fact]
    public void Custom_items_show_on_their_weekdays()
    {
        var s = new Settings { CustomItems = [new CustomItem { Title = "Træning", Start = 17 * 60, End = 18 * 60, Days = [5] }] };
        Assert.Contains(S(s: s).Timeline(At("07:00")), e => e.RawName == "Træning" && e.Kind == EventKind.Custom);
        Assert.DoesNotContain(S(s: s).Timeline(At("07:00", new DateTime(2026, 11, 26))), e => e.RawName == "Træning");
    }

    [Fact]
    public void Birthdays_and_tomorrow()
    {
        var s = S();
        Assert.Equal(["Ida Holm"], s.Birthdays(At("08:00")));
        var ev = Friday().Append(E("104 Tysk", "09:00", "10:00", day: new DateTime(2026, 11, 28))).ToList();
        var tf = S(ev).TomorrowFirst(At("20:00"));
        Assert.Equal("104 Tysk", tf?.First.RawName);
        Assert.Equal(1, tf?.Count);
    }

    [Fact]
    public void Next_day_skips_an_empty_weekend()
    {
        var monday = new DateTime(2026, 11, 30);
        var ev = Friday().Append(E("Fællessang", "08:00", "08:30", day: monday)).ToList();
        var n = S(ev).NextDayFirst(At("21:00"));
        Assert.Equal("Mandag", n?.Label);
        Assert.Equal("Fællessang", n?.First.RawName);
        var sat = Friday().Append(E("104 Tysk", "09:00", "10:00", day: new DateTime(2026, 11, 28))).ToList();
        Assert.Equal("I morgen", S(sat).NextDayFirst(At("21:00"))?.Label);
        Assert.Null(S().NextDayFirst(At("21:00")));
    }

    [Fact]
    public void Friend_status()
    {
        var s = S();
        Assert.Equal(("Dansk til 09:45", false), s.FriendStatus(At("09:00")));
        Assert.Equal(("Fri til 10:05", true), s.FriendStatus(At("09:50")));
        Assert.Equal(("Fri", true), s.FriendStatus(At("17:00")));
    }

    [Fact]
    public void School_day_leaves_out_evening_events()
    {
        var ev = Friday().Append(E("Koncert", "19:00", "21:00", EventKind.Event)).ToList();
        var sd = Schedule.SchoolDay(new Schedule(ev, new Settings()).OnDay(At("08:00")));
        Assert.DoesNotContain(sd, e => e.RawName == "Koncert");
        Assert.Equal(16.5, sd.Max(e => e.End).TimeOfDay.TotalHours);
    }
}
