using Climato.Gateway.Application.Options;
using Climato.Gateway.Infrastructure.Http;

namespace Climato.Gateway.UnitTests.Infrastructure.Http;

public class ProviderHttpClientSetupTests
{
    [Fact]
    public void Configure_ComChave_DefineABaseEOHeaderInterno()
    {
        var key = new string('k', 32);
        using var client = new HttpClient();

        ProviderHttpClientSetup.Configure(client, new ProviderOptions { BaseUrl = "http://provider/", ApiKey = key });

        client.BaseAddress.ShouldBe(new Uri("http://provider/"));
        client.DefaultRequestHeaders.GetValues(ProviderOptions.ApiKeyHeader).Single().ShouldBe(key);
    }

    [Fact]
    public void Configure_SemChave_NaoEnviaOHeader()
    {
        using var client = new HttpClient();

        ProviderHttpClientSetup.Configure(client, new ProviderOptions { BaseUrl = "http://provider/" });

        client.DefaultRequestHeaders.Contains(ProviderOptions.ApiKeyHeader).ShouldBeFalse();
    }
}
