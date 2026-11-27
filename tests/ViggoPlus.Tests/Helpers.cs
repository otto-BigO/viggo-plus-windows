using ViggoPlus.Core;

namespace ViggoPlus.Tests;

internal static class H
{
    private static int _id = 1000;

    /// <summary>An event on Friday 27 November 2026 (or the given day) from "08:00" to "08:45".</summary>
    public static ViggoEvent E(string name, string from, string to, EventKind kind = EventKind.Lesson, DateTime? day = null, string notes = "")
    {
        var d = day ?? new DateTime(2026, 11, 27);
        return new ViggoEvent
        {
            Id = Interlocked.Increment(ref _id), RawName = name, Kind = kind, Notes = notes,
            Start = d + TimeSpan.Parse(from), End = d + TimeSpan.Parse(to),
        };
    }

    public static ViggoEvent R(string name, string from, string to, DateTime? day = null) => E(name, from, to, EventKind.Routine, day);

    public static DateTime At(string hm, DateTime? day = null) => (day ?? new DateTime(2026, 11, 27)) + TimeSpan.Parse(hm);

    public static string? Real(string name)
    {
        var p = Path.Combine(AppContext.BaseDirectory, "fixtures", "real", name);
        return File.Exists(p) ? File.ReadAllText(p) : null;
    }
}
