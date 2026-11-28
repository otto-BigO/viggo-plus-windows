namespace ViggoPlus.Core;

/// <summary>Release notes as the Mac's Updater shows them.</summary>
public static class UpdateNotes
{
    /// <summary>The first three "- " lines of the notes, each cut to its first sentence or clause.</summary>
    public static List<string> Highlights(string? markdown)
    {
        var list = new List<string>();
        foreach (var raw in (markdown ?? "").Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("- ")) continue;
            var t = line[2..].Replace("**", "");
            foreach (var cut in new[] { ". ", ": ", ", " })
            {
                int i = t.IndexOf(cut, StringComparison.Ordinal);
                if (i >= 0) t = t[..i];
            }
            t = t.Trim().TrimEnd('.');
            list.Add(t.Length > 60 ? t[..58] + "…" : t);
            if (list.Count == 3) break;
        }
        return list;
    }
}
