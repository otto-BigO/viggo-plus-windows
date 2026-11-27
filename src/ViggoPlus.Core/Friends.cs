using System.Text.Json;

namespace ViggoPlus.Core;

/// <summary>A friend added from Viggo's address book. No login: their lessons come from Viggo's room
/// overview, matched on the groups they are in (the Mac app's Friend with noLogin).</summary>
public sealed record Friend
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required int ViggoId { get; init; }
    public required string Name { get; init; }
    public string? Image { get; init; }
    public string FirstName => Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? Name;

    public static List<Friend> Load(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<List<Friend>>(File.ReadAllText(path)) ?? [] : []; }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return []; }
    }

    public static void Save(string path, List<Friend> friends)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(friends));
        File.Move(tmp, path, overwrite: true);
    }
}

/// <summary>Someone in Viggo's address book.</summary>
public sealed record Member(int Id, string Name, string? Image, string Type, string Grade, string House = "", string Room = "")
{
    public string HouseRoom => string.Join(" ", new[] { House, Room }.Where(x => x.Length > 0));
    public bool IsStudent => Type.StartsWith("elev", StringComparison.OrdinalIgnoreCase);
    public string FirstName => Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? Name;
    /// <summary>"103" as Viggo has it, "10.3" as people say it.</summary>
    public string ClassName => Grade.Length == 3 && Grade.StartsWith("10") ? $"10.{Grade[2..]}" : Grade;
}

/// <summary>Viggo's address book (/Shared/Search/GetautocompleteData): everyone at the school and the groups
/// they are in. Ported from the Mac app's Directory.swift, the parts friends need.</summary>
public sealed class AddressBook
{
    public IReadOnlyList<Member> Members { get; }
    private readonly Dictionary<int, Member> _byId;
    private readonly Dictionary<int, HashSet<int>> _groupsOf;

    private readonly Dictionary<int, string> _lineOf;

    private AddressBook(List<Member> members, Dictionary<int, HashSet<int>> groupsOf, Dictionary<int, string> lineOf)
    {
        Members = members;
        _byId = members.GroupBy(m => m.Id).ToDictionary(g => g.Key, g => g.First());
        _groupsOf = groupsOf;
        _lineOf = lineOf;
    }

    public static readonly AddressBook Empty = new([], [], []);

    /// <summary>The line someone is on ("Musik"), from their Linjefag group.</summary>
    public string? Line(int id) => _lineOf.GetValueOrDefault(id);

    /// <summary>The line under a name in the search: "10.3 · Musik · Drengegangen D17".</summary>
    public string Summary(Member m) =>
        string.Join(" · ", new[] { m.ClassName, Line(m.Id) ?? "", m.HouseRoom }.Where(x => x.Length > 0));

    /// <summary>Null when the answer is not the address book (the login page, or an empty list).</summary>
    public static AddressBook? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Users", out var users) || users.ValueKind != JsonValueKind.Array) return null;
            var members = new List<Member>();
            foreach (var u in users.EnumerateArray())
            {
                if (!u.TryGetProperty("Id", out var idEl) || !idEl.TryGetInt32(out int id)) continue;
                string S(string k) => u.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";
                var name = S("Name");
                if (name.Length == 0) continue;
                var img = S("Image");
                // "Hus: Drengegangen;*; Værelse: D17"
                string house = "", room = "";
                foreach (var part in S("ProfileValue").Split(";*;"))
                {
                    int c = part.IndexOf(':');
                    if (c < 0) continue;
                    var v = part[(c + 1)..].Trim();
                    if (part[..c].Contains("Hus")) house = v;
                    else if (part[..c].Contains("Værelse")) room = v;
                }
                members.Add(new Member(id, name, img.Length == 0 ? null : img, S("Type"), S("Grade"), house, room));
            }
            if (members.Count == 0) return null;
            members.Sort((a, b) => string.Compare(a.Name, b.Name, Dk.Culture, System.Globalization.CompareOptions.IgnoreCase));

