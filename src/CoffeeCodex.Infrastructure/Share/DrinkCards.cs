using System.Globalization;
using CoffeeCodex.Application.Places;
using CoffeeCodex.Application.Sharing;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace CoffeeCodex.Infrastructure.Share;

/// <summary>
/// Writes the answer on a picture of the drink. The pictures come from the app, see tools/draw-share-backgrounds.mjs there.
/// </summary>
internal sealed class DrinkCards(ICatalogSearch search, TimeProvider timeProvider, ILogger<DrinkCards> logger) : IDrinkCards
{
    private const string AllAreas = "all";
    private const float Left = 72;
    private const float Right = 736;

    // Drawing takes about 10 MB, and the service has little memory.
    private static readonly SemaphoreSlim Room = new(2);
    private static readonly SKColor Ink = new(32, 19, 14);
    private static readonly SKColor Soft = Ink.WithAlpha(189);
    private static readonly SKTypeface Medium = LoadFont(500);
    private static readonly SKTypeface Semibold = LoadFont(600);

    public async Task<DrinkCard?> DrawAsync(string drink, string area, bool isMalay, CancellationToken cancellationToken)
    {
        if (StartingLists.AllDrinks.FirstOrDefault(item => item.Slug == drink) is not { } found
            || (area != AllAreas && StartingLists.FindArea(area) is null))
        {
            return null;
        }

        var areaName = area == AllAreas ? null : StartingLists.AreaName(area);
        IReadOnlyList<(string Name, decimal Score)>? winners = null;
        try
        {
            var answer = await search.FindForDrinkAsync(drink, new DrinkPlacesQuery(areaName is null ? null : area, null, null), cancellationToken);
            winners = answer!.Places
                .Where(place => place.DrinkRating is not null)
                .Take(3)
                .Select(place => (place.Place.Name, place.DrinkRating!.Value))
                .ToList();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "The scores for a preview picture could not be read");
        }

        await Room.WaitAsync(cancellationToken);
        try
        {
            return new DrinkCard(Draw(found.Slug, Title(found.Name, areaName, isMalay), winners, isMalay), winners is not null);
        }
        finally
        {
            Room.Release();
        }
    }

    private static string Title(string drink, string? area, bool isMalay) => (area, isMalay) switch
    {
        (null, false) => $"Best {drink} in Klang Valley",
        (null, true) => $"{drink} terbaik di Lembah Klang",
        (_, false) => $"Best {drink} near {area}",
        _ => $"{drink} terbaik dekat {area}",
    };

    private byte[] Draw(string drink, string title, IReadOnlyList<(string Name, decimal Score)>? winners, bool isMalay)
    {
        using var background = SKImage.FromEncodedData(Resource($"share/{drink}.webp"));
        using var surface = SKSurface.Create(new SKImageInfo(1200, 630, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using var ink = new SKPaint { Color = Ink, IsAntialias = true };
        using var soft = new SKPaint { Color = Soft, IsAntialias = true };
        using var line = new SKPaint { Color = Ink.WithAlpha(46), StrokeWidth = 2 };
        using var large = new SKFont(Medium, 68);
        using var text = new SKFont(Semibold, 36);
        using var small = new SKFont(Semibold, 28);
        var canvas = surface.Canvas;
        canvas.DrawImage(background, 0, 0, SKSamplingOptions.Default);

        var y = 58f;
        foreach (var part in Wrap(title, large, Right - Left))
        {
            canvas.DrawText(part, Left - 3, y += 72, SKTextAlign.Left, large, ink);
        }

        y += 34;
        foreach (var (name, score) in winners ?? [])
        {
            canvas.DrawLine(Left, y, Right, y, line);
            var scoreText = score.ToString("0.0", CultureInfo.InvariantCulture);
            canvas.DrawText(scoreText, Right, y + 50, SKTextAlign.Right, text, ink);
            canvas.DrawText(Shorten(name, text, Right - Left - 100), Left, y + 50, SKTextAlign.Left, text, ink);
            y += 74;
        }

        if (winners is { Count: 0 })
        {
            canvas.DrawText(isMalay ? "Belum ada juara. Pernah jumpa yang sedap?" : "No winner yet. Had a good one?", Left, y + 32, SKTextAlign.Left, small, soft);
        }

        canvas.DrawText("coffeecodex.my", Left, 578, SKTextAlign.Left, small, ink);
        var month = timeProvider.GetUtcNow().ToOffset(TimeSpan.FromHours(8))
            .ToString("MMMM yyyy", CultureInfo.GetCultureInfo(isMalay ? "ms-MY" : "en-GB"));
        canvas.DrawText(month, Right, 578, SKTextAlign.Right, small, soft);

        using var image = surface.Snapshot();
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 88);
        return jpeg.ToArray();
    }

    private static IEnumerable<string> Wrap(string text, SKFont font, float width)
    {
        var line = string.Empty;
        foreach (var word in text.Split(' '))
        {
            var longer = line.Length == 0 ? word : $"{line} {word}";
            if (line.Length > 0 && font.MeasureText(longer) > width)
            {
                yield return line;
                longer = word;
            }

            line = longer;
        }

        yield return line;
    }

    /// <summary>Leaves out letters that the font does not have, such as the Chinese name after the Latin one.</summary>
    private static string Shorten(string name, SKFont font, float width)
    {
        var known = string.Concat(name.EnumerateRunes().Where(rune => font.ContainsGlyph(rune.Value)));
        var text = string.Join(' ', known.Replace("()", string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (font.MeasureText(text) <= width)
        {
            return text;
        }

        while (text.Length > 1 && font.MeasureText($"{text}…") > width)
        {
            text = text[..^1].TrimEnd();
        }

        return $"{text}…";
    }

    private static Stream? Resource(string name) => typeof(DrinkCards).Assembly.GetManifestResourceStream(name);

    /// <summary>The font of the app comes along, because the server has none. One file holds every weight.</summary>
    private static SKTypeface LoadFont(int weight)
    {
        using var font = SKTypeface.FromStream(Resource("share/AlbertSans.ttf")!);
        return font.Clone([new SKFontVariationPositionCoordinate { Axis = SKFourByteTag.Parse("wght"), Value = weight }]);
    }
}
