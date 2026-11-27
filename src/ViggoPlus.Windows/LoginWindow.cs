using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ViggoPlus.Windows;

/// <summary>Viggo's own login page in a window: UNI-Login, SkoleIT or password all work.
/// Nothing typed here is read or stored by Viggo+. When the page lands inside Viggo,
/// the session cookies are handed to the app.</summary>
internal sealed class LoginWindow : Window
{
    private readonly AppState _state;
    private readonly WebView2 _web = new();
    private readonly TextBlock _status;
    private bool _done;

    public LoginWindow(AppState state)
    {
        _state = state;
        Title = "Log ind på Viggo";
        Width = 520;
        Height = 760;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Theme.Bg;
        Icon = TrayIcons.AppIconImage();
        _status = Theme.T("Henter Viggo …", 12, color: Theme.Text2);
        _status.Margin = new Thickness(12, 8, 12, 8);
        var dock = new DockPanel();
        DockPanel.SetDock(_status, Dock.Bottom);
        dock.Children.Add(_status);
        dock.Children.Add(_web);
        Content = dock;
        Loaded += async (_, _) => await Start();
    }

    /// <summary>Shared by the login window and anything else that needs the app's browser profile.</summary>
    public static Task<CoreWebView2Environment> Environment() =>
        CoreWebView2Environment.CreateAsync(null, AppPaths.WebData);

    private async Task Start()
    {
        try
        {
            await _web.EnsureCoreWebView2Async(await Environment());
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or System.Runtime.InteropServices.COMException)
        {
            Log.Error("WebView2 missing", ex);
            _status.Text = "Microsoft Edge WebView2 mangler. Installer det fra microsoft.com/edge/webview2 og prøv igen.";
            return;
        }
        var core = _web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.NavigationCompleted += async (_, e) => await OnPage(e.IsSuccess);
        core.Navigate(_state.Settings.SchoolUrl.TrimEnd('/') + "/Basic/Account/Login");
    }

    private async Task OnPage(bool ok)
    {
        if (_done) return;
        var core = _web.CoreWebView2;
        if (!Uri.TryCreate(core.Source, UriKind.Absolute, out var url)) return;
        var school = new Uri(_state.Settings.SchoolUrl);
        _status.Text = url.Host.Contains("unilogin", StringComparison.OrdinalIgnoreCase) ? "UNI-Login …"
            : url.Host.Contains("skoleit", StringComparison.OrdinalIgnoreCase) ? "SkoleIT …"
            : ok ? "Log ind med UNI-Login eller SkoleIT." : "Siden kunne ikke hentes. Har du internet?";
        if (!url.Host.Equals(school.Host, StringComparison.OrdinalIgnoreCase)) return;
        if (url.AbsolutePath.Contains("/account", StringComparison.OrdinalIgnoreCase)) return;

        // Landed inside Viggo: take the cookies of the whole login chain and check them.
        _done = true;
        _status.Text = "Tjekker login …";
        var cookies = await core.CookieManager.GetCookiesAsync(null);
        var net = cookies.Select(c => c.ToSystemNetCookie()).ToList();
        Log.Info($"Login landed on {url.AbsolutePath}, {net.Count} cookies");
        if (await _state.UseLogin(net))
        {
            Close();
            return;
        }
        _done = false;
        _status.Text = "Login lykkedes ikke. Prøv igen.";
        core.Navigate(_state.Settings.SchoolUrl.TrimEnd('/') + "/Basic/Account/Login");
    }

    /// <summary>Log out clears every cookie in the chain, otherwise the next login silently becomes the same person.</summary>
    public static async Task ClearBrowser()
    {
        try
        {
            var env = await Environment();
            var w = new WebView2();
            var host = new Window { Width = 1, Height = 1, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Content = w, Left = -10000 };
            host.Show();
            await w.EnsureCoreWebView2Async(env);
            w.CoreWebView2.CookieManager.DeleteAllCookies();
            await w.CoreWebView2.Profile.ClearBrowsingDataAsync();
            host.Close();
        }
        catch (Exception ex) { Log.Error("Could not clear the browser data", ex); }
    }
}
