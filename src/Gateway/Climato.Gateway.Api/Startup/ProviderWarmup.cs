using Climato.Gateway.Infrastructure.Http;

namespace Climato.Gateway.Api.Startup;

public sealed class ProviderWarmup : BackgroundService
{
    private const int Attempts = 6;
    private static readonly TimeSpan delayBetweenAttempts = TimeSpan.FromSeconds(15);

    private readonly IHttpClientFactory httpClientFactory;
    private readonly ILogger<ProviderWarmup> logger;

    public ProviderWarmup(IHttpClientFactory httpClientFactory, ILogger<ProviderWarmup> logger)
    {
        this.httpClientFactory = httpClientFactory;
        this.logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        return WarmUpAsync(Attempts, delayBetweenAttempts, stoppingToken);
    }

    public async Task<bool> WarmUpAsync(int attempts, TimeSpan delay, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(ProviderHealthCheck.HttpClientName);

        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                using var response = await client.GetAsync("health/live", cancellationToken);

                if (response.IsSuccessStatusCode)
                {
                    logger.LogInformation("Provider respondeu ao aquecimento na tentativa {Attempt}.", attempt);
                    return true;
                }
            }
            catch (Exception exception) when (exception is HttpRequestException
                || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                logger.LogDebug("Provider ainda não respondeu ao aquecimento (tentativa {Attempt}).", attempt);
            }

            if (attempt < attempts)
            {
                await Task.Delay(delay, cancellationToken);
            }
        }

        logger.LogWarning("Provider não respondeu ao aquecimento depois de {Attempts} tentativas.", attempts);
        return false;
    }
}
