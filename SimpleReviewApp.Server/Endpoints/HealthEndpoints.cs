using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace SimpleReviewApp.Server.Endpoints;

public static class HealthEndpoints
{
    public const string ReadyTag = "ready";

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder routes)
    {
        // Live: the process responds. It checks no dependencies, so a database
        // outage doesn't make Azure restart healthy instances.
        routes.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });

        // Ready: dependencies tagged "ready" are reachable. The database joins in phase 1.
        routes.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains(ReadyTag),
        });

        return routes;
    }
}
