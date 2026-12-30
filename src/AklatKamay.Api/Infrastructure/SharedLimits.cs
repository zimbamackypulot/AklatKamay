using System.Security.Claims;
using AklatKamay.Api.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Microsoft.Extensions.Options;

namespace AklatKamay.Api.Infrastructure;

/// <summary>The long limits, counted in the database so restarts and extra copies do not reset them.</summary>
public static class SharedLimits
{
    public static void UseSharedLimits(this WebApplication app) => app.Use(async (context, next) =>
    {
        var settings = context.RequestServices.GetRequiredService<IOptions<AppOptions>>().Value;
        var client = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var path = context.Request.Path;

        (string Key, int Max, TimeSpan Window)? rule = null;
        if (path.Equals(ApiRoutes.Register, StringComparison.OrdinalIgnoreCase))
            rule = ("signup:" + client, settings.SignUpsPerHour, TimeSpan.FromHours(1));
        // Stops the resend button being used to flood someone's inbox.
        else if (path.Equals(ApiRoutes.ResendConfirmation, StringComparison.OrdinalIgnoreCase))
            rule = ("resend:" + client, 3, TimeSpan.FromHours(1));
        else if (HttpMethods.IsPost(context.Request.Method) && path.StartsWithSegments("/api/text"))
            rule = ("ai:" + (context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? client), settings.AiRequestsPerDay, TimeSpan.FromDays(1));

        if (rule is { } limit && await context.RequestServices.GetRequiredService<StateStore>().IncrementAsync(limit.Key, limit.Window) > limit.Max)
        {
            await context.RequestServices.GetRequiredService<AdminAlerts>().ClientRateLimitedAsync();
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            await context.Response.WriteAsJsonAsync(Result<object>.Fail("Too many requests. Wait a while and try again.", ErrorKind.RateLimited));
            return;
        }

        await next(context);
    });
}
