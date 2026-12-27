using CoffeeCodex.Application.Sharing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace CoffeeCodex.API.Sharing;

[ApiController]
public sealed class ShareController(IDrinkCards cards) : ControllerBase
{
    /// <summary>The name of the cache rule for pictures.</summary>
    public const string PictureCache = "pictures";

    /// <summary>The picture that chat apps show with a link to a drink. The area can be "all".</summary>
    [HttpGet("/share/{language:regex(^(en|ms)$)}/drinks/{drink}/{area}.jpg")]
    [HttpHead("/share/{language:regex(^(en|ms)$)}/drinks/{drink}/{area}.jpg")]
    [OutputCache(PolicyName = PictureCache)]
    public async Task<IActionResult> GetDrink(string language, string drink, string area, CancellationToken cancellationToken)
    {
        if (await cards.DrawAsync(drink, area, language == "ms", cancellationToken) is not { } card)
        {
            return NotFound();
        }

        if (card.IsComplete)
        {
            Response.Headers.CacheControl = "public, max-age=3600";
        }
        else
        {
            Response.Headers.CacheControl = "no-store";
            if (HttpContext.Features.Get<IOutputCacheFeature>() is { } cache)
            {
                cache.Context.AllowCacheStorage = false;
            }
        }

        return File(card.Jpeg, "image/jpeg");
    }
}
