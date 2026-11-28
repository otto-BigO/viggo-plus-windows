using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Velopack;
using Velopack.Sources;
using ViggoPlus.Core;

namespace ViggoPlus.Windows;

/// <summary>Updates from the GitHub releases, like the Mac's Updater: checks at most every 6 hours, downloads
/// in the background and installs once nobody has used the PC for 5 minutes. Velopack does the swapping.
/// Only the installed copy updates; one run from a folder (C:\dev) just says so.</summary>
internal sealed class Updater
{
    public const string Repo = "https://github.com/otto-BigO/viggo-plus-windows";
    public const string InstallUrl = "viggoplus:update";
    public static Updater Shared { get; } = new();

    private readonly UpdateManager _mgr = new(new GithubSource(Repo, null, false));
    private DateTime _lastCheck = DateTime.MinValue;
    private DispatcherTimer? _idle;
    private VelopackAsset? _ready;
    private string? _told;
    private bool _busy;

    public Action<Notice>? Post { get; set; }
    public Func<Settings>? Settings { get; set; }
    public event Action? Changed;

    public string LastResult { get; private set; } = "";
    public string? ReadyVersion => _ready?.Version.ToString();
    public bool Installed => _mgr.IsInstalled;
    public string Current => _mgr.CurrentVersion?.ToString() ?? typeof(Updater).Assembly.GetName().Version?.ToString(3) ?? "0";

    private static string PendingFile => Path.Combine(AppPaths.Local, "updated.json");
    private sealed record Pending(string Version, string[] Notes);

    /// <summary>Called on start and from the sync timer.</summary>
    public void CheckIfDue()
    {
        if (Settings?.Invoke().AutoUpdate != true || !Installed || DateTime.Now - _lastCheck < TimeSpan.FromHours(6)) return;
        _ = Check(manual: false);
    }

    public async Task Check(bool manual)
    {
        if (!Installed)
        {
            LastResult = "Opdateringer virker kun i den installerede version";
            Changed?.Invoke();
            return;
        }
        if (_busy) return;
        _busy = true;
        _lastCheck = DateTime.Now;
        try
        {
            if (manual) { LastResult = "Tjekker …"; Changed?.Invoke(); }
            var info = await _mgr.CheckForUpdatesAsync();
            if (info is null)
            {
                LastResult = manual ? $"Du har den nyeste version ({Current})" : "";
                return;
            }
            var asset = info.TargetFullRelease;
            var v = asset.Version.ToString();
            if (_ready?.Version.ToString() != v)
            {
                LastResult = $"Henter version {v} …";
                Changed?.Invoke();
                await _mgr.DownloadUpdatesAsync(info);
                _ready = asset;
                Log.Info($"Update {v} downloaded");
            }
            LastResult = $"Version {v} er klar";
            if (!manual && Settings?.Invoke().AutoInstall == true) InstallWhenIdle();
            else if (_told != v)
            {
                _told = v;
                var notes = UpdateNotes.Highlights(asset.NotesMarkdown);
                Post?.Invoke(new Notice($"Viggo+ {v} er klar", notes.Count > 0 ? string.Join(", ", notes) + ". Klik for at installere." : "Klik for at installere.", InstallUrl));
            }
        }
        catch (Exception ex)
        {
            Log.Error("Update check", ex);
            LastResult = manual ? "Kunne ikke tjekke for opdateringer" : "";
        }
        finally
        {
            _busy = false;
            Changed?.Invoke();
        }
    }

    /// <summary>Waits until the keyboard and mouse have been still for 5 minutes, then installs.</summary>
    private void InstallWhenIdle()
    {
        if (_idle is not null) return;
        LastResult = $"Version {ReadyVersion} installeres, når pc'en ikke bruges";
        _idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _idle.Tick += (_, _) =>
        {
            if (_ready is null || Settings?.Invoke().AutoInstall != true) { _idle.Stop(); _idle = null; return; }
            if (IdleSeconds() >= 300) { _idle.Stop(); _idle = null; Install(); }
        };
        _idle.Start();
    }

    /// <summary>Quits, lets Velopack swap in the new version and starts it again in the tray.</summary>
    public void Install()
    {
        if (_ready is null) return;
        try
        {
            var pending = new Pending(_ready.Version.ToString(), UpdateNotes.Highlights(_ready.NotesMarkdown).ToArray());
            File.WriteAllText(PendingFile, JsonSerializer.Serialize(pending));
            Log.Info($"Installing update {pending.Version}");
            _mgr.WaitExitThenApplyUpdates(_ready, silent: true, restart: true, ["--background"]);
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            Log.Error("Update install", ex);
            LastResult = "Kunne ikke installere opdateringen";
            Changed?.Invoke();
        }
    }

    /// <summary>After an update: one notification saying what is new.</summary>
    public void AnnounceIfUpdated()
    {
        try
        {
            if (!File.Exists(PendingFile)) return;
            var p = JsonSerializer.Deserialize<Pending>(File.ReadAllText(PendingFile));
            File.Delete(PendingFile);
            if (p is null || p.Version != Current) return;
            var body = (p.Notes.Length > 0 ? string.Join(", ", p.Notes) + ". " : "") + "Klik for at se hvad der er nyt.";
            Post?.Invoke(new Notice($"Viggo+ er opdateret til {p.Version}", body, $"{Repo}/releases/tag/v{p.Version}"));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size; public uint Time; }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInput info);

    /// <summary>Seconds since the last key press or mouse move. VIGGO_IDLE=1 pretends nobody is there.</summary>
    private static double IdleSeconds()
    {
        if (Environment.GetEnvironmentVariable("VIGGO_IDLE") == "1") return 3600;
        var li = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        return GetLastInputInfo(ref li) ? (uint)(Environment.TickCount - (int)li.Time) / 1000.0 : 0;
    }
}
