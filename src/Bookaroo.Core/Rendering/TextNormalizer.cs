using System.Globalization;
using System.Text.RegularExpressions;
using Bookaroo.Core.Models;

namespace Bookaroo.Core.Rendering;

/// <summary>
/// Repairs text some models emit with double-escaped unicode: the model writes
/// "\\u00f9" in the JSON, which survives parsing as the literal string "ù"
/// instead of "ù". Decodes any such residual \uXXXX (and \xXX) escapes.
/// </summary>
public static partial class TextNormalizer
{
    [GeneratedRegex(@"\\u([0-9a-fA-F]{4})|\\x([0-9a-fA-F]{2})")]
    private static partial Regex EscapeSequence();

    public static string Decode(string text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains('\\'))
            return text;

        return EscapeSequence().Replace(text, m =>
        {
            var hex = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            return ((char)int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString();
        });
    }

    /// <summary>Returns the paper with every human-readable text field decoded.</summary>
    public static PaperDocument Normalize(PaperDocument paper) => paper with
    {
        Title = Decode(paper.Title),
        Abstract = Decode(paper.Abstract),
        Conclusions = Decode(paper.Conclusions),
        Sections = [.. paper.Sections.Select(s => s with
        {
            Heading = Decode(s.Heading),
            Content = Decode(s.Content),
        })],
    };
}
