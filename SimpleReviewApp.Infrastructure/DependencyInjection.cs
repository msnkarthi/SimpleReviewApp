using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SimpleReviewApp.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers EF Core, storage and messaging. EF Core arrives in phase 1.</summary>
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration) => services;
}
