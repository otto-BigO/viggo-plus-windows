using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ViggoPlus.Core;

namespace ViggoPlus.Windows;

/// <summary>Everything the tray and the panel show, and the sync with Viggo. Lives on the UI thread.</summary>
internal sealed class AppState
{
    public Settings Settings { get; private set; }
    public ViggoClient Client { get; private set; }

    public List<ViggoEvent> Events { get; private set; } = [];
    public List<Homework> Homework { get; private set; } = [];
    public List<ViggoMessage> Messages { get; private set; } = [];
    public List<Bulletin> Bulletins { get; private set; } = [];
    public Dictionary<DateTime, MealDay> Meals { get; private set; } = [];
    public Profile? Profile { get; private set; }
    public int Unread { get; private set; }
    public int Questionnaires { get; private set; }
    public DateTime? LastSync { get; private set; }
    public bool Syncing { get; private set; }
    public bool NeedsLogin { get; private set; }
    public bool Offline { get; private set; }
    public string Status { get; private set; } = "";

    // Friends without login: the address book and the room overview, matched on groups.
    public List<Friend> Friends { get; private set; } = Friend.Load(AppPaths.Friends);
    public AddressBook Directory { get; private set; } = AddressBook.Empty;
    public Premises Premises { get; private set; } = Premises.Empty;
    private DateTime _directoryAt = DateTime.MinValue, _premisesAt = DateTime.MinValue;
    private readonly Dictionary<Guid, Schedule> _friendSchedules = [];

    /// <summary>Something changed: redraw the tray and the panel.</summary>
    public event Action? Changed;
    /// <summary>The session ran out (or there never was one) and logging in by itself did not work.</summary>
    public event Action<string?>? LoginNeeded;
    /// <summary>Something worth a notification.</summary>
    public event Action<Notice>? Notify;
    /// <summary>Auto-login progress for the panel ("UNI-Login", "SkoleIT" …), null when done.</summary>
    public event Action<string?>? LoginStage;

    private readonly Snapshot _snap = Snapshot.Load(AppPaths.Snapshot);
    private DateTime _lastAutoLogin = DateTime.MinValue;
    private bool _autoLoginRunning;

    private Schedule? _schedule;
    public Schedule Schedule => _schedule ??= new Schedule(Events, Settings, Meals);

    public AppState()
    {
        Settings = Settings.Load(AppPaths.Settings);
        ViggoEvent.OwnNames = Settings.LessonNames;
        var cookies = SessionStore.Load();
        Client = new ViggoClient(Settings.SchoolUrl, cookies);
        NeedsLogin = cookies.Count == 0;
        LoadCache();
        LoadFriendData();
    }

    // MARK: friends

    private void LoadFriendData()
    {
        try
        {
            if (File.Exists(AppPaths.AddressBook) && AddressBook.Parse(File.ReadAllText(AppPaths.AddressBook)) is { } d) Directory = d;
            if (File.Exists(AppPaths.Premises) && JsonSerializer.Deserialize<string[]>(File.ReadAllText(AppPaths.Premises)) is { } weeks)
                Premises = Premises.Parse(weeks);
        }
        catch (Exception ex) when (ex is IOException or JsonException or ViggoException) { Log.Error("Could not read friend data", ex); }
    }

    /// <summary>The address book every 6 hours, the room overview every 20 minutes (rooms change during the day).
    /// Only when there are friends, or <paramref name="directory"/> asks for the address book (to add one).</summary>
    public async Task SyncFriends(bool directory = false, bool force = false)
    {
        var c = Client;
        try
        {
            if ((directory || Friends.Count > 0) && (force || Directory.Members.Count == 0 || DateTime.Now - _directoryAt > TimeSpan.FromHours(6)))
            {
                var json = await c.FetchDirectory();
                if (AddressBook.Parse(json) is { } d)
                {
                    Directory = d;
                    _directoryAt = DateTime.Now;
                    File.WriteAllText(AppPaths.AddressBook, json);
                }
            }
            if ((Friends.Count > 0 || force) && (force || DateTime.Now - _premisesAt > TimeSpan.FromMinutes(20)))
            {
                var weeks = await c.FetchPremises(Dk.Now);
                Premises = Premises.Parse(weeks);
                _premisesAt = DateTime.Now;
                File.WriteAllText(AppPaths.Premises, JsonSerializer.Serialize(weeks));
            }
            _friendSchedules.Clear();
            Log.Info($"Friends: {Directory.Members.Count} in the address book, {Premises.Bookings.Count} bookings");
        }
        catch (Exception ex) when (ex is ViggoException or HttpRequestException or TaskCanceledException or IOException or JsonException)
        {
            Log.Info($"Friends: {ex.Message}");
        }
        Changed?.Invoke();
    }

