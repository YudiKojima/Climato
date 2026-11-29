using Climato.Provider.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace Climato.Provider.UnitTests.Application;

public class PexelsResilienceTests
{
    private const string PipelineName = "ICityImageAppService-standard";

    [Fact]
    public void AddProviderApplication_SemConfiguracao_MantemTimeoutsPadraoDaPexels()
    {
        var options = ResolvePexelsResilience(new Dictionary<string, string?>());

        options.AttemptTimeout.Timeout.ShouldBe(TimeSpan.FromSeconds(2));
        options.TotalRequestTimeout.Timeout.ShouldBe(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void AddProviderApplication_TimeoutsConfigurados_AplicaNaResilienciaDaPexels()
    {
        var options = ResolvePexelsResilience(new Dictionary<string, string?>
        {
            ["Pexels:AttemptTimeoutSeconds"] = "6",
            ["Pexels:TotalTimeoutSeconds"] = "6"
        });

        options.AttemptTimeout.Timeout.ShouldBe(TimeSpan.FromSeconds(6));
        options.TotalRequestTimeout.Timeout.ShouldBe(TimeSpan.FromSeconds(6));
    }

    private static HttpStandardResilienceOptions ResolvePexelsResilience(Dictionary<string, string?> settings)
    {
        settings["OpenWeather:BaseUrl"] = "https://api.openweathermap.org/";
        settings["OpenWeather:ApiKey"] = "chave-openweather";
        settings["Pexels:BaseUrl"] = "https://api.pexels.com/";
        settings["Pexels:ApiKey"] = "chave-pexels";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddProviderApplication(configuration);

        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>().Get(PipelineName);
    }
}
