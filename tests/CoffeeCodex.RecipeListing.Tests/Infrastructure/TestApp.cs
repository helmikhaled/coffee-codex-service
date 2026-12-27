using Azure.Storage.Blobs;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Application.Profiles;
using CoffeeCodex.Domain.Places;
using CoffeeCodex.Domain.Profiles;
using CoffeeCodex.Domain.Recipes;
using CoffeeCodex.Infrastructure;
using CoffeeCodex.Infrastructure.Places;
using CoffeeCodex.Infrastructure.ReadModels;
using CoffeeCodex.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoffeeCodex.RecipeListing.Tests.Infrastructure;

/// <summary>The real services on their own empty tables, without the background work.</summary>
internal sealed class TestApp : IAsyncDisposable
{
    private readonly ServiceProvider _services;

    private TestApp(ServiceProvider services, FakeMap map, string prefix)
    {
        _services = services;
        Map = map;
        Prefix = prefix;
    }

    public string Prefix { get; }

    /// <summary>Down, until a test gives it an answer.</summary>
    public FakeMap Map { get; }

    public TableStorage Storage => _services.GetRequiredService<TableStorage>();

    public Catalogue Catalogue => _services.GetRequiredService<Catalogue>();

    public Members Members => _services.GetRequiredService<Members>();

    public ReadModelBuilder ReadModels => _services.GetRequiredService<ReadModelBuilder>();

    public NightlyJob Nightly => _services.GetRequiredService<NightlyJob>();

    public MemberChanges Changes => _services.GetRequiredService<MemberChanges>();

    /// <param name="prefix">Give one app's prefix to another, and they are two copies of the API on the same data.</param>
    public static async Task<TestApp> StartAsync(TimeProvider? clock = null, string? prefix = null)
    {
        prefix ??= NewPrefix();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Settings(prefix)).Build();
        var map = new FakeMap();
        var collection = new ServiceCollection()
            .AddSingleton(clock ?? TimeProvider.System)
            .AddInfrastructureServices(configuration);
        collection.AddHttpClient<StreetFinder>().ConfigurePrimaryHttpMessageHandler(() => map);
        var services = collection.BuildServiceProvider();
        await services.InitializeStorageAsync();
        var app = new TestApp(services, map, prefix);
        app.Changes.Delay = TimeSpan.Zero;
        return app;
    }

    public static string NewPrefix() => $"t{Guid.NewGuid():N}"[..16];

    public static Dictionary<string, string?> Settings(string prefix) => new()
    {
        ["Storage:Account"] = null,
        ["Storage:ConnectionString"] = LocalStorage.ConnectionString,
        ["Storage:Prefix"] = prefix,
        ["Storage:RunWorker"] = "false",
        ["Accounts:EmailKey"] = "not-a-secret-only-for-these-tests",
    };

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    /// <summary>As in one request.</summary>
    public async Task<T> UseAsync<TService, T>(Func<TService, Task<T>> use)
        where TService : notnull
    {
        await using var scope = _services.CreateAsyncScope();
        return await use(scope.ServiceProvider.GetRequiredService<TService>());
    }

    /// <summary>What the background worker does within seconds of a change.</summary>
    public async Task WorkAsync()
    {
        while (await _services.GetRequiredService<ReadModelWorker>().HandleAsync(default) > 0)
        {
        }
    }

    /// <param name="emailKey">Null for someone without a confirmed address.</param>
    public async Task<Guid> AddPersonAsync(string name, DateTime createdAt, ProfileRole role = ProfileRole.Member, string? emailKey = "own")
    {
        var profile = new Profile
        {
            Id = Guid.CreateVersion7(),
            Auth0Subject = name,
            Handle = name,
            DisplayName = name,
            Role = role,
            EmailKey = emailKey == "own" ? $"key-{name}" : emailKey,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
        };
        Assert.True(await UseAsync((IProfileRepository profiles) => profiles.TryAddAsync(profile, default)));
        return profile.Id;
    }

    public async Task<Guid> AddPlaceAsync(string name, DateTime createdAt, string? searchText = null)
    {
        var place = NewPlace(name, createdAt, searchText);
        await AddAsync(Catalogue.PlacePartition, place.Id, place);
        return place.Id;
    }

    public static Place NewPlace(string name, DateTime createdAt, string? searchText = null) => new()
    {
        Id = Guid.CreateVersion7(),
        Slug = SearchText.Slug(name),
        Name = name,
        SearchText = searchText ?? SearchText.From(name),
        AreaSlug = "bangsar",
        CreatedAt = createdAt,
        UpdatedAt = createdAt,
    };

    public async Task<Guid> AddRecipeAsync(string title, RecipeStatus status, DateTime createdAt, Guid? ownerId = null)
    {
        var recipe = new Recipe
        {
            Id = Guid.CreateVersion7(),
            Title = title,
            Description = title,
            Category = RecipeCategory.Modern,
            Slug = SearchText.Slug(title),
            Author = new Author(ownerId ?? Guid.NewGuid(), "Author", null),
            OwnerProfileId = ownerId,
            Status = status,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
        };
        await AddAsync(Catalogue.RecipePartition, recipe.Id, recipe);
        return recipe.Id;
    }

    public async Task AddAsync(string partition, Guid id, object value)
    {
        await Catalogue.SaveAsync(partition, [Change.Add(Catalogue.Key(id), value)], default);
        await Catalogue.Places.RefreshAsync(default);
        await Catalogue.Recipes.RefreshAsync(default);
    }

    public async Task<List<Place>> PlacesAsync() =>
        (await Catalogue.Places.RefreshAsync(default)).Values.Select(row => row.Value).ToList();

    public async Task<List<string>> PhotoFileNamesAsync()
    {
        var names = new List<string>();
        await foreach (var file in _services.GetRequiredKeyedService<BlobContainerClient>(StorageSetup.PhotoContainer).GetBlobsAsync())
        {
            names.Add(file.Name);
        }

        return names;
    }

    public async Task<Member> MemberAsync(string subject) => await Members.LoadAsync(subject, default);
}
