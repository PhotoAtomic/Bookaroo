using System.Globalization;
using System.Text;

namespace Bookaroo.Core.Slugs;

public static class SlugHelper
{
    private static readonly HashSet<string> WindowsReserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "con", "prn", "aux", "nul",
        "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9",
    };

    /// <summary>ASCII-folded, lowercase, hyphen-separated slug safe as a Windows directory/file name.</summary>
    public static string Slugify(string text, int maxLength = 60)
    {
        var folded = RemoveDiacritics(text);
        var sb = new StringBuilder(folded.Length);
        var lastWasDash = true; // suppress leading dash

        foreach (var c in folded.ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                sb.Append(c);
                lastWasDash = false;
            }
            else if (!lastWasDash)
            {
                sb.Append('-');
                lastWasDash = true;
            }
        }

        var slug = sb.ToString().Trim('-');

        if (slug.Length > maxLength)
        {
            slug = slug[..maxLength];
            var cut = slug.LastIndexOf('-');
            if (cut > maxLength / 2)
                slug = slug[..cut];
            slug = slug.Trim('-');
        }

        if (slug.Length == 0)
            slug = "paper";

        if (WindowsReserved.Contains(slug))
            slug = "x-" + slug;

        return slug;
    }

    /// <summary>Appends -2, -3... until <paramref name="exists"/> returns false.</summary>
    public static string Unique(string baseSlug, Func<string, bool> exists)
    {
        if (!exists(baseSlug))
            return baseSlug;

        for (var i = 2; ; i++)
        {
            var candidate = $"{baseSlug}-{i}";
            if (!exists(candidate))
                return candidate;
        }
    }

    private static string RemoveDiacritics(string text)
    {
        var normalized = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        foreach (var c in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
