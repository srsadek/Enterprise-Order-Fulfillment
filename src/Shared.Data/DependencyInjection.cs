using Microsoft.Extensions.DependencyInjection;
using Shared.Data.Spanner;

namespace Shared.Data;

public static class DependencyInjection
{
    /// <summary>Registers the shared Spanner executor with the supplied connection string.</summary>
    public static IServiceCollection AddSpannerExecutor(this IServiceCollection services, string connectionString)
    {
        services.AddSingleton<ISpannerDbExecutor>(_ => new SpannerDbExecutor(connectionString));
        return services;
    }
}
