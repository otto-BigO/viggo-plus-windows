using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using ViggoPlus.Core;
using Forms = System.Windows.Forms;

namespace ViggoPlus.Windows;

/// <summary>The tray icon with the time in it, its menu, the panel, the Alt+V hotkey and the timers.</summary>
internal sealed class TrayApp : IDisposable
{
    private readonly AppState _state;
    private readonly Forms.NotifyIcon _icon;
    private readonly PanelWindow _panel;
    private readonly DispatcherTimer _tick;
    private readonly DispatcherTimer _sync;
    private readonly DispatcherTimer _ping;
    private System.Drawing.Icon? _drawn;
    private string _drawnKey = "";
    private HwndSource? _hotkeyWindow;
    private LoginWindow? _login;
    private SettingsWindow? _settings;
    private bool _toldLogin;

    public TrayApp(AppState state)
    {
        _state = state;
        _panel = new PanelWindow(state) { OpenLogin = ShowLogin, OpenSettings = ShowSettings };

        _icon = new Forms.NotifyIcon { Visible = true, Text = "Viggo+" };
        _icon.MouseUp += (_, e) => { if (e.Button == Forms.MouseButtons.Left) _panel.Toggle(); };
        _icon.BalloonTipClicked += (_, _) =>
        {
            if (_shownUrl == LoginUrl) ShowLogin();
            else if (_shownUrl == Updater.InstallUrl) Updater.Shared.Install();
            else if (_shownUrl is not null) PanelWindow.OpenUrl(_shownUrl);
            else _panel.ShowPanel();
        };
        _icon.BalloonTipClosed += (_, _) => NextNotice();
        _icon.ContextMenuStrip = Menu();

        state.Changed += Redraw;
        state.LoginNeeded += why =>
        {
            if (_toldLogin) return;
            _toldLogin = true;
            Post(new Notice("Log ind på Viggo igen", why is null ? "Sessionen er udløbet. Klik her." : $"Kunne ikke logge ind selv: {why}. Klik her.", LoginUrl));
        };
        state.Notify += Post;
        Updater.Shared.Post = Post;
        Updater.Shared.Settings = () => _state.Settings;
        state.LoginStage += stage => _panel.LoginStage = stage;

        // The icon counts minutes, so redraw on the minute (checked every 5 s so it is never late).
        _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _tick.Tick += (_, _) =>
        {
            Redraw();
            if (DateTime.Now.Second < 5) _state.CheckDaily();   // once a minute
        };
        _tick.Start();
        _sync = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
        _sync.Tick += async (_, _) => { await _state.Sync(); Updater.Shared.CheckIfDue(); };
        _sync.Start();
        _ping = new DispatcherTimer { Interval = TimeSpan.FromMinutes(4) };
        _ping.Tick += async (_, _) => await _state.KeepAlive();
        _ping.Start();

        Microsoft.Win32.SystemEvents.PowerModeChanged += async (_, e) =>
        {
            if (e.Mode == Microsoft.Win32.PowerModes.Resume) await Application.Current.Dispatcher.InvokeAsync(async () => await _state.Sync()).Task.Unwrap();
        };

        RegisterHotkey();
        Redraw();
    }

    public void ShowPanel() => _panel.ShowPanel();

    // MARK: notifications. Balloon tips show as Windows notifications (toasts) on Windows 10 and 11,
    // one at a time, so they queue up here.

    private const string LoginUrl = "viggoplus:login";
    private readonly System.Collections.Generic.Queue<Notice> _notices = new();
    private string? _shownUrl;
    private DateTime _shownAt = DateTime.MinValue;

