using System.Text.Json;

namespace ViggoPlus.Core;

/// <summary>A notification to show. <see cref="Url"/> opens when it is clicked.</summary>
public sealed record Notice(string Title, string Body, string? Url = null);

/// <summary>What was seen at the last sync, so the next one knows what is new. Saved between runs.</summary>
public sealed class Snapshot
{
    public sealed record EventSnap(string Title, DateTime Start, DateTime End, string Room);

    public bool Initialized { get; set; }
    public Dictionary<string, EventSnap> Events { get; set; } = [];
    public HashSet<int> HomeworkIds { get; set; } = [];
    public HashSet<int> MessageIds { get; set; } = [];
    public HashSet<string> BulletinIds { get; set; } = [];
    /// <summary>"yyyy-MM-dd" of the last time each daily notice went out.</summary>
    public string LastBirthdayDay { get; set; } = "";
    public string LastHomeworkReminder { get; set; } = "";
    public string LastMorningBrief { get; set; } = "";
    public string LastEveningBrief { get; set; } = "";

    public static Snapshot Load(string path)
    {
        try
        {
            if (File.Exists(path)) return JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException) { }
        return new();
    }

    public void Save(string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this));
        File.Move(tmp, path, overwrite: true);
    }
}

/// <summary>Notification switches, defaults as in the Mac app.</summary>
public sealed class NoticeSettings
{
    public bool Changes { get; set; } = true;
    public bool Homework { get; set; } = true;
    public bool Messages { get; set; } = true;
    public bool Bulletins { get; set; } = true;
    public bool Birthdays { get; set; } = true;
    public bool HomeworkReminder { get; set; } = true;
    public int HomeworkReminderAt { get; set; } = 19;
    public bool Briefs { get; set; } = true;
    public int MorningHour { get; set; } = 7;
    public int EveningHour { get; set; } = 20;
}

/// <summary>Finds what changed since the last sync: moved, cancelled and new lessons and events, room
/// changes, new homework, messages and posts. Ported from the Mac app's detectChanges.</summary>
public static class Notices
{
    /// <summary>"i dag 09:40", "i morgen 08:15", "man. 30. nov. 10:05".</summary>
    public static string When(DateTime d, DateTime now) =>
        d.Date == now.Date ? $"i dag {Dk.Hm(d)}"
        : d.Date == now.Date.AddDays(1) ? $"i morgen {Dk.Hm(d)}"
        : $"{Dk.Day(d)} {Dk.Hm(d)}";

    public static List<Notice> Changes(Snapshot snap, Schedule schedule, IReadOnlyList<Homework> homework,
        IReadOnlyList<ViggoMessage> messages, IReadOnlyList<Bulletin>? bulletins, NoticeSettings ns, string baseUrl, DateTime now)
    {
        var horizon = now.AddDays(7);
        var relevant = schedule.Events.Where(e => e.Kind is EventKind.Lesson or EventKind.Event).ToList();
        var fresh = new Dictionary<string, Snapshot.EventSnap>();
        foreach (var e in relevant) fresh[e.Key] = new Snapshot.EventSnap(e.Title, e.Start, e.End, e.Room);

        var notes = new List<Notice>();
        if (snap.Initialized)
        {
            if (ns.Changes)
            {
                foreach (var e in relevant.Where(e => e.Start > now && e.Start < horizon && schedule.Visible(e)))
                {
                    if (snap.Events.TryGetValue(e.Key, out var o))
                    {
                        if (o.Start != e.Start || o.End != e.End)
                            notes.Add(new($"Flyttet: {e.Title}", $"{When(o.Start, now)} → {When(e.Start, now)}", e.Link(baseUrl)));
                        else if (o.Room != e.Room && e.Room.Length > 0)
                            notes.Add(new($"Nyt lokale: {e.Title}", $"{(o.Room.Length == 0 ? "?" : o.Room)} → {e.Room}, {When(e.Start, now)}", e.Link(baseUrl)));
                    }
                    else if (e.Kind == EventKind.Event)
                    {
                        notes.Add(new($"Ny begivenhed: {e.Title}", When(e.Start, now), e.Link(baseUrl)));
                    }
                }
                foreach (var (k, o) in snap.Events)
                    if (o.Start > now && o.Start < horizon && !fresh.ContainsKey(k))
                        notes.Add(new($"Aflyst: {o.Title}", When(o.Start, now)));
            }
            if (ns.Homework)
                foreach (var h in homework.Where(h => !h.Done && !snap.HomeworkIds.Contains(h.Id)))
                    notes.Add(new($"Nye lektier: {h.Title}", $"{(h.Group.Length == 0 ? "" : h.Group + " · ")}til {Dk.Day(h.Due)}", h.Link(baseUrl)));
            if (ns.Messages)
                foreach (var m in messages.Where(m => !snap.MessageIds.Contains(m.Id)))
                    notes.Add(new($"Ny besked fra {m.Sender}", m.Subject, $"{baseUrl}/Basic/Message/Inbox"));
            // Only once the boards were seen at least once, so the first sync after an update is quiet.
            if (ns.Bulletins && bulletins is not null && snap.BulletinIds.Count > 0)
                foreach (var b in bulletins.Where(b => !snap.BulletinIds.Contains(b.Key)))
                    notes.Add(new($"Nyt opslag: {b.Title}", b.Text.Short(120), baseUrl));
        }

        if (bulletins is not null) snap.BulletinIds.UnionWith(bulletins.Select(b => b.Key));
        snap.Events = fresh;
        snap.HomeworkIds.UnionWith(homework.Select(h => h.Id));
        snap.MessageIds.UnionWith(messages.Select(m => m.Id));
        snap.Initialized = true;

        if (notes.Count > 5)
            return [new($"Viggo+: {notes.Count} ændringer", string.Join("\n", notes.Take(6).Select(n => "• " + n.Title)))];
        return notes;
    }

