using Microsoft.Extensions.DependencyInjection;

namespace SimpleReviewApp.Application;

public static class DependencyInjection
{
    /// <summary>Registers use-case handlers. The first ones arrive in phase 1.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services) => services;
}
