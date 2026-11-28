using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ViggoPlus.Core;

namespace ViggoPlus.Windows;

internal static class Program
{
    private const string MutexName = @"Local\ViggoPlus-SingleInstance";
    private const string ShowEventName = @"Local\ViggoPlus-ShowPanel";

    [STAThread]
    private static int Main(string[] args)
    {
        // Velopack runs its install, update and uninstall steps here and exits; a normal start goes on.
        Velopack.VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => AutoStart.Set(false))
            .Run();

        // Diagnostics, for testing over SSH without clicking.
        if (args.Length > 1 && args[0] == "--dump") return Dump(args[1], Arg(args, "--at")).GetAwaiter().GetResult();
        if (args.Length > 1 && args[0] == "--shot") return Shot(args[1], Arg(args, "--at"));
        if (args.Length > 1 && args[0] == "--friends-test") return FriendsTest(args[1], Arg(args, "--find")).GetAwaiter().GetResult();
        if (args.Length > 1 && args[0] == "--autologin-test") return AutoLoginTest(args[1], args.Contains("--dry"), args.Contains("--fresh"));

        using var mutex = new Mutex(true, MutexName, out bool first);
        if (!first)
        {
            // Already running: ask that copy to show its panel, then leave.
            try { using var ev = EventWaitHandle.OpenExisting(ShowEventName); ev.Set(); }
            catch (WaitHandleCannotBeOpenedException) { }
            return 0;
        }

        System.Windows.Forms.Application.EnableVisualStyles();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.Error("Unhandled", e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Crash", e.ExceptionObject as Exception);

        TrayApp? tray = null;
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        app.Startup += async (_, _) =>
        {
            Log.Info($"Viggo+ {typeof(Program).Assembly.GetName().Version} starting");
            var state = new AppState();
            if (state.Settings.StartAtLogin && !AutoStart.IsOn) AutoStart.Set(true);
            tray = new TrayApp(state);
            // A second start (double-click on the exe) shows the panel of this one.
            var waiter = new Thread(() =>
            {
                while (showEvent.WaitOne()) { Log.Info("Asked to show the panel"); app.Dispatcher.BeginInvoke(() => tray?.ShowPanel()); }
            }) { IsBackground = true };
            waiter.Start();
            await tray.Start();
            if (!args.Contains("--background") && !state.NeedsLogin) tray.ShowPanel();
        };
        app.Exit += (_, _) => tray?.Dispose();
        return app.Run();
    }

