using System.Text.Json;

namespace ViggoPlus.Core;

/// <summary>Reads Viggo's JSON and HTML. Ported rule for rule from the Mac app (Models.swift, Core.swift).</summary>
public static class Parser
{
    // MARK: schedule (GetEventItems, the one JSON endpoint)

    /// <summary>The week's schedule. Throws when the answer is not the JSON list (that is the login page).</summary>
    public static List<ViggoEvent> Events(string json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { throw new ViggoException("Uventet skema-svar"); }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new ViggoException("Uventet skema-svar");
            var list = new List<ViggoEvent>();
            foreach (var o in doc.RootElement.EnumerateArray())
            {
                if (o.ValueKind != JsonValueKind.Object) continue;
                if (!TryInt(o, "id", out int id)) continue;
                if (Str(o, "start") is not { } s || Str(o, "end") is not { } e) continue;
                if (!DateTimeOffset.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var start)) continue;
                if (!DateTimeOffset.TryParse(e, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var end)) continue;

                string type = Str(o, "type") ?? "";
                int el = TryInt(o, "elementType", out int v) ? v : -1;
                EventKind kind = type switch
                {
                    "birthday" => EventKind.Birthday,
                    "guard" => EventKind.Duty,
                    _ => el == 0 ? EventKind.Lesson : EventKind.Event,
                };
                string name = Str(o, "name") ?? "";
                // elementType alone can't be trusted: Viggo marks some real events as 1 and routines as 0.
                if ((kind is EventKind.Event or EventKind.Lesson) && IsRoutine(name.ToLowerInvariant())) kind = EventKind.Routine;

                var teachers = new List<string>();
                if (o.TryGetProperty("usersWithSubstitutes", out var us) && us.ValueKind == JsonValueKind.Array)
                    foreach (var u in us.EnumerateArray())
                        if (u.ValueKind == JsonValueKind.Object && u.TryGetProperty("user", out var user) && user.ValueKind == JsonValueKind.Object
                            && Str(user, "fullName") is { Length: > 0 } fn)
                            teachers.Add(fn);

                var groups = new List<string>();
                if (o.TryGetProperty("groups", out var gs) && gs.ValueKind == JsonValueKind.Array)
                    foreach (var g in gs.EnumerateArray())
                    {
                        if (g.ValueKind != JsonValueKind.Object) continue;
                        var n = (Str(g, "name") ?? "").Trim();
                        var d = (Str(g, "description") ?? "").Trim();
                        var label = d.Length == 0 || d == n ? n : $"{n} ({d})";
                        if (label.Length > 0 && !groups.Contains(label)) groups.Add(label);
                    }

                string desc = Str(o, "description") ?? "";
                list.Add(new ViggoEvent
                {
                    Id = id,
                    RawName = name.HtmlDecoded(),
                    Start = Dk.ToLocal(start),
                    End = Dk.ToLocal(end),
                    Room = (Str(o, "premises") ?? "").Trim(),
                    Notes = desc.StrippedHtml(),
                    Kind = kind,
                    Teachers = teachers,
                    Groups = groups,
                    Links = desc.Matches("href=\"(https?://[^\"]+)\"").Select(m => m[1].HtmlDecoded()).ToList(),
                });
            }
            return list;
        }
    }

    private static string? Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    private static bool TryInt(JsonElement o, string name, out int value)
    {
        value = 0;
        return o.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out value);
    }

    /// <summary>Everyday items start with one of these ("Middag", "Tjek af værelser", "Hovedrengøring af ...").
    /// Matching anywhere in the name made "Julemiddag" and "Temaeftermiddag og Galla" everyday items too.</summary>
    public static readonly string[] RoutineStarts =
    [
        "morgenmad", "middag", "aftensmad", "godnat", "stilletime", "tjek af",
        "morgensamling", "fællessamling", "formiddagspause", "rengøring",
        "hovedrengøring", "oprydning", "på eget", "alle på eget",
    ];

    public static bool IsRoutine(string lower)
    {
        var l = lower.Trim();
        if (RoutineStarts.Any(r => l.StartsWith(r, StringComparison.Ordinal))) return true;
        if (l.Contains("eget værelse") || l.Contains("eget område")) return true;
        return l.Contains("aflever") && l.Contains("telefon");
    }

    // MARK: homework (/Basic/HomeworkAndAssignment/?date=…)

    public static readonly Dictionary<string, int> Months = new()
    {
        ["jan"] = 1, ["feb"] = 2, ["mar"] = 3, ["apr"] = 4, ["maj"] = 5, ["jun"] = 6,
        ["jul"] = 7, ["aug"] = 8, ["sep"] = 9, ["okt"] = 10, ["nov"] = 11, ["dec"] = 12,
    };

    public static List<Homework> Homework(string html, DateTime near)
    {
        int refYear = near.Year, refMonth = near.Month;
        var output = new List<Homework>();
        foreach (var block in html.Split("<p><span>").Skip(1))
        {
            var h = block.FirstMatch("^([^<]+)</span>\\s*<small>(\\d{1,2})\\.\\s*([^<]+)</small>");
            if (h is null || !int.TryParse(h[2], out int dayNum)) continue;
            var mon = h[3].Trim().ToLowerInvariant();
            if (!Months.TryGetValue(mon.Length > 3 ? mon[..3] : mon, out int month)) continue;
            int year = refYear;
            if (month < refMonth - 6) year++;
            else if (month > refMonth + 6) year--;
            if (dayNum < 1 || dayNum > DateTime.DaysInMonth(year, month)) continue;
            var day = new DateTime(year, month, dayNum);

            foreach (var item in block.Split("flaticon-homework\"></i>").Skip(1))
            {
                if (item.FirstMatch("HomeworkAndAssignment/Details/(\\d+)") is not { } idm || !int.TryParse(idm[1], out int id)) continue;
                string title = item.FirstMatch("<strong>(.*?)</strong>")?[1].StrippedHtml() ?? "Lektie";
                string group = item.FirstMatch("<small>\\s*<i class=\"flaticon-group\"></i>(.*?)</small>")?[1].StrippedHtml() ?? "";
                DateTime? start = null, end = null;
                if (item.FirstMatch("<p>\\s*(\\d{1,2}):(\\d{2})\\s*-\\s*(\\d{1,2}):(\\d{2})") is { } t)
                {
                    start = At(day, int.Parse(t[1]), int.Parse(t[2]));
                    end = At(day, int.Parse(t[3]), int.Parse(t[4]));
                }
                string notes = item.FirstMatch("<div class=\"content\">(.*?)</div></div>")?[1].StrippedHtml() ?? "";
                if (notes == ".") notes = "";
                string author = item.FirstMatch("<small class=\"fix-height muted\">(.*?)</small>")?[1].StrippedHtml() ?? "";
                output.Add(new Homework
                {
                    Id = id, Title = title, Group = group, Day = day, Start = start, End = end,
                    Notes = notes, Author = author, Done = item.Contains("ajax-toggle on"),
                });
            }
        }
        return output;
    }

    private static DateTime? At(DateTime day, int h, int m) => h < 24 && m < 60 ? day.AddHours(h).AddMinutes(m) : null;

    // MARK: profile, messages, counts

    public static Profile? Profile(string html)
    {
        var m = html.FirstMatch("<div class=\"user\"><img src=\"([^\"]*)\"[^>]*>\\s*<a href=\"/Basic/Users/Details/(\\d+)\">(.*?)</a>");
        if (m is null || !int.TryParse(m[2], out int id)) return null;
        return new Profile(id, m[3].StrippedHtml(), m[1].Length > 0 ? m[1].HtmlDecoded() : null);
    }

    public static List<ViggoMessage> Messages(string html)
    {
        var list = new List<ViggoMessage>();
        foreach (var c in html.Split("<li id=\"tree-item-message-id-").Skip(1))
        {
            if (c.FirstMatch("^(\\d+)") is not { } idm || !int.TryParse(idm[1], out int id)) continue;
            var who = c.FirstMatch("<div><div>(.*?)</div><small>(.*?)</small></div>");
            string subject = c.FirstMatch("<div class=\"h\"[^>]*>(.*?)</div>")?[1].StrippedHtml() ?? "";
            string preview = c.FirstMatch("<div class=\"h\"[^>]*>.*?</div>\\s*<div>(.*?)</div>")?[1].StrippedHtml().HtmlDecoded() ?? "";
            list.Add(new ViggoMessage(id, who?[1].StrippedHtml() ?? "", who?[2].StrippedHtml() ?? "", subject, preview));
        }
        return list;
    }

    /// <summary>Unread threads in the message widget.</summary>
    public static int Unread(string widgetHtml) =>
        widgetHtml.Matches("Message/Details/(?:\\d+/)?(\\d+)").Select(m => m[1]).Distinct().Count();

    /// <summary>The "Du har N spørgeskemaer" banner on the front page.</summary>
    public static int Questionnaires(string frontHtml) =>
        frontHtml.FirstMatch("Du har (\\d+) spørgeskema") is { } m && int.TryParse(m[1], out int n) ? n : 0;

    // MARK: bulletin boards

    public static List<Bulletin> Bulletins(string html)
    {
        string board = html.FirstMatch("<h4>.*?</i>(.*?)<small>")?[1].StrippedHtml() ?? "Opslagstavle";
        var list = new List<Bulletin>();
        foreach (var c in html.Split("class=\"hinted\">").Skip(1))
        {
            if (c.FirstMatch("<p class=\"h\"><strong>(.*?)</strong>")?[1].StrippedHtml() is not { } title) continue;
            string content = c.FirstMatch("<div class=\"content\">(.*?)</div></div>")?[1] ?? "";
            list.Add(new Bulletin
            {
                Board = board,
                Author = c.FirstMatch("^(.*?)<small>")?[1].StrippedHtml() ?? "",
                When = c.FirstMatch("<small>(.*?)</small>")?[1].StrippedHtml() ?? "",
                Title = title,
                Text = content.StrippedHtml(),
                Links = content.Matches("href=\"(https?://[^\"]+)\"").Select(m => m[1].HtmlDecoded()).ToList(),
                ColorHex = c.FirstMatch("background-color: (#[0-9a-fA-F]{6})")?[1],
            });
        }
        return list;
    }
}
