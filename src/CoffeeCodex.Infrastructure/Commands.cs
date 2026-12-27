using CoffeeCodex.Application.Places;
using CoffeeCodex.Infrastructure.Places;
using CoffeeCodex.Infrastructure.ReadModels;
using Microsoft.Extensions.DependencyInjection;

namespace CoffeeCodex.Infrastructure;

/// <summary>Jobs that run once from the command line and stop, without starting the API.</summary>
public static class Commands
{
    /// <summary>Returns null when the arguments are not a command.</summary>
    public static async Task<string?> RunCommandAsync(this IServiceProvider services, string[] args)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        switch (args)
        {
            case ["import-places"]:
                return $"{await provider.GetRequiredService<IPlaceImporter>().ImportFromMapAsync(default)}";

            case ["import-places", var path]:
                await using (var file = File.OpenRead(path))
                {
                    return $"{await provider.GetRequiredService<IPlaceImporter>().ImportAsync(file, default)}";
                }

            case ["import-menus", var path]:
                await using (var file = File.OpenRead(path))
                {
                    return $"Saved {await provider.GetRequiredService<MenuService>().ImportAsync(file, default)} menus.";
                }

            case ["find-positions"]:
                return string.Join(Environment.NewLine, await provider.GetRequiredService<StreetPositions>().FindAsync(save: false, default));

            case ["find-positions", "save"]:
                return string.Join(Environment.NewLine, await provider.GetRequiredService<StreetPositions>().FindAsync(save: true, default));

            case ["rebuild-read-models"]:
                await provider.GetRequiredService<ReadModelBuilder>().RebuildAllAsync(default);
                return "Ratings, prices and counts are rebuilt.";

            case ["back-up"]:
                return $"Saved {await provider.GetRequiredService<NightlyJob>().BackUpAsync(default)}.";

            case ["restore", var name]:
                return $"Added {await provider.GetRequiredService<NightlyJob>().RestoreAsync(name, default)} missing rows.";

            default:
                return null;
        }
    }
}