    private static string? Arg(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static void FixClock(string? at)
    {
        if (at is null) return;
        var t = TimeSpan.Parse(at);
        var day = Dk.Now.Date;
        Dk.FixedNow = () => day + t;
    }

    /// <summary>--dump out.txt [--at 09:40]: sync with the saved session and write today's timeline and the tray text.</summary>
    private static async Task<int> Dump(string path, string? at)
    {
        var sb = new StringBuilder();
        try
        {
            var state = new AppState();
            await state.Sync();
            FixClock(at);
            var now = Dk.Now;
            sb.AppendLine($"status: {(state.NeedsLogin ? "NOT LOGGED IN" : "ok")} {state.Status}");
            sb.AppendLine($"profile: {state.Profile?.Name}");
            sb.AppendLine($"events: {state.Events.Count}, homework: {state.Homework.Count}, unread: {state.Unread}, questionnaires: {state.Questionnaires}, meal days: {state.Meals.Count}");
            sb.AppendLine($"now: {now:yyyy-MM-dd HH:mm}  tray: \"{state.Schedule.BarText(now)}\"  badge: {state.Schedule.Badge(now)}");
            foreach (var e in state.Schedule.Timeline(now))
                sb.AppendLine($"  {Dk.Hm(e.Start)}-{Dk.Hm(e.End)} {e.Kind,-8} {e.Title}{(e.Room.Length > 0 ? " · " + e.Room : "")}{(e.Notes.Length > 0 && e.Kind == EventKind.Routine ? " · " + e.Notes : "")}");
            foreach (var h in state.Homework.Take(8)) sb.AppendLine($"  hw {Dk.Ymd(h.Due)} {(h.Done ? "[x]" : "[ ]")} {h.Title}");
            File.WriteAllText(path, sb.ToString());
            return state.NeedsLogin ? 2 : 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(path, sb + ex.ToString());
            return 1;
        }
    }

    /// <summary>--friends-test out.txt [--find "ida h"]: fetch the address book and the room overview with the saved
    /// session (this caches them for --shot), search for students and write each hit's schedule today.</summary>
    private static async Task<int> FriendsTest(string path, string? find)
    {
        var sb = new StringBuilder();
        try
        {
            var state = new AppState();
            await state.Sync();
            if (state.NeedsLogin) { File.WriteAllText(path, "NOT LOGGED IN"); return 2; }
            var c = state.Client;
            var dir = AddressBook.Parse(await c.FetchDirectory());
            sb.AppendLine($"address book: {(dir is null ? "NOT PARSED" : $"{dir.Members.Count} members, {dir.Members.Count(m => m.IsStudent)} students")}");
            var weeks = await c.FetchPremises(Dk.Now);
            var prem = Premises.Parse(weeks);
            sb.AppendLine($"premises: {prem.Bookings.Count} bookings, {prem.Bookings.Count(b => b.Groups.Count > 0)} with groups");
            await state.SyncFriends(directory: true, force: true);
            sb.AppendLine($"cached: {state.Directory.Members.Count} members, {state.Premises.Bookings.Count} bookings");
            if (dir is not null && state.Profile is { } me)
                sb.AppendLine($"me: {dir.GroupIds(me.Id).Count} groups, {prem.ScheduleFor(me.Id, dir).Count} bookings this and next week");
            if (dir is not null && state.Profile is { } me2)
            {
                var day = Dk.Now.Date;
                var mine = state.Events.Where(e => e.Start.Date == day && e.Kind is EventKind.Lesson or EventKind.Event).Select(e => $"{Dk.Hm(e.Start)} {e.Title}").ToHashSet();
                var viaRooms = prem.ScheduleFor(me2.Id, dir).Where(e => e.Start.Date == day && e.Kind is EventKind.Lesson or EventKind.Event).Select(e => $"{Dk.Hm(e.Start)} {e.Title}").ToHashSet();
                sb.AppendLine($"today mine: {mine.Count}, via rooms: {viaRooms.Count}, both: {mine.Intersect(viaRooms).Count()}");
                foreach (var x in mine.Except(viaRooms)) sb.AppendLine($"  only mine: {x}");
                foreach (var x in viaRooms.Except(mine)) sb.AppendLine($"  only rooms: {x}");
            }
            if (dir is not null && find is not null)
                foreach (var m in dir.SearchStudents(find))
                {
                    var ev = prem.ScheduleFor(m.Id, dir);
                    var sched = new Schedule(ev, new Settings());
                    sb.AppendLine($"hit {m.Id} {m.Name} ({m.ClassName}): {dir.GroupIds(m.Id).Count} groups, {ev.Count} bookings, now: {sched.FriendStatus(Dk.Now).Text}");
                    foreach (var e in sched.OnDay(Dk.Now).OrderBy(e => e.Start)) sb.AppendLine($"    {Dk.Hm(e.Start)}-{Dk.Hm(e.End)} {e.Title} {e.Room}");
                }
            File.WriteAllText(path, sb.ToString());
            return dir is null ? 1 : 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(path, sb + ex.ToString());
            return 1;
        }
    }

    /// <summary>--autologin-test out.txt [--dry]: run the SkoleIT walk with the saved login and write each step.
    /// Needs the desktop session (start it with schtasks /it), since WebView2 does not run in session 0.</summary>
    private static int AutoLoginTest(string path, bool dry, bool fresh)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int code = 0;
        app.Startup += async (_, _) =>
        {
            var sb = new StringBuilder();
            try
            {
                if (LoginStore.Get() is not { } login) { sb.AppendLine("no saved login"); code = 3; }
                else
                {
                    var walk = new AutoLogin(new AppState().Settings.SchoolUrl, login.User, login.Pass, dry, fresh);
                    var r = await walk.Run();
                    foreach (var t in walk.Trail) sb.AppendLine(t);
                    sb.AppendLine(r.Ok ? $"OK, {r.Cookies!.Count} cookies" : $"FAILED: {r.Error}");
                    if (r.Ok)
                    {
                        using var c = new ViggoClient(new AppState().Settings.SchoolUrl, r.Cookies);
                        var p = await c.FetchProfile();
                        sb.AppendLine($"profile id {p.Id}");
                    }
                    code = r.Ok ? 0 : 1;
                }
            }
            catch (Exception ex) { sb.AppendLine(ex.ToString()); code = 1; }
            File.WriteAllText(path, sb.ToString());
            app.Shutdown(code);
        };
        app.Run();
        return code;
    }

