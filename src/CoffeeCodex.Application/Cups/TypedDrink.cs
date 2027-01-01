using System.Text.RegularExpressions;

namespace CoffeeCodex.Application.Cups;

/// <summary>A drink that is not on our list, as someone typed it.</summary>
public static partial class TypedDrink
{
    /// <summary>Whether everyone may see it. A link, an address or a phone number is not a drink.</summary>
    public static bool CanShow(string name) => !Contact().IsMatch(name);

    [GeneratedRegex(@"[@/\\<>]|www\.|\.[a-z]{2,}|(\d[\s-]?){6,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Contact();
}