            var groupsOf = new Dictionary<int, HashSet<int>>();
            var lineOf = new Dictionary<int, string>();
            if (root.TryGetProperty("Groups", out var groups) && groups.ValueKind == JsonValueKind.Array)
                foreach (var g in groups.EnumerateArray())
                {
                    if (!g.TryGetProperty("Id", out var gid) || !gid.TryGetInt32(out int groupId)) continue;
                    var gname = g.TryGetProperty("Name", out var gn) && gn.ValueKind == JsonValueKind.String ? (gn.GetString() ?? "").Trim() : "";
                    // "Linjefag: Musik" is the line; "Linjefag: Musik-hold2" is a team on it.
                    string? line = gname.StartsWith("linjefag:", StringComparison.OrdinalIgnoreCase) && !gname.Contains('-') ? gname[9..].Trim() : null;
                    if (!g.TryGetProperty("UsersIds", out var ids) || ids.ValueKind != JsonValueKind.Array) continue;
                    foreach (var m in ids.EnumerateArray())
                        if (m.TryGetInt32(out int mid))
                        {
                            if (!groupsOf.TryGetValue(mid, out var set)) groupsOf[mid] = set = [];
                            set.Add(groupId);
                            if (line is { Length: > 0 }) lineOf.TryAdd(mid, line);
                        }
                }
            return new AddressBook(members, groupsOf, lineOf);
        }
        catch (JsonException) { return null; }
    }

    public Member? Member(int id) => _byId.GetValueOrDefault(id);

    /// <summary>Every group someone is in, "Alle ..." too, for finding their bookings.</summary>
    public IReadOnlySet<int> GroupIds(int id) => _groupsOf.TryGetValue(id, out var s) ? s : new HashSet<int>();

    /// <summary>Students whose name has every word you typed at the start of one of its parts ("ida h").</summary>
    public List<Member> SearchStudents(string query, int max = 6)
    {
        var words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || query.Trim().Length < 2) return [];
        return Members.Where(m => m.IsStudent)
            .Where(m =>
            {
                var parts = m.Name.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return words.All(w => parts.Any(p => p.StartsWith(w, StringComparison.Ordinal)));
            })
            .Take(max).ToList();
    }
}

/// <summary>Viggo's room overview (GetEventItems?target=OnlyPremises): every booking at the school with the groups
/// and teachers on it. With someone's groups from the address book, that gives their lessons. Premises.swift.</summary>
public sealed class Premises
{
    public sealed record Booking(ViggoEvent Event, IReadOnlySet<int> Groups, IReadOnlySet<int> Users);

    public IReadOnlyList<Booking> Bookings { get; }
    private Premises(List<Booking> b) => Bookings = b;
    public static readonly Premises Empty = new([]);

    public static string Path(DateTime monday)
    {
        string s = Dk.Ymd(monday), e = Dk.Ymd(monday.AddDays(6));
        return $"/Shared/Events/GetEventItems?target=OnlyPremises&date={s}&type=week&startDate={s}&endDate={e}";
    }

    /// <summary>One or more weeks of the overview, each the JSON list Viggo answers with.</summary>
    public static Premises Parse(IEnumerable<string> weeks)
    {
        var seen = new HashSet<string>();
        var list = new List<Booking>();
        foreach (var json in weeks)
        {
            var events = Parser.Events(json).ToDictionary(e => e.Id, e => e);
            using var doc = JsonDocument.Parse(json);
            foreach (var o in doc.RootElement.EnumerateArray())
            {
                if (o.ValueKind != JsonValueKind.Object || !o.TryGetProperty("id", out var idEl) || !idEl.TryGetInt32(out int id)) continue;
                if (!events.TryGetValue(id, out var ev) || !seen.Add(ev.Key)) continue;
                var groups = new HashSet<int>();
                if (o.TryGetProperty("groups", out var gs) && gs.ValueKind == JsonValueKind.Array)
                    foreach (var g in gs.EnumerateArray())
                        if (g.ValueKind == JsonValueKind.Object && g.TryGetProperty("id", out var gid) && gid.TryGetInt32(out int n)) groups.Add(n);
                var users = new HashSet<int>();
                if (o.TryGetProperty("usersWithSubstitutes", out var us) && us.ValueKind == JsonValueKind.Array)
                    foreach (var u in us.EnumerateArray())
                        if (u.ValueKind == JsonValueKind.Object && u.TryGetProperty("user", out var user) && user.ValueKind == JsonValueKind.Object
                            && user.TryGetProperty("id", out var uid) && uid.TryGetInt32(out int un)) users.Add(un);
                list.Add(new Booking(ev, groups, users));
            }
        }
        list.Sort((a, b) => a.Event.Start.CompareTo(b.Event.Start));
        return new Premises(list);
    }

    /// <summary>Someone's lessons and events: the bookings for a group they are in, or with them as teacher.</summary>
    public List<ViggoEvent> ScheduleFor(int memberId, AddressBook dir)
    {
        var gs = dir.GroupIds(memberId);
        return Bookings.Where(b => b.Groups.Overlaps(gs) || b.Users.Contains(memberId)).Select(b => b.Event).ToList();
    }
}
