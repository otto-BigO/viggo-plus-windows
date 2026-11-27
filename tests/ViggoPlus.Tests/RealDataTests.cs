using System.Text.Json;
using ViggoPlus.Core;
using Xunit.Abstractions;

namespace ViggoPlus.Tests;

/// <summary>Real pages saved from Viggo, checked against what the Mac app parsed from the same answers.
/// The files hold real names, so they stay out of git (fixtures/real). Without them these tests do nothing.</summary>
public class RealDataTests(ITestOutputHelper log)
{
    [Fact]
    public void Events_match_the_mac_app()
    {
        var mac = H.Real("mac-events.json");
        if (mac is null) { log.WriteLine("no real fixtures, skipped"); return; }
        var ours = new[] { "events-2026-11-16.json", "events-2026-11-23.json", "events-2026-11-30.json" }
            .SelectMany(f => Parser.Events(H.Real(f)!)).GroupBy(e => e.Key).Select(g => g.Last()).ToDictionary(e => e.Key);

        using var doc = JsonDocument.Parse(mac);
        int compared = 0, missing = 0;
        foreach (var m in doc.RootElement.EnumerateArray())
        {
            var key = $"{Enum.Parse<EventKind>(m.GetProperty("kind").GetString()!, ignoreCase: true)}-{m.GetProperty("id").GetInt32()}";
            if (!ours.TryGetValue(key, out var e)) { missing++; log.WriteLine($"missing {key} {m.GetProperty("rawName")}"); continue; }
            Assert.Equal(m.GetProperty("rawName").GetString(), e.RawName);
            Assert.Equal(Dk.ToLocal(DateTimeOffset.Parse(m.GetProperty("start").GetString()!)), e.Start);
            Assert.Equal(Dk.ToLocal(DateTimeOffset.Parse(m.GetProperty("end").GetString()!)), e.End);
            Assert.Equal(m.GetProperty("room").GetString(), e.Room);
            Assert.Equal(m.GetProperty("notes").GetString(), e.Notes);
            Assert.Equal(m.GetProperty("teachers").EnumerateArray().Select(x => x.GetString()), e.Teachers);
            Assert.Equal(m.GetProperty("groups").EnumerateArray().Select(x => x.GetString()), e.Groups);
            Assert.Equal(m.GetProperty("links").EnumerateArray().Select(x => x.GetString()), e.Links);
            compared++;
        }
        log.WriteLine($"compared {compared} events with the Mac app, {missing} missing, ours {ours.Count}");
        Assert.True(compared > 200);
        Assert.True(missing <= compared / 50, $"{missing} events missing");
    }

    [Fact]
    public void Pages_parse()
    {
        var hw = H.Real("homework-2026-11-23.html");
        if (hw is null) return;
        var rest = JsonDocument.Parse(H.Real("mac-rest.json")!).RootElement;

        var p = Parser.Profile(hw);
        Assert.NotNull(p);
        Assert.Equal(rest.GetProperty("profile").GetProperty("name").GetString(), p!.Name);
        Assert.Equal(rest.GetProperty("profile").GetProperty("id").GetInt32(), p.Id);
        Assert.Contains("homework-data", hw);

        var msgs = Parser.Messages(H.Real("messages.html")!);
        Assert.True(msgs.Count >= 10);
        var macMsgs = rest.GetProperty("messages").EnumerateArray().ToDictionary(m => m.GetProperty("id").GetInt32());
        int same = 0;
        foreach (var m in msgs)
        {
            if (!macMsgs.TryGetValue(m.Id, out var mm)) continue;
            Assert.Equal(mm.GetProperty("sender").GetString(), m.Sender);
            Assert.Equal(mm.GetProperty("subject").GetString(), m.Subject);
            Assert.Equal(mm.GetProperty("preview").GetString(), m.Preview);
            same++;
        }
        log.WriteLine($"{msgs.Count} messages, {same} checked against the Mac app");
        Assert.True(same >= 10);

        var boards = Parser.Bulletins(H.Real("board-28.html")!).Concat(Parser.Bulletins(H.Real("board-29.html")!)).ToList();
        Assert.NotEmpty(boards);
        foreach (var b in boards.Take(3)) log.WriteLine($"{b.Board} · {b.Author} · {b.When} · {b.Title}");

        var posts = Parser.Bulletins(H.Real("board-28-60.html")!).Concat(Parser.Bulletins(H.Real("board-old-28.html")!)).Where(MealPlan.IsMealPost).ToList();
        var meals = MealPlan.Parse(posts, new DateTime(2026, 11, 26, 13, 30, 0));
        foreach (var kv in meals.OrderBy(k => k.Key).TakeLast(5)) log.WriteLine($"{kv.Key:yyyy-MM-dd} {kv.Value.Lunch} | {kv.Value.Dinner}");
        Assert.NotEmpty(meals);
    }

    [Fact]
    public void A_real_day_timeline()
    {
        var json = H.Real("events-2026-11-23.json");
        if (json is null) return;
        var s = new Schedule(Parser.Events(json), new Settings { BarBreaks = true });
        var day = new DateTime(2026, 11, 26);
        foreach (var e in s.Timeline(day.AddHours(7)))
            log.WriteLine($"{Dk.Hm(e.Start)}-{Dk.Hm(e.End)} {e.Kind,-8} {e.Title} {(e.Room.Length > 0 ? "· " + e.Room : "")}");
        foreach (var t in new[] { "07:30", "09:00", "10:00", "12:30", "13:05", "15:00", "18:30", "21:00", "22:20" })
            log.WriteLine($"{t}  {s.BarText(day + TimeSpan.Parse(t))}  {s.Badge(day + TimeSpan.Parse(t))}");
        Assert.NotEmpty(s.Timeline(day.AddHours(7)));
    }
}
