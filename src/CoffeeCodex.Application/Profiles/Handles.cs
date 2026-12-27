using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CoffeeCodex.Domain.Profiles;

namespace CoffeeCodex.Application.Profiles;

internal static class Handles
{
    private const string SuffixCharacters = "abcdefghjkmnpqrstuvwxyz23456789";

    private static readonly HashSet<string> Reserved =
    [
        "admin", "administrator", "api", "coffee-codex", "coffeecodex", "me", "mod", "moderator", "settings", "support",
    ];

    public static bool IsReserved(string? handle) => handle is not null && Reserved.Contains(handle);

    /// <summary>"Aïsha Binti Ali" becomes "aisha-binti-ali". Returns null when nothing usable is left.</summary>
    public static string? FromName(string name)
    {
        var builder = new StringBuilder();

        foreach (var character in name.Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsAsciiLetterOrDigit(character))
            {
                builder.Append(character);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        // Leaves room for a "-abcde" suffix.
        var slug = builder.ToString();
        slug = slug[..Math.Min(slug.Length, Profile.HandleMaxLength - 6)].Trim('-');

        return slug.Length < Profile.HandleMinLength || IsReserved(slug) ? null : slug;
    }

    /// <summary>A name for people who have not given one, such as "Taster 4821".</summary>
    public static string NewTaster() => $"Taster {RandomNumberGenerator.GetInt32(1000, 10000)}";

    public static string WithSuffix(string handle) =>
        $"{handle}-{RandomNumberGenerator.GetString(SuffixCharacters, 5)}";
}
