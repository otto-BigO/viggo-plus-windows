using System.Globalization;

namespace ViggoPlus.Core;

/// <summary>Danish time and formatting. Every time in the app is wall-clock time in Copenhagen.</summary>
public static class Dk
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("da-DK");

    public static readonly TimeZoneInfo Zone = FindZone();

    private static TimeZoneInfo FindZone()
    {
        foreach (var id in new[] { "Europe/Copenhagen", "Romance Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.Local;
    }

    /// <summary>Set in tests to freeze the clock.</summary>
    public static Func<DateTime>? FixedNow;

    public static DateTime Now => FixedNow?.Invoke() ?? ToLocal(DateTimeOffset.UtcNow);

    public static DateTime ToLocal(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, Zone).DateTime;

    /// <summary>ISO week: Monday 00:00 of the week <paramref name="d"/> is in.</summary>
    public static DateTime MondayOf(DateTime d)
    {
        int back = ((int)d.DayOfWeek + 6) % 7;
        return d.Date.AddDays(-back);
    }

    /// <summary>1 = Monday ... 7 = Sunday.</summary>
    public static int Weekday(DateTime d) => ((int)d.DayOfWeek + 6) % 7 + 1;

    public static string Ymd(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Hm(DateTime d) => d.ToString("HH:mm", CultureInfo.InvariantCulture);
    /// <summary>"fre. 27. nov."</summary>
    public static string Day(DateTime d) => d.ToString("ddd d. MMM", Culture);
    /// <summary>"fredag 27. november"</summary>
    public static string LongDay(DateTime d) => d.ToString("dddd d. MMMM", Culture);
    public static string ShortWeekday(DateTime d) => d.ToString("ddd", Culture);

    public static bool SameDay(DateTime a, DateTime b) => a.Date == b.Date;

    /// <summary>"23:00", "24:00" for midnight, and "lør. 09:00" when it runs into the next day.</summary>
    public static string Until(DateTime start, DateTime end)
    {
        if (SameDay(start, end)) return Hm(end);
        if (end == end.Date && SameDay(end.AddMinutes(-1), start)) return "24:00";
        return $"{ShortWeekday(end)} {Hm(end)}";
    }

    /// <summary>"25 min", "1 t 10 min".</summary>
    public static string Minutes(int m)
    {
        if (m < 60) return $"{m} min";
        int h = m / 60, r = m % 60;
        return r == 0 ? $"{h} t" : $"{h} t {r} min";
    }
}
