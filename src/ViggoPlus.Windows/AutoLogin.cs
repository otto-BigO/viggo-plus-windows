using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace ViggoPlus.Windows;

/// <summary>How an auto-login ended: the cookies, or why it failed.</summary>
internal sealed record AutoLoginResult(List<Cookie>? Cookies, string? Error)
{
    public bool Ok => Cookies is not null;
}

/// <summary>Logs in without you: Viggo › UNI-Login › Lokalt login › SkoleIT › username and password › back to Viggo.
/// Runs in a hidden WebView2 that shares the login window's browser profile, so UNI-Login remembers SkoleIT
/// and a SkoleIT session that is still valid is reused. Same steps as the Mac app's AutoLogin.swift.</summary>
internal sealed class AutoLogin
{
    private readonly string _schoolUrl;
    private readonly string _user;
    private string _pass;
    private readonly bool _dryRun;
    private Window? _host;
    private WebView2? _web;
    private TaskCompletionSource<AutoLoginResult>? _done;
    private bool _submitted;
    private int _steps;
    public List<string> Trail { get; } = [];
    /// <summary>"Viggo", "UNI-Login", "SkoleIT", "Bekræfter": where the walk is now.</summary>
    public event Action<string>? Stage;

    private readonly bool _fresh;

    /// <param name="fresh">Clear the browser's cookies first, so the password is really checked
    /// (otherwise a session still alive in the browser logs in without it).</param>
    public AutoLogin(string schoolUrl, string user, string pass, bool dryRun = false, bool fresh = false)
    {
        _fresh = fresh;
        _schoolUrl = schoolUrl.TrimEnd('/');
        _user = LoginStore.Normalize(user);
        _pass = pass;
        _dryRun = dryRun;
    }

    public async Task<AutoLoginResult> Run()
    {
        _done = new TaskCompletionSource<AutoLoginResult>();
        // A window far off screen keeps the page running at full speed without showing anything.
        _web = new WebView2();
        _host = new Window
        {
            Width = 480, Height = 720, Left = -20000, Top = -20000, WindowStyle = WindowStyle.None,
            ShowInTaskbar = false, ShowActivated = false, Content = _web, Title = "Viggo+ login",
        };
        _host.Show();
        try
        {
            await _web.EnsureCoreWebView2Async(await LoginWindow.Environment());
        }
        catch (Exception ex)
        {
            Finish(new(null, "WebView2 kunne ikke starte"), ex.Message);
            return await _done.Task;
        }
        var core = _web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        if (_fresh) core.CookieManager.DeleteAllCookies();
        core.NavigationCompleted += async (_, e) =>
        {
            if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
            {
                Finish(new(null, "Siden kunne ikke hentes. Har du internet?"), e.WebErrorStatus.ToString());
                return;
            }
            await Step();
        };
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
        timeout.Tick += (_, _) => { timeout.Stop(); Finish(new(null, "Login tog for lang tid")); };
        timeout.Start();
        Note("start");
        Stage?.Invoke("Viggo");
        core.Navigate(_schoolUrl + "/Basic/Account/Login");
        var r = await _done.Task;
        timeout.Stop();
        return r;
    }

    private void Note(string s)
    {
        Trail.Add($"{DateTime.Now:HH:mm:ss} {s}");
        Log.Info($"[autologin] {s}");
    }

    private void Finish(AutoLoginResult r, string? detail = null)
    {
        if (_done is null || _done.Task.IsCompleted) return;
        _pass = "";
        Note(r.Ok ? "ok" : $"fejl: {r.Error}{(detail is null ? "" : $" ({detail})")}");
        try { _web?.Dispose(); } catch (InvalidOperationException) { }
        _host?.Close();
        _web = null;
        _host = null;
        _done.TrySetResult(r);
    }

    /// <summary>Runs a script and returns its string answer. Values go in as JSON string literals, never as raw text.</summary>
    private async Task<string> Js(string body, Dictionary<string, object>? args = null)
    {
        if (_web?.CoreWebView2 is not { } core) return "";
        var decl = string.Concat((args ?? []).Select(kv => $"const {kv.Key} = {JsonSerializer.Serialize(kv.Value)};"));
        var raw = await core.ExecuteScriptAsync($"(() => {{ {decl} {body} }})()");
        try { return JsonSerializer.Deserialize<JsonElement>(raw) is { ValueKind: JsonValueKind.String } s ? s.GetString() ?? "" : raw; }
        catch (JsonException) { return raw; }
    }

