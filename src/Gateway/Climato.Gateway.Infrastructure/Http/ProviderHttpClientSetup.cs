using Climato.Gateway.Application.Options;

namespace Climato.Gateway.Infrastructure.Http;

public static class ProviderHttpClientSetup
{
    public static void Configure(HttpClient client, ProviderOptions options)
    {
        client.BaseAddress = new Uri(options.BaseUrl);

        if (!string.IsNullOrEmpty(options.ApiKey))
        {
            client.DefaultRequestHeaders.Add(ProviderOptions.ApiKeyHeader, options.ApiKey);
        }
    }
}
