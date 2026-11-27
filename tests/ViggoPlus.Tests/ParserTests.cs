using ViggoPlus.Core;

namespace ViggoPlus.Tests;

/// <summary>Made-up pages in Viggo's exact markup (no real names).</summary>
public class ParserTests
{
    private const string EventsJson = """
    [
      {"id":1,"name":"104 Dansk","start":"2026-11-27T07:15:00Z","end":"2026-11-27T08:45:00Z","premises":" Lokale 3 ",
       "description":"<p>Læs side 4&#x2013;9</p><p>Se <a href=\"https://youtu.be/abc?t=1&amp;x=2\">video</a></p>","elementType":0,"type":"event",
       "usersWithSubstitutes":[{"user":{"fullName":"Lærer Et"}},{"user":{"fullName":""}}],
       "groups":[{"name":"104","description":"104"},{"name":"MU","description":"Musik"}]},
      {"id":2,"name":"Middag","start":"2026-11-27T11:10:00Z","end":"2026-11-27T12:00:00Z","elementType":0},
      {"id":3,"name":"Julemiddag","start":"2026-12-18T17:00:00Z","end":"2026-12-18T20:00:00Z","elementType":1},
      {"id":4,"name":"Alex Jensen (27/11)","start":"2026-11-26T23:00:00Z","end":"2026-11-27T22:59:00Z","type":"birthday"},
      {"id":5,"name":"X - 7.00 - 8.00 Morgenvagt","start":"2026-11-27T06:00:00Z","end":"2026-11-27T07:00:00Z","type":"guard"},
      {"id":6,"name":"Politikdag","start":"2026-11-27T09:00:00+01:00","end":"2026-11-27T12:00:00+01:00","elementType":1},
      {"id":"bad","name":"skip"},
      {"id":7,"name":"Aflevering af telefon","start":"2026-11-27T21:00:00Z","end":"2026-11-27T21:10:00Z","elementType":1}
    ]
    """;

    [Fact]
    public void Events_kinds_times_and_fields()
    {
        var ev = Parser.Events(EventsJson).ToDictionary(e => e.Id);
        Assert.Equal(7, ev.Count);
        var d = ev[1];
        Assert.Equal(EventKind.Lesson, d.Kind);
        Assert.Equal(new DateTime(2026, 11, 27, 8, 15, 0), d.Start);   // UTC to Copenhagen (winter, +1)
        Assert.Equal("Lokale 3", d.Room);
        Assert.Equal("Læs side 4–9\nSe video", d.Notes);
        Assert.Equal(["https://youtu.be/abc?t=1&x=2"], d.Links);
        Assert.Equal(["Lærer Et"], d.Teachers);
        Assert.Equal(["104", "MU (Musik)"], d.Groups);
        Assert.Equal("Dansk", d.Title);
        Assert.Equal(EventKind.Routine, ev[2].Kind);
        Assert.Equal(EventKind.Event, ev[3].Kind);        // "Julemiddag" is not Middag
        Assert.Equal(EventKind.Birthday, ev[4].Kind);
        Assert.Equal("Alex Jensen", ev[4].BirthdayName);
        Assert.Equal(EventKind.Duty, ev[5].Kind);
        Assert.Equal(new DateTime(2026, 11, 27, 9, 0, 0), ev[6].Start);
        Assert.Equal(EventKind.Routine, ev[7].Kind);
    }

    [Fact]
    public void Events_login_page_is_an_error()
    {
        Assert.Throws<ViggoException>(() => Parser.Events("<!DOCTYPE html><html>Log ind</html>"));
        Assert.Throws<ViggoException>(() => Parser.Events("{\"a\":1}"));
    }

    [Theory]
    [InlineData("Morgenmad", true)]
    [InlineData("Tjek af værelser", true)]
    [InlineData("Alle på eget område", true)]
    [InlineData("Hovedrengøring af værelser", true)]
    [InlineData("Temaeftermiddag og Galla", false)]
    [InlineData("Deadline for aflevering af jobopslag", false)]
    [InlineData("Julemiddag", false)]
    public void Routines(string name, bool routine) => Assert.Equal(routine, Parser.IsRoutine(name.ToLowerInvariant()));

    [Fact]
    public void Titles()
    {
        ViggoEvent Ev(string n, EventKind k = EventKind.Lesson) => new() { Id = 1, RawName = n, Kind = k, Start = DateTime.Today, End = DateTime.Today };
        Assert.Equal("BE10 · Projekt", Ev("BE10 Projekt").Title);
        Assert.Equal("Tysk", Ev("104 Tysk").Title);
        Assert.Equal("104 Tysk", Ev("104 Tysk", EventKind.Event).Title);
        Assert.Equal("På område", Ev("Alle på eget område", EventKind.Routine).ShortTitle);
        Assert.Equal("Værelsestjek", Ev("Tjek af værelser", EventKind.Routine).ShortTitle);
        Assert.Equal("En meget lang titel p…", Ev("En meget lang titel på en lektion").BarTitle);
    }

    private const string HomeworkHtml = """
    <div class="user"><img src="https://cdn.viggo.dk/x/users/1/small/a.jpg?" /> <a href="/Basic/Users/Details/42">Alex J&#xF8;rgensen</a></div>
    <div class="homework-data"><div class="week"><h5>Uge 49</h5>
    <div><p><span>Mandag</span> <small>30. Nov</small></p>
      <ul class="list-icons"><li><i class="flaticon-homework"></i><a href="/Basic/HomeworkAndAssignment/Details/901/">
        <strong>Læs kapitel 3</strong><small> <i class="flaticon-group"></i>104 Dansk</small>
        <p> 08:15 - 09:45</p><div class="text-auto-hide"><div class="content"><p>Side 10&#x2013;20</p></div></div>
        <small class="fix-height muted">Lærer Et</small></a><a class="ajax-toggle on" href="#"></a></li>
      <li><i class="flaticon-homework"></i><a href="/Basic/HomeworkAndAssignment/Details/902/"><strong>Opgave</strong>
        <div class="content">.</div></div></a><a class="ajax-toggle" href="#"></a></li></ul></div>
    <div class="empty"><p><span>S&#xF8;ndag</span> <small>3. Jan</small></p><ul class="list-icons">
      <li><i class="flaticon-homework"></i><a href="/Basic/HomeworkAndAssignment/Details/903/"><strong>Nytår</strong></a></li></ul></div>
    """;