    private async Task Step()
    {
        if (_done is null || _done.Task.IsCompleted || _web?.CoreWebView2 is not { } core) return;
        if (!Uri.TryCreate(core.Source, UriKind.Absolute, out var url)) return;
        {
            if (++_steps > 15) { Finish(new(null, "Login kom ikke videre")); return; }
            string host = url.Host.ToLowerInvariant(), path = url.AbsolutePath.ToLowerInvariant();
            var school = new Uri(_schoolUrl).Host.ToLowerInvariant();
            Note($"side: {host}{path}");

            // 4. Back inside Viggo: logged in.
            if (host == school && !path.Contains("/account/"))
            {
                var cookies = await core.CookieManager.GetCookiesAsync(null);
                Finish(new(cookies.Select(c => c.ToSystemNetCookie()).ToList(), null));
                return;
            }

            // 1. Viggo's login page: press "UNI Login".
            if (host == school)
            {
                await Click("button.unic", "UNI-Login-knappen findes ikke");
                return;
            }

            // 2. UNI-Login's chooser: "Seneste login: SkoleIT" right there, or "Lokalt login" opens the list.
            if (host.EndsWith("unilogin.dk"))
            {
                Stage?.Invoke(_submitted ? "Bekræfter" : "UNI-Login");
                var r = await Js("""
                    const sk = document.querySelector('button[name=selectedIdp][value=skoleit]');
                    if (sk) {
                      const s = document.getElementById('idp-search');
                      if (s) { s.value = 'skoleit'; s.dispatchEvent(new Event('input', {bubbles: true})); }
                      sk.click(); return 'skoleit';
                    }
                    const local = document.querySelector('button[name=showIdpList]');
                    if (local) { local.click(); return 'lokalt'; }
                    return 'ukendt:' + document.title;
                    """);
                Note($"unilogin: {r}");
                if (r.StartsWith("ukendt") && !_submitted) Finish(new(null, "UNI-Login viste en side Viggo+ ikke kender"));
                return;
            }

            // 3. SkoleIT: fill in username and password and press "Log på".
            if (host.EndsWith("skoleit.dk"))
            {
                Stage?.Invoke(_submitted ? "Bekræfter" : "SkoleIT");
                var r = await Js("""
                    const err = (document.getElementById('errorText')?.innerText || '').trim();
                    const u = document.getElementById('userNameInput'), p = document.getElementById('passwordInput');
                    if (!u || !p) return submitted ? 'videre:' + document.title : 'ingen-felter';
                    if (submitted && err) return 'fejl:' + err;
                    if (submitted) return 'igen';
                    const set = (el, v) => { el.focus(); el.value = v;
                      el.dispatchEvent(new Event('input', {bubbles: true})); el.dispatchEvent(new Event('change', {bubbles: true})); };
                    set(u, user); set(p, pass);
                    const k = document.getElementById('kmsiInput'); if (k) k.checked = true;
                    if (dry) return 'udfyldt';
                    if (window.Login && Login.submitLoginRequest) Login.submitLoginRequest();
                    else document.getElementById('submitButton')?.click();
                    return 'sendt';
                    """, new() { ["user"] = _user, ["pass"] = _pass, ["submitted"] = _submitted, ["dry"] = _dryRun });
                Note($"skoleit: {(r.StartsWith("fejl:") ? "fejl" : r)}");
                // After "Log på", SkoleIT shows a "Working..." page that posts the answer back by itself: wait, never click.
                if (r.StartsWith("videre:")) return;
                switch (r)
                {
                    case "sendt": _submitted = true; break;
                    case "udfyldt": Finish(new(null, "dry run: stoppede ved SkoleIT-formularen")); break;
                    case "igen": Finish(new(null, "SkoleIT afviste login")); break;
                    case "ingen-felter": Finish(new(null, "SkoleIT-siden har ændret sig")); break;
                    default: Finish(new(null, "Forkert brugernavn eller adgangskode")); break;
                }
                return;
            }

            // Anything in between (SAML hand-offs, post-broker-login) posts itself on.
            Note($"andet: {host}");
        }
    }

    /// <summary>Clicks when the button shows up. Viggo sometimes forwards the page by itself first,
    /// so give it a few seconds before giving up.</summary>
    private async Task Click(string selector, string failure)
    {
        var page = _web?.CoreWebView2?.Source;
        for (int i = 0; i < 16; i++)
        {
            if (_done!.Task.IsCompleted || _web?.CoreWebView2?.Source != page) return;
            if (await Js("const b = document.querySelector(sel); if (!b) return 'nej'; b.click(); return 'ja';", new() { ["sel"] = selector }) == "ja")
            {
                Note($"klik {selector}");
                return;
            }
            await Task.Delay(500);
        }
        if (!_done!.Task.IsCompleted && _web?.CoreWebView2?.Source == page) Finish(new(null, failure));
    }
}