    /// <summary>A friend's lessons as a schedule (built once per sync).</summary>
    public Schedule FriendSchedule(Friend f)
    {
        if (_friendSchedules.TryGetValue(f.Id, out var s)) return s;
        s = new Schedule(Premises.ScheduleFor(f.ViggoId, Directory), Settings);
        _friendSchedules[f.Id] = s;
        return s;
    }

    /// <summary>The friends counted in "Alle fri": the ones picked, all of them until you pick.</summary>
    public List<Friend> FreeGroup => Friends.Where(f => Settings.FreeGroup.Count == 0 || Settings.FreeGroup.Contains(f.Id)).ToList();

    public void ToggleFreeGroup(Friend f)
    {
        var ids = Settings.FreeGroup.Count == 0 ? Friends.Select(x => x.Id).ToList() : [.. Settings.FreeGroup];
        if (!ids.Remove(f.Id)) ids.Add(f.Id);
        // Keep at least one; an empty list means all.
        if (ids.Count > 0) { Settings.FreeGroup = ids; SaveSettings(); }
    }

    public string AddFriend(Member m)
    {
        if (m.Id == Profile?.Id) return "Det er dig selv";
        if (Friends.Any(f => f.ViggoId == m.Id)) return $"{m.FirstName} er allerede din ven";
        Friends.Add(new Friend { ViggoId = m.Id, Name = m.Name, Image = m.Image });
        SaveFriends();
        _ = SyncFriends(force: Premises.Bookings.Count == 0);
        return $"{m.FirstName} er tilføjet";
    }

    public void RemoveFriend(Friend f)
    {
        Friends.RemoveAll(x => x.Id == f.Id);
        _friendSchedules.Remove(f.Id);
        SaveFriends();
        Changed?.Invoke();
    }

    private void SaveFriends()
    {
        if (_demo) return;
        try { Friend.Save(AppPaths.Friends, Friends); }
        catch (IOException ex) { Log.Error("Could not save friends", ex); }
    }

    public void SaveSettings()
    {
        ViggoEvent.OwnNames = Settings.LessonNames;
        _schedule = null;
        if (_demo) return;
        try { Settings.Save(AppPaths.Settings); }
        catch (IOException ex) { Log.Error("Could not save settings", ex); }
        Changed?.Invoke();
    }

    /// <summary>A fresh login from the login window: use these cookies from now on.</summary>
    public async Task<bool> UseLogin(IEnumerable<Cookie> cookies)
    {
        var fresh = new ViggoClient(Settings.SchoolUrl, cookies);
        try
        {
            var p = await fresh.FetchProfile();
            Log.Info($"Logged in as {p.Id}");
        }
        catch (Exception ex) when (ex is NotLoggedInException or ViggoException or HttpRequestException or TaskCanceledException)
        {
            Log.Error("Login check failed", ex);
            fresh.Dispose();
            return false;
        }
        var old = Client;
        Client = fresh;
        old.Dispose();
        SessionStore.Save(fresh.AllCookies());
        NeedsLogin = false;
        await Sync();
        return true;
    }

    public void Logout()
    {
        SessionStore.Clear();
        var old = Client;
        Client = new ViggoClient(Settings.SchoolUrl);
        old.Dispose();
        Events = []; Homework = []; Meals = []; Profile = null; Unread = 0; Questionnaires = 0; LastSync = null;
        _schedule = null;
        try { File.Delete(AppPaths.Cache); } catch (IOException) { }
        NeedsLogin = true;
        Changed?.Invoke();
    }

