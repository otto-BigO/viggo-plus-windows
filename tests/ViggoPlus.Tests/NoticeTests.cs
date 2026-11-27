using ViggoPlus.Core;
using static ViggoPlus.Tests.H;

namespace ViggoPlus.Tests;

public class NoticeTests
{
    private static readonly DateTime Mon = new(2026, 11, 30);
    private const string Base = "https://x.viggo.dk";

    private static ViggoEvent Ev(int id, string name, string from, string to, string room = "", EventKind kind = EventKind.Lesson, DateTime? day = null) =>
        E(name, from, to, kind, day ?? Mon) with { Id = id, Room = room };

    private static List<Notice> Run(Snapshot s, IEnumerable<ViggoEvent> ev, IEnumerable<Homework>? hw = null, IEnumerable<ViggoMessage>? msg = null,
        IEnumerable<Bulletin>? b = null, DateTime? now = null) =>
        Notices.Changes(s, new Schedule(ev.ToList(), new Settings()), (hw ?? []).ToList(), (msg ?? []).ToList(), b?.ToList(),
            new NoticeSettings(), Base, now ?? Mon.AddHours(7));

    [Fact]
    public void First_sync_is_quiet_then_changes_are_found()
    {
        var s = new Snapshot();
        var before = new[] { Ev(1, "104 Dansk", "08:15", "09:45", "Lokale 3"), Ev(2, "104 Tysk", "10:00", "11:00"), Ev(3, "104 Engelsk", "12:00", "13:00", "A") };
        Assert.Empty(Run(s, before, msg: [new(9, "Lærer", "i går", "Hej", "")], b: [new Bulletin { Board = "x", Title = "Gammelt" }]));
        Assert.True(s.Initialized);

        var after = new[]
        {
            Ev(1, "104 Dansk", "09:15", "10:45", "Lokale 3"),        // moved
            Ev(3, "104 Engelsk", "12:00", "13:00", "B"),             // new room
            Ev(4, "Politikdag", "13:00", "15:00", kind: EventKind.Event),  // new event
            Ev(5, "104 Fysik", "14:00", "15:00"),                    // new lesson: not news on its own
        };                                                           // 2 Tysk: cancelled
        var n = Run(s, after,
            hw: [new Homework { Id = 7, Title = "Læs", Day = Mon.AddDays(1), Group = "104 Dansk" }],
            msg: [new(9, "Lærer", "i går", "Hej", "")],
            b: [new Bulletin { Board = "x", Title = "Gammelt" }]);
        var titles = n.Select(x => x.Title).ToList();
        Assert.Equal(["Flyttet: Dansk", "Nyt lokale: Engelsk", "Ny begivenhed: Politikdag", "Aflyst: Tysk", "Nye lektier: Læs"], titles);
        Assert.Equal("i dag 08:15 → i dag 09:15", n[0].Body);
        Assert.Equal("A → B, i dag 12:00", n[1].Body);
        Assert.Equal("104 Dansk · til tirs. 1. dec.", n[4].Body);

        // A new post once the board has been seen before.
        var two = Run(s, after, hw: [new Homework { Id = 7, Title = "Læs", Day = Mon.AddDays(1) }], msg: [new(10, "Rektor", "nu", "Tur", "")],
            b: [new Bulletin { Board = "x", Title = "Gammelt" }, new Bulletin { Board = "x", Title = "Nyt", Text = "Kom" }]);
        Assert.Equal(["Ny besked fra Rektor", "Nyt opslag: Nyt"], two.Select(x => x.Title));

        // Nothing new the time after.
        Assert.Empty(Run(s, after, hw: [new Homework { Id = 7, Title = "Læs", Day = Mon.AddDays(1) }], msg: [new(10, "Rektor", "nu", "Tur", "")]));
    }

    [Fact]
    public void Many_changes_become_one_notice()
    {
        var s = new Snapshot();
        Run(s, Enumerable.Range(1, 8).Select(i => Ev(i, $"104 Fag{i}", $"{7 + i}:00", $"{7 + i}:45")));
        var n = Assert.Single(Run(s, []));
        Assert.Equal("Viggo+: 8 ændringer", n.Title);
        Assert.Equal(6, n.Body.Split('\n').Length);
    }

    [Fact]
    public void Past_and_far_changes_are_ignored()
    {
        var s = new Snapshot();
        Run(s, [Ev(1, "104 Dansk", "06:00", "06:45"), Ev(2, "104 Tysk", "08:00", "09:00", day: Mon.AddDays(9))]);
        Assert.Empty(Run(s, []));
    }

    [Fact]
    public void Daily_notices_come_once()
    {
        var s = new Snapshot();
        var ev = new List<ViggoEvent> { Ev(1, "104 Dansk", "08:15", "09:45", "Lokale 3"), Ev(2, "Ida Holm (30/11)", "00:00", "23:59", kind: EventKind.Birthday) };
        var sch = new Schedule(ev, new Settings());
        var hw = new List<Homework> { new() { Id = 1, Title = "Læs", Group = "Dansk", Day = Mon.AddDays(1) } };
        var morning = Notices.Daily(s, sch, hw, new NoticeSettings(), Mon.AddHours(7.5));
        Assert.Equal(["🎂 Fødselsdag i dag", "God morgen ☀️"], morning.Select(n => n.Title));
        Assert.Equal("I dag: 1 punkt. Første: Dansk 08:15 (Lokale 3).", morning[1].Body);
        Assert.Empty(Notices.Daily(s, sch, hw, new NoticeSettings(), Mon.AddHours(9)));
        var evening = Notices.Daily(s, sch, hw, new NoticeSettings(), Mon.AddHours(20.5));
        Assert.Equal(["📚 Du har 1 lektie til i morgen", "I morgen 🌙"], evening.Select(n => n.Title));
        Assert.Equal("Dansk: Læs", evening[0].Body);
        Assert.Equal("I morgen: ingen timer. Lektier: Læs", evening[1].Body);
    }
}
