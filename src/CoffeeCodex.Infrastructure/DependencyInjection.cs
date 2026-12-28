using CoffeeCodex.Application.Cups;
using CoffeeCodex.Application.Moderation;
using CoffeeCodex.Application.Photos;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Application.Profiles;
using CoffeeCodex.Application.Recipes;
using CoffeeCodex.Application.Recipes.Commands.RecordRecipeView;
using CoffeeCodex.Application.Recipes.Queries.GetRandomRecipe;
using CoffeeCodex.Application.Recipes.Queries.GetRecipeDetail;
using CoffeeCodex.Application.Recipes.Queries.GetRecipes;
using CoffeeCodex.Application.Sharing;
using CoffeeCodex.Infrastructure.Cups;
using CoffeeCodex.Infrastructure.Moderation;
using CoffeeCodex.Infrastructure.Photos;
using CoffeeCodex.Infrastructure.Places;
using CoffeeCodex.Infrastructure.Profiles;
using CoffeeCodex.Infrastructure.ReadModels;
using CoffeeCodex.Infrastructure.Recipes;
using CoffeeCodex.Infrastructure.Share;
using CoffeeCodex.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CoffeeCodex.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddStorage(configuration);
        services.AddSingleton<PhotoFiles>();
        services.AddSingleton<ModerationLog>();
        services.AddSingleton<Reports>();
        services.AddSingleton<DeletedAccounts>();
        services.AddSingleton<MemberChanges>();
        services.AddSingleton<Contributions>();
        services.AddSingleton<ReadModelBuilder>();
        services.AddSingleton<NightlyJob>();
        services.AddSingleton<ReadModelWorker>();
        if (configuration["Storage:RunWorker"] != "false" && !StorageSetup.IsReadOnly(configuration))
        {
            services.AddHostedService(provider => provider.GetRequiredService<ReadModelWorker>());
        }

        services.AddScoped<RecipeReader>();
        services.AddScoped<IRecipeViewRecorder>(provider => provider.GetRequiredService<RecipeReader>());
        services.AddScoped<IRecipeDetailReader>(provider => provider.GetRequiredService<RecipeReader>());
        services.AddScoped<IRecipeRandomReader>(provider => provider.GetRequiredService<RecipeReader>());
        services.AddScoped<IRecipeSummaryReader>(provider => provider.GetRequiredService<RecipeReader>());
        services.AddScoped<IRecipeService, RecipeService>();
        services.AddScoped<IProfileRepository, ProfileRepository>();
        services.AddScoped<ICatalogSearch, CatalogSearch>();
        services.AddScoped<ICupService, CupService>();
        services.AddScoped<MenuService>();
        services.AddScoped<IMenuService>(provider => provider.GetRequiredService<MenuService>());
        services.AddScoped<IPhotoService, PhotoService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IAccountDeletion, AccountDeletion>();
        services.AddScoped<IYoungScores, YoungScores>();
        services.AddScoped<IOverview, Overview>();
        services.AddScoped<IPlaceModeration, PlaceModeration>();
        services.AddScoped<IDrinkCards, DrinkCards>();
        services.AddSingleton<IEmailReader>(new EmailReader(configuration));
        services.AddHttpClient<IIdentityProfileReader, Auth0IdentityProfileReader>(client =>
            client.Timeout = TimeSpan.FromSeconds(5));
        services.AddHttpClient<IPlaceLinkReader, GoogleLinkReader>(client => client.Timeout = TimeSpan.FromSeconds(5))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddSingleton<StreetQueue>();
        services.AddScoped<StreetPositions>();
        services.AddHttpClient<StreetFinder>(client =>
            client.DefaultRequestHeaders.UserAgent.ParseAdd("coffee-place-lookup/1.0"));
        services.AddHttpClient<IPlaceImporter, PlaceImporter>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(60);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("coffee-place-import/1.0");
        });

        return services;
    }
}