    [Fact]
    public void Homework_items_dates_and_done()
    {
        var hw = Parser.Homework(HomeworkHtml, new DateTime(2026, 11, 30)).ToDictionary(h => h.Id);
        Assert.Equal(3, hw.Count);
        var a = hw[901];
        Assert.Equal("Læs kapitel 3", a.Title);
        Assert.Equal("104 Dansk", a.Group);
        Assert.Equal(new DateTime(2026, 11, 30, 8, 15, 0), a.Start);
        Assert.Equal(new DateTime(2026, 11, 30, 9, 45, 0), a.End);
        Assert.Equal("Side 10–20", a.Notes);
        Assert.Equal("Lærer Et", a.Author);
        Assert.True(a.Done);
        Assert.False(hw[902].Done);
        Assert.Equal("", hw[902].Notes);
        Assert.Equal(new DateTime(2027, 1, 3), hw[903].Day);   // January after November is next year
        Assert.Equal(new Profile(42, "Alex Jørgensen", "https://cdn.viggo.dk/x/users/1/small/a.jpg?"), Parser.Profile(HomeworkHtml));
    }

    [Fact]
    public void Messages_and_counts()
    {
        const string html = """
        <li id="tree-item-message-id-77" class=""><a href="/Basic/Message/Details/13/77/?ajax=1">
          <div><div>Lærer Et</div><small>I g&#xE5;r 14:37</small></div>
          <div class="h" data-qa="Tur">Tur</div>
          <div>Husk madpakke &amp; vand</div></a></li>
        <li id="tree-item-message-id-78"><div class="h">Andet</div></li>
        """;
        var m = Parser.Messages(html);
        Assert.Equal(new ViggoMessage(77, "Lærer Et", "I går 14:37", "Tur", "Husk madpakke & vand"), m[0]);
        Assert.Equal(78, m[1].Id);
        Assert.Equal(2, Parser.Unread("""<a href="/Basic/Message/Details/13/5/">a</a><a href="/Basic/Message/Details/5">b</a><a href="/Basic/Message/Details/6">"""));
        Assert.Equal(3, Parser.Questionnaires("<p>Du har 3 spørgeskemaer</p>"));
        Assert.Equal(0, Parser.Questionnaires("<p>Hej</p>"));
    }

    [Fact]
    public void Bulletins_and_meal_plan()
    {
        const string html = """
        <h4><i class="flaticon-board"></i>[Elever 26/27] <small>Opslagstavle</small></h4>
        <li><a href="/Basic/Users/Details/9" class="hinted">Køkkenet
            <small>
        1. nov 2026 06:05                    </small><span class="hint"><img src="x.jpg" /></span></a>
          <div style="background-color: #fbf8d1"><p class="h"><strong>Madplan uge 45</strong></p>
          <div><div class="text-auto-hide"><div class="content"><p>Mandag - Svampefrikadeller m/ris og kl. 18 kold buffet</p><p>Tirsdag: Pasta m/salat og kold buffet</p><p>Onsdag – Suppe</p></div></div></div></div></li>
        """;
        var b = Assert.Single(Parser.Bulletins(html));
        Assert.Equal("[Elever 26/27]", b.Board);
        Assert.Equal("Køkkenet", b.Author);
        Assert.Equal("1. nov 2026 06:05", b.When);
        Assert.Equal("#fbf8d1", b.ColorHex);

        var meals = MealPlan.Parse([b], new DateTime(2026, 11, 1, 12, 0, 0));
        Assert.Equal(new MealDay("Svampefrikadeller m/ris", "Kold buffet"), meals[new DateTime(2026, 11, 2)]);
        Assert.Equal(new MealDay("Pasta m/salat", "Kold buffet"), meals[new DateTime(2026, 11, 3)]);
        Assert.Equal(new MealDay("Suppe", null), meals[new DateTime(2026, 11, 4)]);
    }

    [Fact]
    public void Meal_plan_without_week_number_uses_the_week_after_a_sunday_post()
    {
        var b = new Bulletin { Board = "x", Title = "Madplan", When = "15. nov 2026 08:00", Text = "Mandag - Fisk" };
        Assert.Equal("Fisk", MealPlan.Parse([b], new DateTime(2026, 11, 15)).Single(kv => kv.Key == new DateTime(2026, 11, 16)).Value.Lunch);
    }

    [Fact]
    public void Html_helpers()
    {
        Assert.Equal("æ & ø – <>", "&#230; &amp; &#xF8; &ndash; &lt;&gt;".HtmlDecoded().Replace("&ndash;", "–"));
        Assert.Equal("• a\n• b\nc", "<ul><li>a</li><li>b</li></ul><p>c</p>".StrippedHtml());
        Assert.Equal("24:00", Dk.Until(new DateTime(2026, 11, 27, 22, 0, 0), new DateTime(2026, 11, 28)));
        Assert.Equal("23:00", Dk.Until(new DateTime(2026, 11, 27, 22, 0, 0), new DateTime(2026, 11, 27, 23, 0, 0)));
        Assert.Equal("1 t 10 min", Dk.Minutes(70));
    }
}