    private int _syncGate;

    /// <summary>Fetches the schedule (1 week back, 4 ahead), homework, counts and the meal plan.</summary>
    public async Task Sync()
    {
        if (Interlocked.Exchange(ref _syncGate, 1) == 1) return;
        Syncing = true;
        Changed?.Invoke();
        try
        {
            var c = Client;
            var events = c.FetchEvents(-1, 4);
            var homework = c.FetchHomework();
            var counts = c.FetchCounts();
            var meals = c.FetchMealPosts();
            var messages = c.FetchMessages();
            var bulletins = c.FetchBulletins();
            Events = await events;
            Homework = await homework;
            (Unread, Questionnaires) = await counts;
            Meals = MealPlan.Parse(await meals, Dk.Now);
            Messages = await messages;
            List<Bulletin>? boards = null;
            try { boards = await bulletins; Bulletins = boards; }
            catch (Exception ex) when (ex is ViggoException or HttpRequestException) { Log.Info($"Boards: {ex.Message}"); }
            Profile = c.Profile ?? Profile;
            _schedule = null;
            LastSync = DateTime.Now;
            NeedsLogin = false;
            Offline = false;
            Status = "";
            SessionStore.Save(c.AllCookies());
            SaveCache();
            _schedule = null;
            if (Settings.Notifications)
            {
                foreach (var n in Notices.Changes(_snap, Schedule, Homework, Messages, boards, Settings.Notify, c.BaseUrl, Dk.Now)) Notify?.Invoke(n);
                SaveSnapshot();
            }
            Log.Info($"Synced: {Events.Count} events, {Homework.Count} homework, {Unread} unread");
            if (Friends.Count > 0) _ = SyncFriends();
        }
        catch (NotLoggedInException)
        {
            Log.Info("Not logged in");
            Interlocked.Exchange(ref _syncGate, 0);
            Syncing = false;
            if (await TryAutoLogin()) return;
            Status = "Ikke logget ind på Viggo";
            if (!NeedsLogin)
            {
                NeedsLogin = true;
                LoginNeeded?.Invoke(LastAutoLoginError);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            Offline = true;
            Status = "Offline. Viser det sidst hentede.";
            Log.Info($"Offline: {ex.Message}");
        }
        catch (ViggoException ex)
        {
            Status = $"Fejl: {ex.Message}";
            Log.Error("Sync failed", ex);
        }
        finally
        {
            Syncing = false;
            Interlocked.Exchange(ref _syncGate, 0);
            Changed?.Invoke();
        }
    }

    public string? LastAutoLoginError { get; private set; }

    /// <summary>Logs in by itself with the saved SkoleIT login. At most once every 10 minutes unless forced
    /// (a wrong password must not lock the account).</summary>
    public async Task<bool> TryAutoLogin(bool force = false, bool fresh = false)
    {
        if (!Settings.AutoLogin && !force) return false;
        if (_autoLoginRunning || LoginStore.Get() is not { } login) return false;
        if (!force && DateTime.Now - _lastAutoLogin < TimeSpan.FromMinutes(10)) return false;
        _lastAutoLogin = DateTime.Now;
        _autoLoginRunning = true;
        try
        {
            var walk = new AutoLogin(Settings.SchoolUrl, login.User, login.Pass, fresh: fresh);
            walk.Stage += s => LoginStage?.Invoke(s);
            var r = await walk.Run();
            LastAutoLoginError = r.Error;
            if (r.Ok && await UseLogin(r.Cookies!))
            {
                Log.Info("Logged in by itself");
                return true;
            }
            Log.Info($"Auto-login failed: {r.Error}");
            return false;
        }
        finally
        {
            _autoLoginRunning = false;
            LoginStage?.Invoke(null);
        }
    }

    /// <summary>Daily notices (birthdays, homework reminder, briefs). Called every minute.</summary>
    public void CheckDaily()
    {
        if (!Settings.Notifications || LastSync is null) return;
        var notes = Notices.Daily(_snap, Schedule, Homework, Settings.Notify, Dk.Now);
        if (notes.Count == 0) return;
        foreach (var n in notes) Notify?.Invoke(n);
        SaveSnapshot();
    }

    private void SaveSnapshot()
    {
        try { _snap.Save(AppPaths.Snapshot); }
        catch (IOException ex) { Log.Error("Could not save the snapshot", ex); }
    }

    /// <summary>Keeps the server session alive between syncs (every 4 minutes, like the Mac app).</summary>
    public async Task KeepAlive()
    {
        if (NeedsLogin) return;
        try { await Client.Ping(); }
        catch (NotLoggedInException) { await Sync(); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ViggoException) { }
    }

    /// <summary>Ticks homework at once, then tells Viggo. If Viggo says no, the tick goes back.</summary>
    public async Task ToggleHomework(Homework h)
    {
        bool want = !h.Done;
        h.Done = want;
        Changed?.Invoke();
        try
        {
            await Client.SetHomework(h.Id, want);
            Status = want ? "Markeret som færdig" : "Markeret som ikke færdig";
            SaveCache();
        }
        catch (Exception ex) when (ex is NotLoggedInException or ViggoException or HttpRequestException or TaskCanceledException)
        {
            h.Done = !want;
            Status = "Viggo sagde nej. Prøv igen.";
            Log.Error("Homework toggle failed", ex);
        }
        Changed?.Invoke();
    }

    // MARK: cache, so the panel has something to show at once and offline

    private sealed record CacheFile(List<ViggoEvent> Events, List<Homework> Homework, Dictionary<DateTime, MealDay> Meals,
        Profile? Profile, int Unread, int Questionnaires, DateTime? LastSync);

    private void SaveCache()
    {
        try
        {
            File.WriteAllBytes(AppPaths.Cache, JsonSerializer.SerializeToUtf8Bytes(
                new CacheFile(Events, Homework, Meals, Profile, Unread, Questionnaires, LastSync)));
        }
        catch (IOException ex) { Log.Error("Could not save the cache", ex); }
    }

    private bool _demo;

    /// <summary>For the README pictures (--demo): made-up account, schedule and friends with default settings.
    /// Nothing is saved and nothing is fetched.</summary>
    public void UseDemo(Profile profile, List<ViggoEvent> events, Dictionary<DateTime, MealDay> meals, List<Homework> homework,
        List<ViggoMessage> messages, int unread, List<(Friend Friend, List<ViggoEvent> Events)> friends, Settings settings, DateTime lastSync)
    {
        _demo = true;
        Settings = settings;
        ViggoEvent.OwnNames = settings.LessonNames;
        Profile = profile;
        Events = events.OrderBy(e => e.Start).ToList();
        Meals = meals;
        Homework = homework;
        Messages = messages;
        Unread = unread;
        Questionnaires = 0;
        Friends = friends.Select(f => f.Friend).ToList();
        _friendSchedules.Clear();
        foreach (var (f, evs) in friends) _friendSchedules[f.Id] = new Schedule(evs, settings);
        LastSync = lastSync;
        NeedsLogin = false;
        Offline = false;
        _schedule = null;
    }

    /// <summary>For --shot: show a saved GetEventItems answer instead of the cache.</summary>
    public void UseEvents(IEnumerable<string> jsonFiles)
    {
        Events = jsonFiles.SelectMany(f => Parser.Events(File.ReadAllText(f))).GroupBy(e => e.Key).Select(g => g.Last()).OrderBy(e => e.Start).ToList();
        NeedsLogin = false;
        _schedule = null;
    }

    private void LoadCache()
    {
        try
        {
            if (!File.Exists(AppPaths.Cache)) return;
            var c = JsonSerializer.Deserialize<CacheFile>(File.ReadAllBytes(AppPaths.Cache));
            if (c is null) return;
            Events = c.Events ?? []; Homework = c.Homework ?? []; Meals = c.Meals ?? [];
            Profile = c.Profile; Unread = c.Unread; Questionnaires = c.Questionnaires; LastSync = c.LastSync;
        }
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException)
        {
            Log.Error("Could not read the cache", ex);
        }
    }
}
