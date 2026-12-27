using CoffeeCodex.API.Authentication;
using CoffeeCodex.API.Profiles;
using CoffeeCodex.Application.Moderation;
using CoffeeCodex.Domain.Moderation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoffeeCodex.API.Moderation;

/// <summary>What members report, and what moderators decide about it.</summary>
[ApiController]
[Authorize]
[Refusals]
public sealed class ReportsController(IReportService reports, SignedInMember member) : ControllerBase
{
    [HttpPost("/me/reports")]
    public async Task<IActionResult> Report([FromBody] ReportCommand command, CancellationToken cancellationToken)
    {
        await reports.ReportAsync(await member.EnsureProfileAsync(HttpContext, cancellationToken), command, cancellationToken);
        return NoContent();
    }

    [HttpGet("/mod/reports")]
    [Authorize(Policy = AuthorizationPolicyNames.ModeratorOrAdmin)]
    public Task<IReadOnlyList<ReportedItemDto>> GetOpen(CancellationToken cancellationToken) => reports.GetOpenAsync(cancellationToken);

    [HttpPost("/mod/reports/{target}/{id:guid}")]
    [Authorize(Policy = AuthorizationPolicyNames.ModeratorOrAdmin)]
    public async Task<IActionResult> Decide(
        ReportTarget target,
        Guid id,
        [FromBody] DecideReportCommand command,
        CancellationToken cancellationToken)
    {
        await reports.DecideAsync(User.GetSubject()!, target, id, command, cancellationToken);
        return NoContent();
    }
}
