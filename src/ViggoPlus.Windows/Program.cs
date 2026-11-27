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
        // Diagnostics, for testing over SSH without clicking.
        if (args.Length > 1 && args[0] == "--dump") return Dump(args[1], Arg(args, "--at")).GetAwaiter().GetResult();
        if (args.Length > 1 && args[0] == "--shot") return Shot(args[1], Arg(args, "--at"));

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

    /// <summary>--shot out.png [--at 09:40]: draw the panel with the cached data to a PNG, to check the look.</summary>
    private static int Shot(string path, string? at)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int code = 0;
        app.Startup += (_, _) =>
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
                var panel = new PanelWindow(state) { Left = -5000, Top = 0, ShowActivated = false, Topmost = false };
                panel.Rebuild();
                panel.Show();
                panel.UpdateLayout();
                var root = (FrameworkElement)panel.Content;
                double scale = 2;
                var bmp = new RenderTargetBitmap((int)(root.ActualWidth * scale), (int)(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                bmp.Render(root);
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
