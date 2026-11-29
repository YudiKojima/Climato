using Climato.Provider.Api.Errors;
using Climato.Provider.Api.Security;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Climato.Provider.Api;

public static class DependencyInjection
{
    private static readonly TimeSpan healthCheckTimeout = TimeSpan.FromSeconds(3);

    public static IServiceCollection AddProviderApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddControllers();
        services.AddOpenApi();
        services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemDetailsTraceId.Apply);
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddOptions<InternalApiOptions>()
            .BindConfiguration(InternalApiOptions.SectionName)
            .Validate(options => string.IsNullOrEmpty(options.Key) || options.Key.Length >= 32,
                "InternalApi:Key deve ter pelo menos 32 caracteres.")
            .ValidateOnStart();
        var healthChecks = services.AddHealthChecks();
        var redisConnectionString = configuration.GetConnectionString("Redis");

        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            healthChecks.AddRedis(redisConnectionString, name: "redis", failureStatus: HealthStatus.Degraded, tags: ["ready"]);
        }

        services.PostConfigure<HealthCheckServiceOptions>(options =>
        {
            foreach (var registration in options.Registrations)
            {
                registration.Timeout = healthCheckTimeout;
            }
        });

        return services;
    }
}
