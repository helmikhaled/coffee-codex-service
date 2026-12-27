using CoffeeCodex.Application;
using CoffeeCodex.Application.Cups;
using CoffeeCodex.Application.Photos;
using CoffeeCodex.Domain.Cups;
using CoffeeCodex.Domain.Photos;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure.Storage;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

/// <summary>Photos of cups, and the limits on uploads.</summary>
public sealed class PhotoServiceTest : IAsyncLifetime
{
    /// <summary>Starts like a WebP image, which is all the service looks at.</summary>
    internal static readonly byte[] WebP = [.. "RIFF"u8, 4, 0, 0, 0, .. "WEBPVP8 "u8];

    private readonly FixedClock _clock = new();
    private TestApp _app = null!;
    private Guid _cup;

    public async Task InitializeAsync()
    {
        _app = await TestApp.StartAsync(_clock);
        var now = _clock.Now.UtcDateTime;
        await _app.AddPersonAsync("ali", now);
        await _app.AddPersonAsync("siti", now);
        await _app.AddPersonAsync("mod", now, ProfileRole.Moderator);
        var recipe = await _app.AddRecipeAsync("Kopi", RecipeStatus.Live, now);
        var command = new LogCupCommand(null, null, null, Reaction.Loved, null, false, [], recipe);
        _cup = (await _app.UseAsync((ICupService cups) => cups.LogAsync("ali", command, default))).Saved!.Id;
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task CupPhoto_IsOnlyForItsOwner_AndIsDeletedWithTheCup()
    {
        await RefusedAsync(RefusalReason.NotFound, photos => photos.SetCupPhotoAsync("siti", _cup, WebP, default));
        var first = await UseAsync(photos => photos.SetCupPhotoAsync("ali", _cup, WebP, default));
        Assert.NotNull(await UseAsync(photos => photos.GetForMemberAsync("ali", first, default)));
        Assert.Null(await UseAsync(photos => photos.GetForMemberAsync("siti", first, default)));
        Assert.Null(await UseAsync(photos => photos.GetForMemberAsync("mod", first, default)));
        Assert.Null(await UseAsync(photos => photos.GetPublicAsync(first, default)));

        var second = await UseAsync(photos => photos.SetCupPhotoAsync("ali", _cup, WebP, default));
        Assert.Equal([second], await PhotoIdsAsync());
        Assert.False(await UseAsync(photos => photos.RemoveCupPhotoAsync("siti", _cup, default)));
        Assert.True(await UseAsync(photos => photos.RemoveCupPhotoAsync("ali", _cup, default)));
        Assert.Empty(await PhotoIdsAsync());

        await UseAsync(photos => photos.SetCupPhotoAsync("ali", _cup, WebP, default));
        Assert.NotNull(Assert.Single(await _app.UseAsync((ICupService cups) => cups.GetListAsync("ali", default))).PhotoId);
        Assert.True(await _app.UseAsync((ICupService cups) => cups.RemoveAsync("ali", _cup, default)));
        Assert.Empty(await PhotoIdsAsync());
    }

    [Fact]
    public async Task Upload_RefusesOtherFiles_AndStopsAtTheLimits()
    {
        byte[][] refused = [[], "<svg onload=alert(1)>"u8.ToArray(), [0x89, 0x50, 0x4E, 0x47], [.. WebP, .. new byte[Photo.MaxBytes]]];
        foreach (var content in refused)
        {
            await RefusedAsync(RefusalReason.Invalid, photos => photos.AddAsync("ali", content, default));
        }

        await UseAsync(photos => photos.AddAsync("ali", [0xFF, 0xD8, 0xFF, 0xE0], default));
        for (var count = 1; count < 40; count++)
        {
            await UseAsync(photos => photos.AddAsync("ali", WebP, default));
        }

        await RefusedAsync(RefusalReason.DailyLimit, photos => photos.AddAsync("ali", WebP, default));
    }

    [Fact]
    public async Task UnusedUploads_AreDeletedAfterAWeek()
    {
        await UseAsync(photos => photos.AddAsync("ali", WebP, default));
        var used = await UseAsync(photos => photos.SetCupPhotoAsync("ali", _cup, WebP, default));
        _clock.Now = _clock.Now.AddDays(8);
        var latest = await UseAsync(photos => photos.AddAsync("siti", WebP, default));
        await _app.Nightly.RunIfDueAsync(default);

        Assert.Equal(new[] { used, latest }.Order(), (await PhotoIdsAsync()).Order());
    }

    /// <summary>What members have, after checking that exactly those files are stored.</summary>
    private async Task<List<Guid>> PhotoIdsAsync()
    {
        var files = await _app.PhotoFileNamesAsync();
        var ids = new List<Guid>();
        foreach (var person in new[] { "ali", "siti", "mod" })
        {
            ids.AddRange((await _app.MemberAsync(person)).Photos.Keys);
        }

        Assert.Equal(ids.Select(Catalogue.Key).Order(), files.Order());
        return ids;
    }

    private async Task RefusedAsync<T>(RefusalReason reason, Func<IPhotoService, Task<T>> action) =>
        Assert.Equal(reason, (await Assert.ThrowsAsync<RefusedException>(() => UseAsync(action))).Reason);

    private Task<T> UseAsync<T>(Func<IPhotoService, Task<T>> action) => _app.UseAsync(action);

    private sealed class FixedClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 26, 4, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
