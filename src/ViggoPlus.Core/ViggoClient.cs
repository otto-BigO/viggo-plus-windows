using System.Net;

namespace ViggoPlus.Core;

/// <summary>Talks to Viggo the way the website does: plain HTTP with the session cookie.
/// One client per account, so a friend's cookies never mix with yours.</summary>
public sealed class ViggoClient : IDisposable
{
    public const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36 Edg/140.0.0.0 ViggoPlus/1.0";

    private readonly HttpClient _http;
    public CookieContainer Cookies { get; }
    public Uri Base { get; }
    public string BaseUrl => Base.GetLeftPart(UriPartial.Authority);
    public Profile? Profile { get; private set; }

    public ViggoClient(string baseUrl, IEnumerable<Cookie>? cookies = null, HttpMessageHandler? handler = null)
    {
        Base = new Uri(baseUrl.TrimEnd('/') + "/");
        Cookies = new CookieContainer();
        foreach (var c in cookies ?? []) AddCookie(c);
        handler ??= new SocketsHttpHandler
        {
            CookieContainer = Cookies,
            UseCookies = true,
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.All,
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
    }

    public void AddCookie(Cookie c)
    {
        try { Cookies.Add(c); }
        catch (CookieException) { }
    }

    /// <summary>Every cookie this client holds, to save the session.</summary>
    public IReadOnlyList<Cookie> AllCookies() => Cookies.GetAllCookies().ToList();

    private static bool IsLoginPage(HttpResponseMessage r) =>
        r.RequestMessage?.RequestUri?.AbsolutePath.Contains("/account", StringComparison.OrdinalIgnoreCase) == true;

    private async Task<string> Get(string path, CancellationToken ct = default)
    {
        using var r = await _http.GetAsync(new Uri(Base, path.TrimStart('/')), ct).ConfigureAwait(false);
        if (IsLoginPage(r)) throw new NotLoggedInException();
        if (!r.IsSuccessStatusCode) throw new ViggoException($"HTTP {(int)r.StatusCode}");
        return await r.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    /// <summary>For pages not covered below (diagnostics).</summary>
    public Task<string> GetPage(string path, CancellationToken ct = default) => Get(path, ct);

    /// <summary>The address book: everyone at the school and the groups they are in (JSON).</summary>
    public Task<string> FetchDirectory(CancellationToken ct = default) => Get("/Shared/Search/GetautocompleteData", ct);

    /// <summary>The room overview for this week and next (two JSON lists), for friends' lessons.</summary>
    public async Task<string[]> FetchPremises(DateTime now, CancellationToken ct = default)
    {
        var monday = Dk.MondayOf(now);
        return await Task.WhenAll(Get(Premises.Path(monday), ct), Get(Premises.Path(monday.AddDays(7)), ct)).ConfigureAwait(false);
    }

    /// <summary>Keeps the server session alive.</summary>
    public Task Ping(CancellationToken ct = default) => Get("/Basic/Ping", ct);

    public async Task<Profile> FetchProfile(CancellationToken ct = default)
    {
        var html = await Get("/Basic/HomeworkAndAssignment", ct).ConfigureAwait(false);
        Profile = Parser.Profile(html) ?? throw new NotLoggedInException();
        return Profile;
    }

    /// <summary>Unread messages and questionnaires waiting for you.</summary>
    public async Task<(int Unread, int Questionnaires)> FetchCounts(CancellationToken ct = default)
    {
        var widget = Get("/Basic/Message/HomeWidget?show=20&ajax=1", ct);
        var front = Get("/", ct);
        return (Parser.Unread(await widget.ConfigureAwait(false)), Parser.Questionnaires(await front.ConfigureAwait(false)));
    }

    /// <summary>Same as ticking "Gennemført" on Viggo.</summary>
    public async Task SetHomework(int id, bool done, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, new Uri(Base, $"Basic/HomeworkAndAssignment/SaveStatusChange/{id}?status={(done ? 1 : 0)}"));
        req.Headers.Add("X-Requested-With", "XMLHttpRequest");
        req.Content = new StringContent("");
        using var r = await _http.SendAsync(req, ct).ConfigureAwait(false);
        if (IsLoginPage(r)) throw new NotLoggedInException();
        if (!r.IsSuccessStatusCode) throw new ViggoException($"HTTP {(int)r.StatusCode}");
    }

    /// <summary>Week offsets from this week's Monday. One request per week (type=month returns nothing),
    /// six at a time so Viggo doesn't get the whole year at once.</summary>
    public async Task<List<ViggoEvent>> FetchEvents(int fromWeek, int toWeek, CancellationToken ct = default)
    {
        var monday = Dk.MondayOf(Dk.Now);
        using var gate = new SemaphoreSlim(6);
        var tasks = Enumerable.Range(fromWeek, toWeek - fromWeek + 1).Select(async w =>
        {
            var m = monday.AddDays(7 * w);
            string s = Dk.Ymd(m), e = Dk.Ymd(m.AddDays(6));
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var json = await Get($"/Shared/Events/GetEventItems?target=YourSchedule&date={s}&type=week&startDate={s}&endDate={e}", ct).ConfigureAwait(false);
                // Anything but the JSON list is Viggo's login page.
                try { return Parser.Events(json); }
                catch (ViggoException) { throw new NotLoggedInException(); }
            }
            finally { gate.Release(); }
        }).ToList();
        var weeks = await Task.WhenAll(tasks).ConfigureAwait(false);
        var all = new Dictionary<string, ViggoEvent>();
        foreach (var ev in weeks.SelectMany(x => x)) all[ev.Key] = ev;
        return all.Values.OrderBy(e => e.Start).ToList();
    }

