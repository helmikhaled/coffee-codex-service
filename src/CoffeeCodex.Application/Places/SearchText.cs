using System.Text;
using System.Text.RegularExpressions;

namespace CoffeeCodex.Application.Places;

public static partial class SearchText
{
    /// <summary>One spelling for stored names and typed searches: "Café O'Briens" becomes "cafe obriens".</summary>
    public static string From(params IEnumerable<string?> parts)
    {
        var joined = string.Join(' ', parts.Where(part => !string.IsNullOrWhiteSpace(part)));
        var plain = MarksAndApostrophes().Replace(joined.Normalize(NormalizationForm.FormKD), string.Empty);
        return NotLetterOrDigit().Replace(plain.ToLowerInvariant(), " ").Trim();
    }

    /// <summary>Empty when a name has no Latin letters or digits.</summary>
    public static string Slug(string text)
    {
        var slug = NotSlug().Replace(From(text), "-");
        return slug[..Math.Min(slug.Length, 70)].Trim('-');
    }

    [GeneratedRegex(@"[\p{M}'’`]")]
    private static partial Regex MarksAndApostrophes();

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NotLetterOrDigit();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotSlug();
}
