namespace ViggoPlus.Core;

/// <summary>What the Nu card shows: the item going on, and the next one (pauses skipped).</summary>
public sealed record NowNext(ViggoEvent? Current, ViggoEvent? Next);

/// <summary>The day rules from the Mac app's AppState: timeline, Middag between lessons, pauses,
/// evening routines, the tray text. Pure: give it the events, settings and the time.</summary>
public sealed class Schedule(IReadOnlyList<ViggoEvent> events, Settings settings, IReadOnlyDictionary<DateTime, MealDay>? meals = null)
{
    private readonly ILookup<DateTime, ViggoEvent> _byDay = events.ToLookup(e => e.Start.Date);
    private readonly IReadOnlyDictionary<DateTime, MealDay> _meals = meals ?? new Dictionary<DateTime, MealDay>();

    public IReadOnlyList<ViggoEvent> Events => events;
    public Settings Settings => settings;

    /// <summary>What starts on that day.</summary>
    public IEnumerable<ViggoEvent> OnDay(DateTime d) => _byDay[d.Date];

    public bool Visible(ViggoEvent e) => e.Kind switch
    {
        EventKind.Duty => false,
        EventKind.Birthday => settings.ShowBirthdays,
        EventKind.Routine => settings.IncludedRoutines.Contains(e.Title),
        _ => true,
    };

    private static bool IsSchool(ViggoEvent e) => e.Kind is EventKind.Lesson or EventKind.Event;

    public List<ViggoEvent> Items(DateTime day) =>
        OnDay(day).Where(e => Visible(e) && e.Kind != EventKind.Birthday).OrderBy(e => e.Start).ToList();

    /// <summary>Distinct everyday items found in the schedule (morgenmad, rengøring …).</summary>
    public List<string> RoutineTitles() =>
        events.Where(e => e.Kind == EventKind.Routine).Select(e => e.Title).Distinct().Order(StringComparer.Create(Dk.Culture, false)).ToList();

    public static readonly string[] EveningDefaults = ["aftensmad", "stilletime", "fællessamling", "område", "værelse", "godnat"];

    /// <summary>Whether an everyday item is shown after school (in the tray and the timeline).</summary>
    public bool InBar(string title)
    {
        if (settings.BarItems is { } picked) return picked.Contains(title);
        var l = title.ToLowerInvariant();
        return EveningDefaults.Any(l.Contains) && !l.StartsWith("tjek") && !l.Contains("hovedrengøring");
    }

    /// <summary>Everyday items left today, shown once lessons are over.</summary>
    public List<ViggoEvent> AfterSchool(DateTime now)
    {
        if (!settings.BarRoutine) return [];
        var todays = OnDay(now).ToList();
        var school = todays.Where(IsSchool).ToList();
        if (school.Count > 0 && school.Max(e => e.End) > now) return [];
        return todays.Where(e => e.Kind == EventKind.Routine && e.End > now && InBar(e.Title)).OrderBy(e => e.Start).ToList();
    }

    /// <summary>Puts the day's food from the meal plan on Middag and Aftensmad, as the event's notes.</summary>
    public ViggoEvent WithFood(ViggoEvent e)
    {
        if (!settings.PanelMeals || e.Kind != EventKind.Routine || e.Notes.Length > 0 || !_meals.TryGetValue(e.Start.Date, out var day)) return e;
        var t = e.Title.ToLowerInvariant();
        if (t.StartsWith("middag")) return e with { Notes = day.Lunch };
        if (t.StartsWith("aftensmad") && day.Dinner is { } d) return e with { Notes = d };
        return e;
    }