    /// <summary>Once a day: birthdays in the morning, the homework reminder in the evening, and the
    /// morning and evening briefs. Marks each in the snapshot so it never comes twice.</summary>
    public static List<Notice> Daily(Snapshot snap, Schedule schedule, IReadOnlyList<Homework> homework, NoticeSettings ns, DateTime now)
    {
        var notes = new List<Notice>();
        string today = Dk.Ymd(now);
        int hour = now.Hour, minute = hour * 60 + now.Minute;
        if (schedule.Events.Count == 0) return notes;

        if (ns.Birthdays && hour >= ns.MorningHour && snap.LastBirthdayDay != today)
        {
            snap.LastBirthdayDay = today;
            var b = schedule.Birthdays(now);
            if (b.Count > 0) notes.Add(new("🎂 Fødselsdag i dag", string.Join(", ", b)));
        }
        if (ns.HomeworkReminder && minute >= ns.HomeworkReminderAt * 60 && snap.LastHomeworkReminder != today)
        {
            snap.LastHomeworkReminder = today;
            if (HomeworkReminder(homework, now) is { } r) notes.Add(r);
        }
        if (ns.Briefs)
        {
            if (hour >= ns.MorningHour && hour < 12 && snap.LastMorningBrief != today)
            {
                snap.LastMorningBrief = today;
                notes.Add(new("God morgen ☀️", Brief(schedule, homework, now, "I dag")));
            }
            if (hour >= ns.EveningHour && snap.LastEveningBrief != today)
            {
                snap.LastEveningBrief = today;
                notes.Add(new("I morgen 🌙", Brief(schedule, homework, now.AddDays(1), "I morgen")));
            }
        }
        return notes;
    }

    /// <summary>"Du har 2 lektier til i morgen" the evening before, or null when there are none.</summary>
    public static Notice? HomeworkReminder(IReadOnlyList<Homework> homework, DateTime evening)
    {
        var tomorrow = evening.Date.AddDays(1);
        var open = homework.Where(h => !h.Done && h.Day.Date == tomorrow).ToList();
        if (open.Count == 0) return null;
        string title = open.Count == 1 ? "Du har 1 lektie til i morgen" : $"Du har {open.Count} lektier til i morgen";
        string body = string.Join("\n", open.Take(4).Select(h => h.Group.Length == 0 ? h.Title : $"{h.Group}: {h.Title}"))
            + (open.Count > 4 ? $"\n+ {open.Count - 4} mere" : "");
        return new("📚 " + title, body);
    }

    public static string Brief(Schedule schedule, IReadOnlyList<Homework> homework, DateTime day, string prefix)
    {
        var list = schedule.Items(day).Where(e => e.Kind is EventKind.Lesson or EventKind.Event).ToList();
        var parts = new List<string>();
        if (list.Count > 0)
        {
            var f = list[0];
            parts.Add($"{prefix}: {list.Count} {(list.Count == 1 ? "punkt" : "punkter")}. Første: {f.Title} {Dk.Hm(f.Start)}{(f.Room.Length == 0 ? "" : $" ({f.Room})")}.");
        }
        else parts.Add($"{prefix}: ingen timer.");
        var hw = homework.Where(h => !h.Done && h.Day.Date == day.Date).ToList();
        if (hw.Count > 0) parts.Add("Lektier: " + string.Join(", ", hw.Select(h => h.Title)));
        return string.Join(" ", parts);
    }
}
