using System.Text.Json;
using System.Text.Json.Serialization;

namespace ViggoPlus.Core;

/// <summary>Your own everyday item, like "Frokost 12:00 to 12:30 on weekdays".</summary>
public sealed record CustomItem
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Title { get; init; }
    /// <summary>Minutes after midnight.</summary>
    public int Start { get; init; }
    public int End { get; init; }
    /// <summary>1 = Monday ... 7 = Sunday.</summary>
    public HashSet<int> Days { get; init; } = [1, 2, 3, 4, 5];

    public ViggoEvent? On(DateTime day, int index)
    {
        if (!Days.Contains(Dk.Weekday(day)) || End <= Start) return null;
        int ord = (int)(day.Date - DateTime.MinValue).TotalDays;
        return new ViggoEvent
        {
            Id = -(ord * 100 + index + 1), RawName = Title, Kind = EventKind.Custom,
            Start = day.Date.AddMinutes(Start), End = day.Date.AddMinutes(End),
        };
    }
}

/// <summary>Settings, saved as JSON. Defaults match the Mac app's.</summary>
public sealed class Settings
{
    public string SchoolUrl { get; set; } = "https://broeruphus.viggo.dk";

    // Panel
    public bool PanelNow { get; set; } = true;
    public bool PanelTimeline { get; set; } = true;
    public bool PanelBirthdays { get; set; } = true;
    public bool PanelLunch { get; set; } = true;
    public bool PanelBreaks { get; set; } = true;
    public bool PanelMeals { get; set; } = true;
    public bool PanelHomework { get; set; } = true;
    public bool PanelTomorrow { get; set; } = true;
    public bool PanelHidePast { get; set; } = true;
    public bool ShowBirthdays { get; set; } = false;
    public bool PanelFriendsNow { get; set; } = true;

    // Friends
    /// <summary>"Fri sammen": when you and a friend are both free today.</summary>
    public bool FriendsFreeTogether { get; set; } = false;
    /// <summary>The friends counted in "Alle fri", or empty for all of them.</summary>
    public List<Guid> FreeGroup { get; set; } = [];

    // Tray (the Mac menubar)
    public bool BarBreaks { get; set; } = false;
    public bool BarRoutine { get; set; } = true;
    /// <summary>Everyday items picked for the tray, or null for the evening defaults.</summary>
    public List<string>? BarItems { get; set; }

    /// <summary>Everyday items shown as their own items during the day (Hverdag).</summary>
    public List<string> IncludedRoutines { get; set; } = [];
    public Dictionary<string, string> LessonNames { get; set; } = [];
    public Dictionary<string, string> LessonColors { get; set; } = [];
    public List<CustomItem> CustomItems { get; set; } = [];

    public bool Notifications { get; set; } = true;
    public NoticeSettings Notify { get; set; } = new();
    /// <summary>Log in again by itself with the saved SkoleIT login when the session runs out.</summary>
    public bool AutoLogin { get; set; } = true;
    public bool StartAtLogin { get; set; } = true;
    public bool Hotkey { get; set; } = true;
    public bool AutoUpdate { get; set; } = true;
    public bool AutoInstall { get; set; } = true;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static Settings Load(string path)
    {
        try
        {
            if (File.Exists(path)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
        return new();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, overwrite: true);
    }
}
