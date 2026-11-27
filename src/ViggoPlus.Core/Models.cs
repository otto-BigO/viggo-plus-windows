namespace ViggoPlus.Core;

public enum EventKind { Lesson, Event, Routine, Birthday, Duty, Custom, Pause }

/// <summary>One item in the schedule: a lesson, an event, an everyday routine, a birthday, a duty …</summary>
public sealed record ViggoEvent
{
    public required int Id { get; init; }
    public required string RawName { get; init; }
    public required DateTime Start { get; init; }
    public required DateTime End { get; init; }
    public string Room { get; init; } = "";
    /// <summary>The teacher's description as plain text: what to do, read or bring.</summary>
    public string Notes { get; init; } = "";
    public required EventKind Kind { get; init; }
    public IReadOnlyList<string> Teachers { get; init; } = [];
    public IReadOnlyList<string> Groups { get; init; } = [];
    /// <summary>Links the teacher put in the description (videos, Drive files …).</summary>
    public IReadOnlyList<string> Links { get; init; } = [];

    /// <summary>Own names from settings (Viggo's name to yours). Set by the app.</summary>
    public static IReadOnlyDictionary<string, string> OwnNames { get; set; } = new Dictionary<string, string>();

    public bool HasInfo => Notes.Length > 0;
    public string Key => $"{Kind}-{Id}";

    /// <summary>Viggo's name, cleaned: "104 Dansk" to "Dansk", BE10 to "BE10 · Projekt".</summary>
    public string BaseTitle
    {
        get
        {
            var t = RawName.Trim();
            if (t.StartsWith("BE10", StringComparison.OrdinalIgnoreCase)) return "BE10 · Projekt";
            if (Kind == EventKind.Lesson && t.FirstMatch("^\\d+\\s+(.+)$") is { } m) return m[1];
            return t;
        }
    }

    /// <summary>Your own name for it (settings), otherwise Viggo's.</summary>
    public string Title => OwnNames.TryGetValue(BaseTitle, out var own) && own.Length > 0 ? own : BaseTitle;

    /// <summary>Short label where space is tight ("Alle på eget område" to "På område").</summary>
    public string ShortTitle
    {
        get
        {
            var l = Title.ToLowerInvariant();
            if (l.Contains("eget område")) return "På område";
            if (l.Contains("eget værelse")) return "På værelse";
            if (l.StartsWith("godnat")) return "Godnat";
            if (l.Contains("fællessamling")) return "Fællessamling";
            if (l.StartsWith("stilletime")) return "Stilletime";
            if (l.StartsWith("tjek af")) return "Værelsestjek";
            return Title;
        }
    }

    /// <summary>For the tray tooltip, where space is short.</summary>
    public string BarTitle => ShortTitle.Short(22);

    /// <summary>"Alex Bjerre Jensen (06/11)" to "Alex Bjerre Jensen".</summary>
    public string BirthdayName => System.Text.RegularExpressions.Regex.Replace(RawName, "\\s*\\(\\d{1,2}/\\d{1,2}\\)\\s*$", "").Trim();

    public string Link(string baseUrl) => $"{baseUrl}/Shared/Events/Details/?id={Id}";

    public int MinutesLong => (int)Math.Round((End - Start).TotalMinutes);
}

public sealed record Homework
{
    public required int Id { get; init; }
    public required string Title { get; init; }
    public string Group { get; init; } = "";
    public required DateTime Day { get; init; }
    public DateTime? Start { get; init; }
    public DateTime? End { get; init; }
    public string Notes { get; init; } = "";
    public string Author { get; init; } = "";
    public bool Done { get; set; }

    public DateTime Due => Start ?? Day;
    public string Link(string baseUrl) => $"{baseUrl}/Basic/HomeworkAndAssignment/Details/{Id}/";
}

public sealed record Profile(int Id, string Name, string? Image);

public sealed record ViggoMessage(int Id, string Sender, string When, string Subject, string Preview);

public sealed record Bulletin
{
    public required string Board { get; init; }
    public string Author { get; init; } = "";
    public string When { get; init; } = "";
    public required string Title { get; init; }
    public string Text { get; init; } = "";
    public IReadOnlyList<string> Links { get; init; } = [];
    public string? ColorHex { get; init; }
    /// <summary>Viggo gives posts no id, so author + title + start of the text identifies one.</summary>
    public string Key => $"{Board}|{Author}|{Title}|{(Text.Length > 120 ? Text[..120] : Text)}";
}

/// <summary>A day's food: the part before "og kl. 18" is lunch, the rest is dinner.</summary>
public sealed record MealDay(string Lunch, string? Dinner);

public sealed class NotLoggedInException() : Exception("Ikke logget ind på Viggo");

public sealed class ViggoException(string message) : Exception(message);
