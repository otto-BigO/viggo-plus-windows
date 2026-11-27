using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ViggoPlus.Core;

/// <summary>Regex and HTML helpers, the same rules as the Mac app's String extensions.</summary>
public static class Text
{
    // Same options as the Mac app: "." also matches line breaks, and case does not matter.
    private const RegexOptions Opts = RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly ConcurrentDictionary<string, Regex> Cache = new();

    private static Regex Get(string pattern) => Cache.GetOrAdd(pattern, p => new Regex(p, Opts));

    /// <summary>Every match, each as its groups (0 is the whole match, a missing group is "").</summary>
    public static List<string[]> Matches(this string s, string pattern)
    {
        var list = new List<string[]>();
        foreach (Match m in Get(pattern).Matches(s))
        {
            var g = new string[m.Groups.Count];
            for (int i = 0; i < g.Length; i++) g[i] = m.Groups[i].Success ? m.Groups[i].Value : "";
            list.Add(g);
        }
        return list;
    }

    public static string[]? FirstMatch(this string s, string pattern)
    {
        var m = Get(pattern).Match(s);
        if (!m.Success) return null;
        var g = new string[m.Groups.Count];
        for (int i = 0; i < g.Length; i++) g[i] = m.Groups[i].Success ? m.Groups[i].Value : "";
        return g;
    }

    private static readonly Regex Entity = new("&(#x[0-9A-Fa-f]+|#[0-9]+|[a-zA-Z]+);", RegexOptions.CultureInvariant);
    private static readonly Dictionary<string, string> Named = new()
    {
        ["amp"] = "&", ["lt"] = "<", ["gt"] = ">", ["quot"] = "\"", ["apos"] = "'", ["nbsp"] = " ",
    };

    /// <summary>"&amp;aelig;" and "&#230;" to the letter. Unknown names stay as they are.</summary>
    public static string HtmlDecoded(this string s)
    {
        if (!s.Contains('&')) return s;
        return Entity.Replace(s, m =>
        {
            var e = m.Groups[1].Value;
            try
            {
                if (e.StartsWith("#x", StringComparison.OrdinalIgnoreCase))
                    return char.ConvertFromUtf32(int.Parse(e[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                if (e.StartsWith('#'))
                    return char.ConvertFromUtf32(int.Parse(e[1..], CultureInfo.InvariantCulture));
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentOutOfRangeException)
            {
                return m.Value;
            }
            return Named.TryGetValue(e, out var r) ? r : m.Value;
        });
    }

    /// <summary>HTML to plain text: list items get a bullet, paragraphs and breaks become lines.</summary>
    public static string StrippedHtml(this string html)
    {
        // Like the Mac app: these patterns do not let "." cross a line break.
        var s = Regex.Replace(html, "<script.*?</script>", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, "<li[^>]*>", "• ", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, "<br ?/?>|</p>|</li>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, "<[^>]+>", "");
        s = s.HtmlDecoded();
        s = Regex.Replace(s, "[ \\t\\r]+", " ");
        s = Regex.Replace(s, "\\n\\s*\\n+", "\n");
        return s.Trim();
    }

    /// <summary>"fredag 13. november" to "Fredag 13. november".</summary>
    public static string CapFirst(this string s) => s.Length == 0 ? s : char.ToUpper(s[0], Dk.Culture) + s[1..];

    /// <summary>At most <paramref name="max"/> characters, with "…" when cut.</summary>
    public static string Short(this string s, int max) => s.Length > max ? s[..(max - 1)] + "…" : s;

    internal static string Utf8(byte[] data) => Encoding.UTF8.GetString(data);
}
