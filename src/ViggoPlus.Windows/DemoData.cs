using System;
using System.Collections.Generic;
using ViggoPlus.Core;

namespace ViggoPlus.Windows;

/// <summary>Made-up data for the README pictures (--shot ... --demo), the same as the Mac's DemoData.
/// No real account, names or schedule. Dates follow the fixed clock (--day, --at).</summary>
internal static class DemoData
{
    public static void Load(AppState s)
    {
        var today = Dk.Now.Date;
        int fromMonday = ((int)today.DayOfWeek + 6) % 7;
        DateTime At(int h, int m, int day = 0) => today.AddDays(day).AddHours(h).AddMinutes(m);
        int Mon(int i) => i - fromMonday;
        ViggoEvent Ev(int id, string name, int h, int m, int eh, int em, string room = "", EventKind kind = EventKind.Lesson, int day = 0) =>
            new() { Id = id, RawName = name, Start = At(h, m, day), End = At(eh, em, day), Room = room, Kind = kind };

        var events = new List<ViggoEvent>
        {
            Ev(1, "104 Dansk", 8, 35, 9, 35, "Klasse 2"),
            Ev(2, "104 Engelsk", 9, 55, 10, 55, "Klasse 2"),
            Ev(3, "104 Matematik", 11, 5, 12, 5, "Klasse 3"),
            new()
            {
                Id = 4, RawName = "104 Fysik", Start = At(13, 15), End = At(14, 15), Room = "Lab", Kind = EventKind.Lesson,
                Notes = "Vi laver forsøg med strøm og spænding. Husk lommeregner og hæftet fra sidst.\n\nSe videoen inden timen:\n• Ohms lov på 5 minutter\n• Opgave 4.1 til 4.3",
                Teachers = ["Maja Holm"], Groups = ["Fysik (Fys104)"],
                Links = ["https://www.youtube.com/watch?v=demo", "https://drive.google.com/file/d/demo/view"],
            },
            Ev(5, "104 Gymnastik", 14, 30, 16, 0, "Store hal"),
            Ev(10, "Aftensmad", 18, 0, 18, 30, "Spisesalen", EventKind.Routine),
            Ev(11, "Stilletime og oprydning på værelset", 18, 30, 19, 30, kind: EventKind.Routine),
            Ev(12, "Fællessamling og aflevering af telefon", 19, 30, 19, 50, kind: EventKind.Routine),
            Ev(13, "Alle på eget område", 21, 45, 22, 0, kind: EventKind.Routine),
            Ev(14, "Godnat kl. 22.15", 22, 15, 22, 30, kind: EventKind.Routine),
            new() { Id = 40, RawName = "Sofie Lund (06/11)", Start = At(0, 0), End = At(23, 59), Kind = EventKind.Birthday },
            Ev(50, "Dansk", 8, 35, 9, 35, "Klasse 2", day: Mon(1)), Ev(51, "Matematik", 9, 55, 10, 55, "Klasse 3", day: Mon(1)),
            Ev(52, "Engelsk", 11, 5, 12, 5, "Klasse 2", day: Mon(1)),
            Ev(54, "Fysik", 8, 35, 9, 35, "Lab", day: Mon(2)), Ev(55, "Tysk", 9, 55, 10, 55, "Klasse 2", day: Mon(2)),
            Ev(56, "Musik", 11, 5, 12, 5, "Musikhuset", day: Mon(2)),
            Ev(70, "Foredrag om ludomani og spil for alle elever", 16, 15, 17, 30, "Foredragssalen", EventKind.Event),
            Ev(71, "Temaeftermiddag og Galla", 13, 15, 22, 30, "Store hal", EventKind.Event, Mon(1)),
            Ev(72, "Musiklinje", 13, 15, 14, 45, "Musikhuset", day: Mon(2)),
            Ev(73, "Kor", 14, 0, 15, 0, "Musikhuset", day: Mon(2)),
            Ev(61, "Biologi", 8, 35, 9, 35, "Lab", day: Mon(3)), Ev(62, "Dansk", 9, 55, 10, 55, "Klasse 2", day: Mon(3)),
            Ev(63, "Medborgerskab", 11, 5, 12, 5, "Klasse 2", day: Mon(3)),
            Ev(60, "Kor", 13, 15, 14, 15, "Musikhuset", day: Mon(0)),
            Ev(20, "Fællessang", 8, 0, 8, 30, "Foredragssalen", day: 1),
            Ev(21, "Tysk", 8, 35, 9, 35, "Klasse 2", day: 1),
            Ev(22, "Historie", 9, 55, 10, 55, "Klasse 4", day: 1),
        };
        for (int d = 0; d < 5; d++)
        {
            events.Add(Ev(80 + d, "Middag", 12, 10, 13, 0, "Spisesalen", EventKind.Routine, Mon(d)));
            events.Add(Ev(90 + d, "Tjek af værelser", 13, 0, 13, 10, kind: EventKind.Routine, day: Mon(d)));
        }
        // The same lessons on Monday as today, when today is not Monday, so the week is full.
        if (fromMonday != 0)
            foreach (var (id, name, h, m, eh, em, room) in new[] { (100, "Dansk", 8, 35, 9, 35, "Klasse 2"), (101, "Engelsk", 9, 55, 10, 55, "Klasse 2"), (102, "Matematik", 11, 5, 12, 5, "Klasse 3") })
                events.Add(Ev(id, name, h, m, eh, em, room, day: Mon(0)));

        // Week items that fall on today would sit on top of today's lessons.
        var todays = new HashSet<int> { 1, 2, 3, 4, 5, 10, 11, 12, 13, 14, 40, 70 };
        events.RemoveAll(e => e.Start.Date == today && !todays.Contains(e.Id) && e.Kind != EventKind.Routine);

        var meals = new Dictionary<DateTime, MealDay> { [today] = new("Svampefrikadeller m/ris, svampesauce og broccoli", "Kold buffet") };
        var homework = new List<Homework>
        {
            new() { Id = 1, Title = "Læs kapitel 4", Group = "Dansk", Day = today.AddDays(1) },
            new() { Id = 2, Title = "Opgave 3.1 til 3.6", Group = "Matematik", Day = today.AddDays(2), Done = true },
        };
        var messages = new List<ViggoMessage>
        {
            new(1, "Kontoret", "2 timer siden", "Køkkenhold uge 46", ""),
            new(2, "Lærer", "I går 08:42", "Mandagsplan", ""),
        };
        var ida = new Friend { ViggoId = 2, Name = "Ida Hansen" };
        var noah = new Friend { ViggoId = 3, Name = "Noah Berg" };
        var friends = new List<(Friend, List<ViggoEvent>)>
        {
            (ida, [
                Ev(30, "Billedkunst", 8, 35, 10, 55, "Atelier"),
                Ev(31, "Engelsk", 11, 5, 12, 5, "Klasse 1"),
                Ev(32, "Biologi", 13, 15, 14, 15, "Lab"),
                Ev(33, "Musik", 15, 0, 16, 0, "Musikhuset"),
                Ev(34, "Dansk", 8, 35, 9, 35, "Klasse 1", day: 1),
            ]),
            (noah, [
                Ev(35, "Matematik", 8, 35, 9, 35, "Klasse 3"),
                Ev(36, "Idræt", 13, 15, 15, 0, "Store hal"),
            ]),
        };
        var settings = new Settings();
        settings.CustomItems.Add(new CustomItem { Title = "Træning", Start = 16 * 60 + 30, End = 17 * 60 + 30, Days = [2, 3, 4] });
        s.UseDemo(new Profile(1, "Alex Jensen", null), events, meals, homework, messages, 1, friends, settings, At(13, 38));
    }
}
