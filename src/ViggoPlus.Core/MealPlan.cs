using System.Globalization;
using System.Text.RegularExpressions;

namespace ViggoPlus.Core;

/// <summary>Today's food, read from the kitchen's "Madplan uge 45" post on the student board:
/// one line per weekday, "Mandag - Svampefrikadeller m/ris ... og kl. 18 kold buffet".</summary>
public static class MealPlan
{
    private static readonly Dictionary<string, DayOfWeek> Days = new()
    {
        ["mandag"] = DayOfWeek.Monday, ["tirsdag"] = DayOfWeek.Tuesday, ["onsdag"] = DayOfWeek.Wednesday,
        ["torsdag"] = DayOfWeek.Thursday, ["fredag"] = DayOfWeek.Friday, ["lørdag"] = DayOfWeek.Saturday,
        ["søndag"] = DayOfWeek.Sunday,
    };

    public static bool IsMealPost(Bulletin b) => b.Title.ToLowerInvariant().FirstMatch("^\\s*(mad|menu)plan") is not null;

    /// <summary>"1. nov 2026 06:05" (or "3 timer siden" for today's posts) to a date.</summary>
    public static DateTime? PostDate(string when, DateTime now)
    {
        if (when.FirstMatch("(\\d{1,2})\\. (\\w{3})\\w* (\\d{4})") is { } m
            && int.TryParse(m[1], out int d) && Parser.Months.TryGetValue(m[2].ToLowerInvariant(), out int mo) && int.TryParse(m[3], out int y)
            && d >= 1 && d <= DateTime.DaysInMonth(y, mo))
            return new DateTime(y, mo, d, 12, 0, 0);
        return when.Contains("siden") || when.ToLowerInvariant().Contains("i dag") ? now : null;
    }

    private static readonly Regex Dinner = new("\\s+og\\s+kl\\.?\\s*1[6-9]([.:]\\d{2})?\\s*", RegexOptions.IgnoreCase);
    private static readonly Regex ColdBuffet = new("\\s+og\\s+(?=kold buffet\\s*$)", RegexOptions.IgnoreCase);

    /// <summary>Start of day to food, for every meal plan post found.</summary>
    public static Dictionary<DateTime, MealDay> Parse(IEnumerable<Bulletin> posts, DateTime now)
    {
        var output = new Dictionary<DateTime, MealDay>();
        foreach (var b in posts.Where(IsMealPost))
        {
            if (PostDate(b.When, now) is not { } posted) continue;
            // The week: "uge 45" in the title, else the week after a Sunday post, else the post's own week.
            int week = ISOWeek.GetWeekOfYear(posted), year = ISOWeek.GetYear(posted);
            if (b.Title.ToLowerInvariant().FirstMatch("uge\\s*(\\d{1,2})") is { } wm && int.TryParse(wm[1], out int w))
            {
                if (w < week - 26) year++;
                week = w;
            }
            else if (posted.DayOfWeek == DayOfWeek.Sunday)
            {
                var next = posted.AddDays(1);
                week = ISOWeek.GetWeekOfYear(next);
                year = ISOWeek.GetYear(next);
            }
            if (week < 1 || week > ISOWeek.GetWeeksInYear(year)) continue;

            foreach (var raw in b.Text.Split('\n'))
            {
                var m = raw.Trim().FirstMatch("^(mandag|tirsdag|onsdag|torsdag|fredag|lørdag|søndag)\\s*[-–:]\\s*(.+)$");
                if (m is null || !Days.TryGetValue(m[1].ToLowerInvariant(), out var wd)) continue;
                var date = ISOWeek.ToDateTime(year, week, wd);
                var food = m[2].Trim();
                string lunch = food;
                string? dinner = null;
                var r = Dinner.Match(food);
                if (!r.Success) r = ColdBuffet.Match(food);
                if (r.Success)
                {
                    lunch = food[..r.Index];
                    var rest = food[(r.Index + r.Length)..].Trim();
                    dinner = rest.Length == 0 ? null : rest.CapFirst();
                }
                output[date.Date] = new MealDay(lunch, dinner);
            }
        }
        return output;
    }
}
