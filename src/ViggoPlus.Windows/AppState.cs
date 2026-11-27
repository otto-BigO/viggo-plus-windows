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
    public Settings Settings { get; }
    public ViggoClient Client { get; private set; }

    public List<ViggoEvent> Events { get; private set; } = [];
    public List<Homework> Homework { get; private set; } = [];
    public Dictionary<DateTime, MealDay> Meals { get; private set; } = [];
    public Profile? Profile { get; private set; }
    public int Unread { get; private set; }
    public int Questionnaires { get; private set; }
    public DateTime? LastSync { get; private set; }
    public bool Syncing { get; private set; }
    public bool NeedsLogin { get; private set; }
    public bool Offline { get; private set; }
    public string Status { get; private set; } = "";

    /// <summary>Something changed: redraw the tray and the panel.</summary>
    public event Action? Changed;
    /// <summary>The session ran out (or there never was one).</summary>
    public event Action? LoginNeeded;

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
    }

    public void SaveSettings()
    {
        ViggoEvent.OwnNames = Settings.LessonNames;
        _schedule = null;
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
            Events = await events;
            Homework = await homework;
            (Unread, Questionnaires) = await counts;
            Meals = MealPlan.Parse(await meals, Dk.Now);
            Profile = c.Profile ?? Profile;
            _schedule = null;
            LastSync = DateTime.Now;
            NeedsLogin = false;
            Offline = false;
            Status = "";
            SessionStore.Save(c.AllCookies());
            SaveCache();
            Log.Info($"Synced: {Events.Count} events, {Homework.Count} homework, {Unread} unread");
        }
        catch (NotLoggedInException)
        {
            Status = "Ikke logget ind på Viggo";
            if (!NeedsLogin)
            {
                NeedsLogin = true;
                Log.Info("Not logged in");
                LoginNeeded?.Invoke();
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
