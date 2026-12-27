using CoffeeCodex.Infrastructure.Profiles;
using Microsoft.Extensions.Configuration;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

public sealed class EmailReaderTest
{
    private readonly EmailReader _reader = NewReader("a-key-that-is-only-for-this-one-test");

    [Theory]
    [InlineData("ali.baba@gmail.com", " Ali.Baba@Gmail.com ")]
    [InlineData("ali.baba@gmail.com", "alibaba+kopi@googlemail.com")]
    [InlineData("ali@outlook.com", "ali+kopi@outlook.com")]
    public void OnePerson_HasOneKey(string one, string other) => Assert.Equal(_reader.Read(one), _reader.Read(other));

    [Theory]
    [InlineData("ali.baba@outlook.com", "alibaba@outlook.com")]
    [InlineData("ali@example.com", "ali+kopi@example.com")]
    [InlineData("ali@example.com", "ali@example.org")]
    public void AddressesThatCanBelongToTwoPeople_StayApart(string one, string other) =>
        Assert.NotEqual(_reader.Read(one)!.Key, _reader.Read(other)!.Key);

    [Theory]
    [InlineData(null)]
    [InlineData("ali")]
    [InlineData("@example.com")]
    [InlineData("ali@")]
    public void SomethingElse_IsNoAddress(string? text) => Assert.Null(_reader.Read(text));

    [Fact]
    public void ThrowawayDomains_AreKnown_WithTheirSubdomains()
    {
        Assert.True(_reader.Read("a@mailinator.com")!.IsThrowaway);
        Assert.True(_reader.Read("a@some.mailinator.com")!.IsThrowaway);
        Assert.All(["gmail.com", "icloud.com", "privaterelay.appleid.com", "yahoo.com.my"], domain => Assert.False(_reader.Read($"a@{domain}")!.IsThrowaway));
    }

    [Fact]
    public void TheKey_IsNeeded_AndChangesTheFingerprint()
    {
        var fingerprint = _reader.Read("ali@example.com")!.Key;
        Assert.DoesNotContain("ali", fingerprint);
        Assert.NotEqual(fingerprint, NewReader("another-key-that-is-long-enough-to-use").Read("ali@example.com")!.Key);
        Assert.Throws<InvalidOperationException>(() => NewReader("short"));
        Assert.Throws<InvalidOperationException>(() => NewReader(null));
    }

    private static EmailReader NewReader(string? key) => new(
        new ConfigurationBuilder().AddInMemoryCollection([new("Accounts:EmailKey", key)]).Build());
}