    public void Post(Notice n)
    {
        Log.Info($"Notice: {n.Title}");
        _notices.Enqueue(n);
        if ((DateTime.Now - _shownAt).TotalSeconds > 6) NextNotice();
        else
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            t.Tick += (_, _) => { t.Stop(); NextNotice(); };
            t.Start();
        }
    }

    private void NextNotice()
    {
        if (_notices.Count == 0 || (DateTime.Now - _shownAt).TotalSeconds < 5) return;
        var n = _notices.Dequeue();
        _shownUrl = n.Url;
        _shownAt = DateTime.Now;
        _icon.ShowBalloonTip(10000, n.Title, n.Body.Length == 0 ? " " : n.Body, Forms.ToolTipIcon.None);
        if (_notices.Count > 0)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            t.Tick += (_, _) => { t.Stop(); NextNotice(); };
            t.Start();
        }
    }

    public async Task Start()
    {
        Updater.Shared.AnnounceIfUpdated();
        Updater.Shared.CheckIfDue();
        if (_state.NeedsLogin || SessionStore.Load().Count == 0)
        {
            Redraw();
            if (await _state.TryAutoLogin(force: true)) return;
            ShowLogin();
            return;
        }
        await _state.Sync();
    }

    private Forms.ContextMenuStrip Menu()
    {
        var m = new Forms.ContextMenuStrip();
        m.Items.Add("Åbn panelet", null, (_, _) => _panel.ShowPanel());
        m.Items.Add("Opdater nu", null, async (_, _) => await _state.Sync());
        m.Items.Add("Åbn Viggo", null, (_, _) => PanelWindow.OpenUrl(_state.Settings.SchoolUrl));
        m.Items.Add(new Forms.ToolStripSeparator());
        m.Items.Add("Indstillinger …", null, (_, _) => ShowSettings());
        var login = new Forms.ToolStripMenuItem("Log ind …", null, (_, _) => ShowLogin());
        m.Items.Add(login);
        var update = new Forms.ToolStripMenuItem("", null, (_, _) => Updater.Shared.Install()) { Visible = false };
        m.Items.Add(update);
        m.Items.Add(new Forms.ToolStripSeparator());
        m.Items.Add("Afslut Viggo+", null, (_, _) => Application.Current.Shutdown());
        m.Opening += (_, _) =>
        {
            login.Text = _state.NeedsLogin ? "Log ind …" : "Log ind igen …";
            update.Visible = Updater.Shared.ReadyVersion is not null;
            update.Text = $"Installer version {Updater.Shared.ReadyVersion}";
        };
        return m;
    }

    public void ShowLogin()
    {
        if (_login is not null) { _login.Activate(); return; }
        _login = new LoginWindow(_state);
        _login.Closed += (_, _) => { _login = null; _toldLogin = false; };
        _login.Show();
        _login.Activate();
    }

    private void ShowSettings()
    {
        if (_settings is not null) { _settings.Activate(); return; }
        _settings = new SettingsWindow(_state, logout: async () =>
        {
            _state.Logout();
            await LoginWindow.ClearBrowser();
            ShowLogin();
        }, testNotice: () => Post(new Notice("Viggo+", "Sådan ser en notifikation ud.")), login: ShowLogin);
        _settings.Closed += (_, _) => _settings = null;
        _settings.Show();
        _settings.Activate();
    }

    /// <summary>Tooltip text and the drawn number. Only redraws the icon when it changes.</summary>
    private void Redraw()
    {
        var now = Dk.Now;
        var s = _state.Schedule;
        var badge = _state.NeedsLogin && _state.Events.Count == 0 ? new TrayBadge(null, false) : s.Badge(now);
        string bar = s.BarText(now);
        string tip = _state.NeedsLogin ? "Viggo+ · log ind igen" : bar.Length > 0 ? bar : "Viggo+ · fri";
        if (_state.Unread > 0) tip += $" · ✉ {_state.Unread}";
        _icon.Text = tip.Length > 127 ? tip[..127] : tip;

        int size = Forms.SystemInformation.SmallIconSize.Width;
        string key = $"{badge}|{_state.NeedsLogin}|{size}";
        if (key == _drawnKey) return;
        var icon = TrayIcons.Draw(badge, _state.NeedsLogin, size);
        _icon.Icon = icon;
        _drawn?.Dispose();
        _drawn = icon;
        _drawnKey = key;
    }

    // MARK: Alt+V

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private const int HotkeyId = 0x5649;   // "VI"
    private const uint ModAlt = 0x1, ModNoRepeat = 0x4000;

    private void RegisterHotkey()
    {
        if (!_state.Settings.Hotkey) return;
        var p = new HwndSourceParameters("ViggoPlusHotkey") { ParentWindow = new IntPtr(-3), WindowStyle = 0 };   // message-only window
        _hotkeyWindow = new HwndSource(p);
        _hotkeyWindow.AddHook((IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == 0x0312 && w.ToInt32() == HotkeyId) { _panel.Toggle(); handled = true; }
            return IntPtr.Zero;
        });
        if (!RegisterHotKey(_hotkeyWindow.Handle, HotkeyId, ModAlt | ModNoRepeat, (uint)'V'))
            Log.Info("Alt+V is taken by another app");
    }

    public void Dispose()
    {
        if (_hotkeyWindow is not null)
        {
            UnregisterHotKey(_hotkeyWindow.Handle, HotkeyId);
            _hotkeyWindow.Dispose();
        }
        _icon.Visible = false;
        _icon.Dispose();
        _drawn?.Dispose();
    }
}
