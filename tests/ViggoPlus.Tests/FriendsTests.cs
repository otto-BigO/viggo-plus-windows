using ViggoPlus.Core;
using Xunit;

namespace ViggoPlus.Tests;

public class FriendsTests
{
    // Made-up people: the real address book stays out of git.
    private const string Book = """
        {"Users":[
          {"Id":1,"Name":"Ida Holm","Image":"/img/1.jpg","Type":"Elev","Grade":"103","ProfileValue":"Hus: Pigegangen;*; Værelse: P4"},
          {"Id":2,"Name":"Ida Berg","Image":"","Type":"Elev","Grade":"104"},
          {"Id":3,"Name":"Karl Holm","Image":null,"Type":"Elev","Grade":"103"},
          {"Id":4,"Name":"Lone Lærer","Type":"Medarbejder","Grade":""}
        ],
        "Groups":[
          {"Id":100,"Name":"Linjefag: Musik","UsersIds":[1,3]},
          {"Id":101,"Name":"Linjefag: Musik-hold2","UsersIds":[1]},
          {"Id":200,"Name":"10.4 Dansk","UsersIds":[2]}
        ]}
        """;

    private static string Booking(int id, int group, int teacher, string name, string from, string to) =>
        "{\"id\":" + id + ",\"name\":\"" + name + "\",\"start\":\"2026-11-27T" + from + ":00+01:00\",\"end\":\"2026-11-27T" + to
        + ":00+01:00\",\"type\":\"\",\"elementType\":0,\"groups\":[{\"id\":" + group + "}],\"usersWithSubstitutes\":[{\"user\":{\"id\":" + teacher + "}}]}";

    [Fact]
    public void ParsesTheAddressBook()
    {
        var d = AddressBook.Parse(Book)!;
        Assert.Equal(4, d.Members.Count);
        Assert.Equal("10.3", d.Member(1)!.ClassName);
        Assert.Null(d.Member(2)!.Image);
        Assert.False(d.Member(4)!.IsStudent);
        Assert.Equal([100, 101], d.GroupIds(1).Order());
        Assert.Equal("10.3 · Musik · Pigegangen P4", d.Summary(d.Member(1)!));
        Assert.Equal("10.4", d.Summary(d.Member(2)!));
    }

    [Fact]
    public void NotTheAddressBookIsNull()
    {
        Assert.Null(AddressBook.Parse("<html>login</html>"));
        Assert.Null(AddressBook.Parse("""{"Users":[]}"""));
    }

    [Fact]
    public void SearchesStudentsByTheStartOfNames()
    {
        var d = AddressBook.Parse(Book)!;
        Assert.Equal(["Ida Berg", "Ida Holm"], d.SearchStudents("ida").Select(m => m.Name));
        Assert.Equal(["Ida Holm"], d.SearchStudents("ida h").Select(m => m.Name));
        Assert.Equal(["Ida Holm", "Karl Holm"], d.SearchStudents("holm").Select(m => m.Name));
        Assert.Empty(d.SearchStudents("lone"));   // staff are not friends
        Assert.Empty(d.SearchStudents("i"));      // two letters at least
    }

    [Fact]
    public void FindsAFriendsLessonsInTheRoomOverview()
    {
        var d = AddressBook.Parse(Book)!;
        var week = "[" + string.Join(",", Booking(1, 100, 4, "Musiklinje", "08:35", "10:35"), Booking(2, 200, 4, "Dansk", "10:55", "11:55")) + "]";
        var p = Premises.Parse([week, week]);   // the same booking twice counts once
        Assert.Equal(2, p.Bookings.Count);
        Assert.Equal(["Musiklinje"], p.ScheduleFor(1, d).Select(e => e.Title));
        Assert.Equal(["Dansk"], p.ScheduleFor(2, d).Select(e => e.Title));
        Assert.Equal(2, p.ScheduleFor(4, d).Count);   // the teacher is on both
    }

    [Fact]
    public void FriendStatusSaysWhatTheyHave()
    {
        var s = new Schedule([H.E("Dansk", "10:55", "11:55")], new Settings());
        Assert.Equal(("Fri til 10:55", true), s.FriendStatus(H.At("10:00")));
        Assert.Equal(("Dansk til 11:55", false), s.FriendStatus(H.At("11:00")));
        Assert.Equal(("Fri", true), s.FriendStatus(H.At("12:00")));
    }

    [Fact]
    public void FreeTogetherIsWhenNeitherHasALesson()
    {
        var me = new Schedule([H.E("Matematik", "08:00", "10:00"), H.E("Engelsk", "13:00", "15:00")], new Settings());
        var friend = new[] { H.E("Dansk", "10:00", "11:00"), H.E("Fysik", "11:10", "12:00") };
        var gaps = me.FreeTogether([friend], H.At("07:30"));
        // 11:00 to 11:10 is under 15 minutes and does not count.
        Assert.Equal([(H.At("12:00"), H.At("13:00")), (H.At("15:00"), H.At("18:00"))], gaps);
        Assert.Empty(me.FreeTogether([friend], H.At("18:30")));
        Assert.Equal([(H.At("16:00"), H.At("18:00"))], me.FreeTogether([friend], H.At("16:00")));
    }
}

public class WeekGridTests
{
    [Fact]
    public void OverlappingItemsGetLanes()
    {
        var a = H.E("Studievejledning", "08:35", "12:05", EventKind.Event);
        var b = H.E("Teaterlinjen", "08:35", "10:35");
        var c = H.E("Projekt", "10:55", "11:55");
        var d = H.E("Gymnastik", "13:00", "15:00");
        var laid = Schedule.Lanes([b, d, c, a]).ToDictionary(x => x.E.Title, x => (x.Lane, x.Lanes));
        Assert.Equal((0, 2), laid["Studievejledning"]);   // the longer one first
        Assert.Equal((1, 2), laid["Teaterlinjen"]);
        Assert.Equal((1, 2), laid["Projekt"]);            // reuses the free lane
        Assert.Equal((0, 1), laid["Gymnastik"]);
    }

    [Fact]
    public void HoursCoverTheDayAtLeast8To16()
    {
        Assert.Equal((8, 16), Schedule.GridHours([]));
        Assert.Equal((7, 22), Schedule.GridHours([H.R("Morgenmad", "07:00", "07:30"), H.R("Godnat", "21:30", "21:45")]));
    }

    [Fact]
    public void WeekItemsHaveTheWholeDay()
    {
        var s = new Schedule([H.E("Dansk", "10:55", "11:55"), H.R("Morgenmad", "07:00", "07:30"), H.R("Aftensmad", "18:00", "18:30")], new Settings());
        Assert.Equal(["Morgenmad", "Dansk", "Aftensmad"], s.WeekItems(H.At("00:00")).Select(e => e.Title));
    }
}
