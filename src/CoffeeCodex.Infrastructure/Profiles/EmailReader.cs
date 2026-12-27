using System.Security.Cryptography;
using System.Text;
using CoffeeCodex.Application.Profiles;
using Microsoft.Extensions.Configuration;

namespace CoffeeCodex.Infrastructure.Profiles;

/// <summary>Turns an address into a fingerprint. Without the key, nobody can test which addresses are in our data.</summary>
internal sealed class EmailReader : IEmailReader
{
    private const int KeyMinLength = 32;

    /// <summary>These send "name+anything" to "name". Elsewhere it can be someone else's address.</summary>
    private static readonly HashSet<string> IgnoresPlus =
    [
        "gmail.com", "outlook.com", "hotmail.com", "live.com", "icloud.com", "me.com", "mac.com",
        "proton.me", "protonmail.com", "pm.me", "fastmail.com",
    ];

    /// <summary>From github.com/disposable-email-domains/disposable-email-domains (CC0).</summary>
    private static readonly Lazy<HashSet<string>> ThrowawayDomains = new(ReadThrowawayDomains);

    private readonly byte[] _key;

    public EmailReader(IConfiguration configuration)
    {
        var key = configuration["Accounts:EmailKey"];
        _key = key?.Length >= KeyMinLength
            ? Encoding.UTF8.GetBytes(key)
            : throw new InvalidOperationException($"Set 'Accounts:EmailKey' to a random text of at least {KeyMinLength} characters.");
    }

    public EmailIdentity? Read(string? email)
    {
        var address = email?.Trim().ToLowerInvariant() ?? string.Empty;
        var at = address.LastIndexOf('@');
        if (at < 1 || at == address.Length - 1)
        {
            return null;
        }

        var (name, domain) = (address[..at], address[(at + 1)..]);
        domain = domain == "googlemail.com" ? "gmail.com" : domain;
        if (IgnoresPlus.Contains(domain) && name.IndexOf('+') is > 0 and var plus)
        {
            name = name[..plus];
        }

        name = domain == "gmail.com" ? name.Replace(".", string.Empty) : name;
        var key = Convert.ToHexStringLower(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes($"{name}@{domain}")));
        return new EmailIdentity(key, IsThrowaway(domain));
    }

    private static bool IsThrowaway(string domain)
    {
        for (var rest = domain; rest.Contains('.'); rest = rest[(rest.IndexOf('.') + 1)..])
        {
            if (ThrowawayDomains.Value.Contains(rest))
            {
                return true;
            }
        }

        return false;
    }

    private static HashSet<string> ReadThrowawayDomains()
    {
        using var reader = new StreamReader(typeof(EmailReader).Assembly.GetManifestResourceStream("throwaway-domains.txt")!);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
    }
}
