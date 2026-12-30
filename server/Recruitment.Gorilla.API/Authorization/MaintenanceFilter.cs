using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Recruitment.Gorilla.API.Services;

namespace Recruitment.Gorilla.API.Authorization;

/// <summary>
/// Marks a non-GET endpoint that keeps working in maintenance mode: signing in and out, the switch itself, and
/// calculations that send a body but save nothing.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AllowDuringMaintenanceAttribute : Attribute;

/// <summary>
/// Refuses every write with a 503 while maintenance mode is on. Global, so a new endpoint is covered without anyone
/// remembering to. A resource filter: it runs after authorization (401 and 403 still win) and before the body is read.
/// </summary>
public class MaintenanceFilter(MaintenanceService maintenance) : IAsyncResourceFilter
{
    /// <summary>What the client recognises the refusal by.</summary>
    public const string Code = "maintenance";

    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        if (!IsAlwaysAllowed(context) && await maintenance.IsEnabledAsync())
        {
            context.Result = new ObjectResult(new
            {
                code = Code,
                message = "The platform is under maintenance. You can view everything, but changes are disabled for now.",
            })
            { StatusCode = StatusCodes.Status503ServiceUnavailable };
            return;
        }
        await next();
    }

    private static bool IsAlwaysAllowed(ResourceExecutingContext context)
    {
        var http = context.HttpContext;
        var method = http.Request.Method;
        return HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method)
            || context.ActionDescriptor.EndpointMetadata.OfType<AllowDuringMaintenanceAttribute>().Any()
            // A pending forced password change blocks every read too (#264), and such a user can reach nothing but
            // change-password. Refusing that as well would lock them out of the app.
            || http.User.FindFirst("must_change_password")?.Value == "true";
    }
}
