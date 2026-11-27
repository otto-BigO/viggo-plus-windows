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

    /// <summary>Birthdays Viggo shows that day, always, whatever the setting.</summary>
    public List<string> Birthdays(DateTime day) =>
        OnDay(day).Where(e => e.Kind == EventKind.Birthday).Select(e => e.BirthdayName).Distinct().ToList();
}

/// <summary>The number in the tray icon. <see cref="Running"/>: counting down the item going on.</summary>
public sealed record TrayBadge(int? Minutes, bool Running);