    /// <summary>--shot out.png [--at 09:40]: draw the panel with the cached data to a PNG, to check the look.</summary>
    private static int Shot(string path, string? at)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int code = 0;
        app.Startup += async (_, _) =>
        {
            try
            {
                FixClock(at);
                var state = new AppState();
                if (Arg(Environment.GetCommandLineArgs(), "--events") is { } ev) state.UseEvents(ev.Split(','));
                if (Arg(Environment.GetCommandLineArgs(), "--day") is { } day)
                {
                    var d = DateTime.Parse(day, System.Globalization.CultureInfo.InvariantCulture);
                    var t = (Dk.FixedNow?.Invoke() ?? Dk.Now).TimeOfDay;
                    Dk.FixedNow = () => d + t;
                }
                // Made-up data for the README pictures.
                if (Environment.GetCommandLineArgs().Contains("--demo")) DemoData.Load(state);
                // Only for looking at the Egne punkter page: an item in memory, never saved.
                if (Environment.GetCommandLineArgs().Contains("--demo-custom"))
                    state.Settings.CustomItems.Add(new CustomItem { Title = "Træning", Start = 16 * 60 + 30, End = 17 * 60 + 30, Days = [2, 3, 4] });
                // Only for looking at friends: hits from the cached address book, in memory, never saved.
                if (Arg(Environment.GetCommandLineArgs(), "--demo-friends") is { } names)
                    foreach (var q in names.Split(','))
                        if (state.Directory.SearchStudents(q).FirstOrDefault() is { } m)
                            state.Friends.Add(new Friend { ViggoId = m.Id, Name = m.Name, Image = m.Image });
                SettingsWindow.InitialSearch = Arg(Environment.GetCommandLineArgs(), "--search");
                if (Environment.GetCommandLineArgs().Contains("--free")) state.Settings.FriendsFreeTogether = true;
                Window panel;
                if (Environment.GetCommandLineArgs().Contains("--week"))
                {
                    Guid? who = int.TryParse(Arg(Environment.GetCommandLineArgs(), "--friend"), out int wi) && wi < state.Friends.Count ? state.Friends[wi].Id : null;
                    panel = new WeekWindow(state, who, int.TryParse(Arg(Environment.GetCommandLineArgs(), "--offset"), out int off) ? off : 0)
                        { Left = -5000, Top = 0, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual };
                }
                else if (Environment.GetCommandLineArgs().Contains("--settings"))
                    panel = new SettingsWindow(state, () => { }, () => { },
                        page: Enum.TryParse<SettingsWindow.Page>(Arg(Environment.GetCommandLineArgs(), "--page") ?? "Konto", true, out var pg) ? pg : SettingsWindow.Page.Konto)
                        { Left = -5000, Top = 0, ShowActivated = false };
                else
                {
                    var pw = new PanelWindow(state) { Left = -5000, Top = 0, ShowActivated = false, Topmost = false };
                    if (int.TryParse(Arg(Environment.GetCommandLineArgs(), "--friend"), out int fi) && fi < state.Friends.Count) pw.ShowFriend(state.Friends[fi].Id);
                    pw.Rebuild();
                    pw.FitToScreen();
                    panel = pw;
                }
                panel.Show();
                // Time for the photos to come in (--wait 3000).
                if (int.TryParse(Arg(Environment.GetCommandLineArgs(), "--wait"), out int wait)) await Task.Delay(wait);
                panel.UpdateLayout();
                var root = (FrameworkElement)panel.Content;
                double scale = 2;
                // The panel: the whole window, so the margin around it (room for the shadow) is not cut off.
                // Other windows: only what is inside, without the white where the title bar would be.
                FrameworkElement target = panel is PanelWindow ? panel : root;
                // --week --lesson 4: the card a click on that lesson opens, drawn on its own.
                if (panel is WeekWindow ww && int.TryParse(Arg(Environment.GetCommandLineArgs(), "--lesson"), out int lesson) && ww.DetailsCard(lesson) is { } card)
                {
                    var holder = new System.Windows.Controls.Border { Background = Theme.Bg, Padding = new Thickness(16), Child = card };
                    holder.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    holder.Arrange(new Rect(holder.DesiredSize));
                    holder.UpdateLayout();
                    target = holder;
                }
                var bmp = new RenderTargetBitmap((int)(target.ActualWidth * scale), (int)(target.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                if (target == root)
                {
                    // The window's own background is not part of what is inside it.
                    var bg = new System.Windows.Shapes.Rectangle { Fill = panel.Background, Width = root.ActualWidth, Height = root.ActualHeight };
                    bg.Measure(new Size(root.ActualWidth, root.ActualHeight));
                    bg.Arrange(new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                    bmp.Render(bg);
                }
                bmp.Render(target);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                using (var f = File.Create(path)) enc.Save(f);
                foreach (var (b, n) in new[] { (new TrayBadge(35, true), "run"), (new TrayBadge(8, false), "next"), (new TrayBadge(null, false), "idle"), (new TrayBadge(null, false), "out") })
                {
                    using var icon = TrayIcons.Draw(b, n == "out", 32);
                    using var ib = icon.ToBitmap();
                    ib.Save(Path.ChangeExtension(path, null) + $"-icon-{n}.png", System.Drawing.Imaging.ImageFormat.Png);
                }
                panel.Close();
            }
            catch (Exception ex)
            {
                File.WriteAllText(path + ".err.txt", ex.ToString());
                code = 1;
            }
            app.Shutdown(code);
        };
        app.Run();
        return code;
    }
}
