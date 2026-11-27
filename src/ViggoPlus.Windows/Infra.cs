using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace ViggoPlus.Windows;

/// <summary>Where Viggo+ keeps its files: %APPDATA%\ViggoPlus (settings, session) and
/// %LOCALAPPDATA%\ViggoPlus (browser data, log).</summary>
internal static class AppPaths
{
    public static readonly string Roaming = Dir(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
    public static readonly string Local = Dir(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    private static string Dir(string root)
    {
        var d = Path.Combine(root, "ViggoPlus");
        Directory.CreateDirectory(d);
        return d;
    }

    public static string Settings => Path.Combine(Roaming, "settings.json");
    public static string Session => Path.Combine(Roaming, "session.bin");
    public static string Cache => Path.Combine(Local, "cache.json");
    public static string WebData => Path.Combine(Local, "WebView2");
    public static string Log => Path.Combine(Local, "log.txt");
    public static string Snapshot => Path.Combine(Local, "snapshot.json");
    public static string Friends => Path.Combine(Roaming, "friends.json");
    public static string AddressBook => Path.Combine(Local, "directory.json");
    public static string Premises => Path.Combine(Local, "premises.json");
}

internal static class Log
{
    private static readonly object Gate = new();
    public static string FilePath => AppPaths.Log;

    public static void Info(string msg) => Write("INFO", msg);

    public static void Error(string msg, Exception? ex = null) => Write("ERROR", ex is null ? msg : $"{msg}: {ex}");

    private static void Write(string level, string msg)
    {
        try
        {
            lock (Gate)
            {
                var fi = new FileInfo(AppPaths.Log);
                if (fi.Exists && fi.Length > 512 * 1024) File.Move(AppPaths.Log, AppPaths.Log + ".old", overwrite: true);
                File.AppendAllText(AppPaths.Log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {level} {msg}{Environment.NewLine}");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

/// <summary>The Viggo session cookies, encrypted with DPAPI so only your Windows user can read them.</summary>
internal static class SessionStore
{
    private sealed record Saved(string Name, string Value, string Domain, string Path, DateTime Expires, bool Secure, bool HttpOnly);

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ViggoPlus.Session.v1");

    public static void Save(IEnumerable<Cookie> cookies)
    {
        var list = cookies.Where(c => !c.Expired)
            .Select(c => new Saved(c.Name, c.Value, c.Domain, c.Path, c.Expires, c.Secure, c.HttpOnly)).ToList();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(list);
        var tmp = AppPaths.Session + ".tmp";
        File.WriteAllBytes(tmp, ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser));
        File.Move(tmp, AppPaths.Session, overwrite: true);
    }

    public static List<Cookie> Load()
    {
        try
        {
            if (!File.Exists(AppPaths.Session)) return [];
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(AppPaths.Session), Entropy, DataProtectionScope.CurrentUser);
            var list = JsonSerializer.Deserialize<List<Saved>>(bytes) ?? [];
            return list.Select(s => new Cookie(s.Name, s.Value, s.Path, s.Domain)
            {
                Expires = s.Expires, Secure = s.Secure, HttpOnly = s.HttpOnly,
            }).ToList();
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or IOException or CookieException)
        {
            Log.Error("Could not read the saved session", ex);
            return [];
        }
    }

    public static void Clear()
    {
        try { File.Delete(AppPaths.Session); }
        catch (IOException) { }
    }
}

/// <summary>Your SkoleIT login for logging in by itself, encrypted with DPAPI (only your Windows user can read it).
/// Typed by you in Indstillinger; never shown again.</summary>
internal static class LoginStore
{
    private sealed record Saved(string User, string Pass);
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ViggoPlus.Login.v1");
    private static string FilePath => Path.Combine(AppPaths.Roaming, "login.bin");

    /// <summary>"elev1234" becomes "elev1234@cloud.skoleit.dk". A full address is kept as it is.</summary>
    public static string Normalize(string user)
    {
        var u = user.Trim();
        return u.Length == 0 || u.Contains('@') ? u : u + "@cloud.skoleit.dk";
    }

    public static bool IsSet => File.Exists(FilePath);

    public static string? User => Load()?.User;

    public static void Save(string user, string pass)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Saved(Normalize(user), pass));
        File.WriteAllBytes(FilePath, ProtectedData.Protect(bytes, Entropy, DataProtectionScope.CurrentUser));
        Array.Clear(bytes);
    }

    public static (string User, string Pass)? Get() => Load() is { } s ? (s.User, s.Pass) : null;

    private static Saved? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<Saved>(bytes);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or IOException)
        {
            Log.Error("Could not read the saved login", ex);
            return null;
        }
    }

    public static void Clear()
    {
        try { File.Delete(FilePath); }
        catch (IOException) { }
    }
}

/// <summary>Start at login through HKCU\...\Run, so no admin rights are needed.</summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "ViggoPlus";

    public static bool IsOn
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(Name) is string s && s.Contains(Environment.ProcessPath ?? "\u0000", StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Set(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on && Environment.ProcessPath is { } exe) k.SetValue(Name, $"\"{exe}\" --background");
        else k.DeleteValue(Name, throwOnMissingValue: false);
    }
}