    /// <summary>Homework for this week and the two after (the page shows about two weeks from the date).</summary>
    public async Task<List<Homework>> FetchHomework(CancellationToken ct = default)
    {
        var d0 = Dk.MondayOf(Dk.Now);
        var d1 = d0.AddDays(14);
        var a = Get($"/Basic/HomeworkAndAssignment/?date={Dk.Ymd(d0)}", ct);
        var b = Get($"/Basic/HomeworkAndAssignment/?date={Dk.Ymd(d1)}", ct);
        var pages = new[] { (await a.ConfigureAwait(false), d0), (await b.ConfigureAwait(false), d1) };
        var all = new Dictionary<int, Homework>();
        for (int i = 0; i < pages.Length; i++)
        {
            var (html, d) = pages[i];
            if (!html.Contains("homework-data")) throw new NotLoggedInException();
            if (i == 0 && Parser.Profile(html) is { } p) Profile = p;
            foreach (var h in Parser.Homework(html, d)) all[h.Id] = h;
        }
        return all.Values.OrderBy(h => h.Due).ToList();
    }

    public async Task<List<ViggoMessage>> FetchMessages(CancellationToken ct = default) =>
        Parser.Messages(await Get("/Basic/Message/Folder/13?ajax=1", ct).ConfigureAwait(false));

    /// <summary>The student and parent boards shown on Viggo's front page.</summary>
    public async Task<List<Bulletin>> FetchBulletins(CancellationToken ct = default)
    {
        var s = Get("/Basic/BulletinBoard/HomeWidget?show=9&userType=28&ajax=1", ct);
        var p = Get("/Basic/BulletinBoard/HomeWidget?show=9&userType=29&ajax=1", ct);
        return [.. Parser.Bulletins(await s.ConfigureAwait(false)), .. Parser.Bulletins(await p.ConfigureAwait(false))];
    }

    /// <summary>Meal plan posts from the student board, also older ones taken down from the front page.</summary>
    public async Task<List<Bulletin>> FetchMealPosts(CancellationToken ct = default)
    {
        var all = new List<Bulletin>();
        foreach (var path in new[] { "/Basic/BulletinBoard/HomeWidget?show=60&userType=28&ajax=1", "/Basic/BulletinBoard/GetOldBulletins/?useTypsId=28" })
        {
            try { all.AddRange(Parser.Bulletins(await Get(path, ct).ConfigureAwait(false))); }
            catch (Exception ex) when (ex is ViggoException or HttpRequestException or TaskCanceledException) { }
        }
        return all.Where(MealPlan.IsMealPost).ToList();
    }

    public void Dispose() => _http.Dispose();
}