    /// <summary>Everyday items that fall inside the school day, shown between the lessons like on Viggo:
    /// Middag, Tjek af værelser, Hovedrengøring af værelser, Formiddagspause. Middag always shows.</summary>
    public List<ViggoEvent> Lunch(DateTime day)
    {
        if (!settings.PanelLunch) return [];
        var todays = OnDay(day).ToList();
        var school = todays.Where(IsSchool).ToList();
        var routines = todays.Where(e => e.Kind == EventKind.Routine).ToList();
        DateTime first = school.Count > 0 ? school.Min(e => e.Start) : DateTime.MaxValue;
        DateTime last = school.Count > 0 ? school.Max(e => e.End) : DateTime.MinValue;
        var picked = routines.Where(e => e.Title.ToLowerInvariant().StartsWith("middag") || (e.Start >= first && e.Start < last)).ToList();
        // Also what follows right after (Tjek af værelser after Middag), even when the lessons are over.
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (var r in routines)
            {
                if (picked.Any(p => p.Id == r.Id)) continue;
                bool follows = picked.Any(p => r.Start >= p.End && (r.Start - p.End).TotalMinutes <= 5);
                bool inReach = school.Count == 0 || r.Start < last.AddHours(2);
                if (follows && inReach) { picked.Add(r); grew = true; }
            }
        }
        return picked.OrderBy(e => e.Start).Select(WithFood).ToList();
    }

    /// <summary>Breaks between class lessons ("104 Tysk", "104 Dansk"), not between electives or line
    /// subjects. A gap of up to 30 minutes with nothing else in it counts as a break.</summary>
    public List<ViggoEvent> Breaks(DateTime day, bool bar = false)
    {
        if (!(bar ? settings.BarBreaks : settings.PanelBreaks)) return [];
        var todays = OnDay(day).Where(e => e.Kind is not (EventKind.Duty or EventKind.Birthday)).ToList();
        var classes = todays.Where(e => e.Kind == EventKind.Lesson && e.RawName.FirstMatch("^\\d+\\s") is not null)
            .OrderBy(e => e.Start).ToList();
        var output = new List<ViggoEvent>();
        for (int i = 0; i + 1 < classes.Count; i++)
        {
            var a = classes[i];
            var b = classes[i + 1];
            var gap = (b.Start - a.End).TotalMinutes;
            if (gap <= 0 || gap > 30) continue;
            if (todays.Any(e => e.Start < b.Start && e.End > a.End && e.Id != a.Id && e.Id != b.Id)) continue;
            output.Add(new ViggoEvent
            {
                Id = -(int)(new DateTimeOffset(a.End, TimeSpan.Zero).ToUnixTimeSeconds() / 60),
                RawName = "Pause", Start = a.End, End = b.Start, Kind = EventKind.Pause,
            });
        }
        return output;
    }

    /// <summary>Your own items (Egne punkter) on the given day.</summary>
    public List<ViggoEvent> Custom(DateTime day) =>
        settings.CustomItems.Select((c, i) => c.On(day, i)).OfType<ViggoEvent>().ToList();

    /// <summary>Today's lessons and events plus Middag, pauses, your own items and the everyday items
    /// after school, as one list. <paramref name="friend"/> shows everything (their own choices are unknown).</summary>
    public List<ViggoEvent> Timeline(DateTime now, bool friend = false)
    {
        var all = OnDay(now).ToList();
        var school = all.Where(e => IsSchool(e) && (friend || Visible(e))).ToList();
        var lastEnd = school.Count > 0 ? school.Max(e => e.End) : now.Date;
        var evening = all.Where(e => e.Kind == EventKind.Routine && e.Start >= lastEnd && InBar(e.Title)).ToList();
        var meal = Lunch(now).Where(e => !evening.Any(v => v.Id == e.Id));
        var own = friend ? [] : Custom(now);
        return school.Concat(evening.Select(WithFood)).Concat(meal).Concat(Breaks(now)).Concat(own)
            .OrderBy(e => e.Start).ToList();
    }

    public static NowNext NowNextOf(IReadOnlyList<ViggoEvent> timeline, DateTime now) => new(
        timeline.FirstOrDefault(e => e.Start <= now && e.End > now),
        timeline.FirstOrDefault(e => e.Start > now && e.Kind != EventKind.Pause));

    /// <summary>The school part of a day: the lessons, and events that begin before the last lesson ends.
    /// A day with no lessons counts its events as the school day.</summary>
    public static List<ViggoEvent> SchoolDay(IEnumerable<ViggoEvent> items)
    {
        var list = items.ToList();
        var lessons = list.Where(e => e.Kind == EventKind.Lesson).ToList();
        if (lessons.Count == 0) return list.Where(e => e.Kind == EventKind.Event).ToList();
        var last = lessons.Max(e => e.End);
        return list.Where(e => e.Kind == EventKind.Lesson || (e.Kind == EventKind.Event && e.Start < last)).ToList();
    }

    /// <summary>The first item tomorrow and how many there are.</summary>
    public (ViggoEvent First, int Count)? TomorrowFirst(DateTime now)
    {
        var t = Items(now.Date.AddDays(1));
        return t.Count > 0 ? (t[0], t.Count) : null;
    }

    /// <summary>The next day with something on it (up to a week ahead): its first item, how many, and
    /// "I morgen" or the weekday ("Mandag"), so a free weekend still says when school starts again.</summary>
    public (string Label, ViggoEvent First, int Count)? NextDayFirst(DateTime now)
    {
        for (int i = 1; i <= 7; i++)
        {
            var day = now.Date.AddDays(i);
            var t = Items(day);
            if (t.Count > 0) return (i == 1 ? "I morgen" : day.ToString("dddd", Dk.Culture).CapFirst(), t[0], t.Count);
        }
        return null;
    }

    /// <summary>The Mac menubar text: "Dansk → 14:15" during, "Dansk 13:15" before. Here the tray tooltip.</summary>
    public string BarText(DateTime now)
    {
        var (cur, next) = BarItem(now);
        if (cur is not null) return $"{cur.BarTitle} → {Dk.Hm(cur.End)}";
        if (next is not null) return $"{next.BarTitle} {Dk.Hm(next.Start)}";
        return "";
    }

    /// <summary>The item the tray follows: the one going on, or else the next one today.</summary>
    public (ViggoEvent? Current, ViggoEvent? Next) BarItem(DateTime now)
    {
        var today = Items(now).Where(IsSchool).Concat(Lunch(now)).Concat(Breaks(now, bar: true)).Concat(Custom(now))
            .OrderBy(e => e.Start).ToList();
        if (today.FirstOrDefault(e => e.Start <= now && e.End > now) is { } c) return (c, null);
        if (today.FirstOrDefault(e => e.Start > now) is { } n) return (null, n);
        var evening = AfterSchool(now);
        if (evening.FirstOrDefault(e => e.Start <= now) is { } ec) return (ec, null);
        if (evening.FirstOrDefault() is { } en) return (null, en);
        return (null, null);
    }

    /// <summary>What the tray icon draws: minutes left during an item, minutes to start when the next
    /// one is within the hour, otherwise nothing (the plain V).</summary>
    public TrayBadge Badge(DateTime now)
    {
        var (cur, next) = BarItem(now);
        if (cur is not null) return new TrayBadge(MinutesUntil(now, cur.End), Running: true);
        if (next is not null && (next.Start - now).TotalMinutes <= 60) return new TrayBadge(MinutesUntil(now, next.Start), Running: false);
        return new TrayBadge(null, false);
    }

    /// <summary>Whole minutes, rounded up, like the Nu card ("35 min tilbage").</summary>
    public static int MinutesUntil(DateTime now, DateTime t) => Math.Max(0, (int)((t - now).TotalSeconds / 60.0 + 0.99));

    /// <summary>What a friend is doing now, and whether they are free.</summary>
    public (string Text, bool Free) FriendStatus(DateTime now)
    {
        var today = OnDay(now).Where(IsSchool).OrderBy(e => e.Start).ToList();
        if (today.FirstOrDefault(e => e.Start <= now && e.End > now) is { } c) return ($"{c.ShortTitle} til {Dk.Hm(c.End)}", false);
        if (today.FirstOrDefault(e => e.Start > now) is { } n) return ($"Fri til {Dk.Hm(n.Start)}", true);
        return ("Fri", true);
    }

    /// <summary>One day in the week grid: lessons and events, Middag, pauses, (for you) your own items, and
    /// every everyday item (evening too, like Viggo's own schedule). The Mac's weekItems(wholeDay: true).</summary>
    public List<ViggoEvent> WeekItems(DateTime day, bool friend = false)
    {
        var all = OnDay(day).ToList();
        var school = all.Where(e => IsSchool(e) && (friend || Visible(e)));
        var extra = Lunch(day).Concat(Breaks(day)).Concat(friend ? [] : Custom(day)).ToList();
        var have = extra.Select(e => e.Id).ToHashSet();
        extra.AddRange(all.Where(e => e.Kind == EventKind.Routine && !have.Contains(e.Id)));
        return school.Concat(extra.Select(WithFood)).OrderBy(e => e.Start).ToList();
    }

    /// <summary>The teachers on evening duty that day ("guard" in Viggo), for the week grid's day header.</summary>
    public List<ViggoEvent> Duties(DateTime day) => OnDay(day).Where(e => e.Kind == EventKind.Duty).OrderBy(e => e.Start).ToList();

    /// <summary>The hours the week grid shows: at least 08 to 16, more when something starts earlier or ends later.</summary>
    public static (int First, int Last) GridHours(IEnumerable<ViggoEvent> items)
    {
        var list = items.ToList();
        int first = list.Count == 0 ? 8 : list.Min(e => e.Start.Hour);
        int last = list.Count == 0 ? 16 : list.Max(e => e.End.Date != e.Start.Date ? 24 : e.End.Hour + (e.End.Minute > 0 ? 1 : 0));
        return (Math.Min(first, 8), Math.Max(Math.Min(last, 24), 16));
    }

    /// <summary>Side by side lanes for items that overlap: each item's lane and how many lanes its cluster has.</summary>
    public static List<(ViggoEvent E, int Lane, int Lanes)> Lanes(IEnumerable<ViggoEvent> items)
    {
        var sorted = items.OrderBy(e => e.Start).ThenByDescending(e => e.End).ToList();
        var output = new List<(ViggoEvent, int, int)>();
        var cluster = new List<(ViggoEvent, int)>();
        var laneEnds = new List<DateTime>();
        var clusterEnd = DateTime.MinValue;
        void Flush()
        {
            int n = Math.Max(1, laneEnds.Count);
            output.AddRange(cluster.Select(c => (c.Item1, c.Item2, n)));
            cluster.Clear();
            laneEnds.Clear();
        }
        foreach (var e in sorted)
        {
            if (e.Start >= clusterEnd) { Flush(); clusterEnd = DateTime.MinValue; }
            int free = laneEnds.FindIndex(t => t <= e.Start);
            if (free >= 0) { laneEnds[free] = e.End; cluster.Add((e, free)); }
            else { laneEnds.Add(e.End); cluster.Add((e, laneEnds.Count - 1)); }
            if (e.End > clusterEnd) clusterEnd = e.End;
        }
        Flush();
        return output;
    }

    /// <summary>Gaps today (from now, 08:00 to 18:00, at least 15 minutes) where you and every one of the
    /// friends are free at once: no lesson or event. Your hidden lessons do not count.</summary>
    public List<(DateTime From, DateTime To)> FreeTogether(IEnumerable<IEnumerable<ViggoEvent>> friends, DateTime now)
    {
        var dayStart = now.Date.AddHours(8);
        var dayEnd = now.Date.AddHours(18);
        var from = now > dayStart ? now : dayStart;
        if (from >= dayEnd) return [];
        IEnumerable<(DateTime, DateTime)> Busy(IEnumerable<ViggoEvent> list, bool mine) =>
            list.Where(e => IsSchool(e) && (!mine || Visible(e)) && e.Start.Date == now.Date && e.End > from && e.Start < dayEnd)
                .Select(e => (e.Start > from ? e.Start : from, e.End < dayEnd ? e.End : dayEnd));
        var all = Busy(events, true).Concat(friends.SelectMany(f => Busy(f, false))).OrderBy(b => b.Item1).ToList();
        var gaps = new List<(DateTime, DateTime)>();
        var cursor = from;
        foreach (var (s, e) in all)
        {
            if (s > cursor && (s - cursor).TotalMinutes >= 15) gaps.Add((cursor, s));
            if (e > cursor) cursor = e;
        }
        if ((dayEnd - cursor).TotalMinutes >= 15) gaps.Add((cursor, dayEnd));
        return gaps;
    }

    /// <summary>"10:35-10:55 · 15:00-18:00", with joined dashes so a time never breaks over two lines.</summary>
    public static string GapText(IEnumerable<(DateTime From, DateTime To)> gaps) =>
        string.Join(" · ", gaps.Select(g => $"{Dk.Hm(g.From)}\u2060\u2013\u2060{Dk.Hm(g.To)}"));

    /// <summary>Birthdays Viggo shows that day, always, whatever the setting.</summary>
    public List<string> Birthdays(DateTime day) =>
        OnDay(day).Where(e => e.Kind == EventKind.Birthday).Select(e => e.BirthdayName).Distinct().ToList();
}

/// <summary>The number in the tray icon. <see cref="Running"/>: counting down the item going on.</summary>
public sealed record TrayBadge(int? Minutes, bool Running);
