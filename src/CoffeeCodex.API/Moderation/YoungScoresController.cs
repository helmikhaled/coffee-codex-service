using CoffeeCodex.API.Authentication;
using CoffeeCodex.Application.Moderation;
using CoffeeCodex.Application.Profiles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeCodex.API.Moderation;

public sealed record LeaveOutRequest(bool IsLeftOut);

/// <summary>Scores that rest on new accounts, and whose scores do not count.</summary>
[ApiController]
[Authorize(Policy = AuthorizationPolicyNames.ModeratorOrAdmin)]
public sealed class YoungScoresController(IYoungScores youngScores, ProfileService profiles) : ControllerBase
{
    [HttpGet("/mod/young-scores")]
    public Task<YoungScoresDto> Get(CancellationToken cancellationToken) => youngScores.GetAsync(cancellationToken);

    [HttpPut("/mod/members/{id:guid}/left-out")]
    public async Task<IActionResult> LeaveOut(Guid id, [FromBody] LeaveOutRequest request, CancellationToken cancellationToken) =>
        await profiles.LeaveOutAsync(User.GetSubject()!, id, request.IsLeftOut, cancellationToken) switch
        {
            LeaveOutResult.Changed => NoContent(),
            LeaveOutResult.NotAMember => Problem("Only an admin can change what a moderator may do.", statusCode: StatusCodes.Status409Conflict),
            _ => NotFound(),
        };
}
