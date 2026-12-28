using CoffeeCodex.API.Authentication;
using CoffeeCodex.Application.Moderation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeCodex.API.Moderation;

/// <summary>What moderators put right about a cafe.</summary>
[ApiController]
[Route("mod/places/{id:guid}")]
[Authorize(Policy = AuthorizationPolicyNames.ModeratorOrAdmin)]
[Refusals]
public sealed class PlaceModerationController(IPlaceModeration places) : ControllerBase
{
    [HttpPut("status")]
    public async Task<IActionResult> SetStatus(Guid id, [FromBody] SetPlaceStatusCommand command, CancellationToken cancellationToken)
    {
        await places.SetStatusAsync(User.GetSubject()!, id, command, cancellationToken);
        return NoContent();
    }

    [HttpPost("address/check")]
    public Task<AddressCheckDto> CheckAddress(Guid id, [FromBody] CheckAddressCommand command, CancellationToken cancellationToken) =>
        places.CheckAddressAsync(id, command, cancellationToken);

    [HttpPut("address")]
    public async Task<IActionResult> SetAddress(Guid id, [FromBody] SetPlaceAddressCommand command, CancellationToken cancellationToken)
    {
        await places.SetAddressAsync(User.GetSubject()!, id, command, cancellationToken);
        return NoContent();
    }

    [HttpPut("position")]
    public async Task<IActionResult> SetPosition(Guid id, [FromBody] SetPlacePositionCommand command, CancellationToken cancellationToken)
    {
        await places.SetPositionAsync(User.GetSubject()!, id, command, cancellationToken);
        return NoContent();
    }

    [HttpPut("different/{otherId:guid}")]
    public async Task<IActionResult> SetDifferent(Guid id, Guid otherId, CancellationToken cancellationToken)
    {
        await places.SetDifferentAsync(User.GetSubject()!, id, otherId, cancellationToken);
        return NoContent();
    }
}
