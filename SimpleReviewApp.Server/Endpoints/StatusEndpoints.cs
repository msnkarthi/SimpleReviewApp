namespace SimpleReviewApp.Server.Endpoints;

public sealed record StatusResponse(string Status, DateTimeOffset ServerTime);

public static class StatusEndpoints
{
    public static IEndpointRouteBuilder MapStatusEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/v1/status", (TimeProvider clock) =>
                TypedResults.Ok(new StatusResponse("ok", clock.GetUtcNow())))
            .WithName("GetStatus")
            .WithTags("Status")
            .WithSummary("Confirms that the API can be reached.");

        return routes;
    }
}
