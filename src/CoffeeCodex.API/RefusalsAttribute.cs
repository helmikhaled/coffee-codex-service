using CoffeeCodex.Application;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CoffeeCodex.API;

/// <summary>Turns a refused request into the matching status code and reason.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class RefusalsAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        if (context.Exception is not RefusedException exception)
        {
            return;
        }

        var status = exception.Reason switch
        {
            RefusalReason.NotFound => StatusCodes.Status404NotFound,
            RefusalReason.DailyLimit => StatusCodes.Status429TooManyRequests,
            RefusalReason.Changed => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest,
        };
        context.Result = new ObjectResult(new ProblemDetails { Status = status, Detail = exception.Message }) { StatusCode = status };
    }
}
