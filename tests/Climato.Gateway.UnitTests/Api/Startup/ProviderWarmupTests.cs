using System.Net;
using Climato.Gateway.Api.Startup;
using Climato.Gateway.Infrastructure.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Climato.Gateway.UnitTests.Api.Startup;

public class ProviderWarmupTests
{
    private readonly CancellationToken cancellationToken = TestContext.Current.CancellationToken;

    [Fact]
    public async Task WarmUpAsync_ProviderAcordaNaTerceira_DevolveTrueDepoisDeTresChamadas()
    {
        var handler = new SequenceHandler(
            new HttpRequestException("acordando"),
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            new HttpResponseMessage(HttpStatusCode.OK));
        var warmup = CreateWarmup(handler);

        var result = await warmup.WarmUpAsync(5, TimeSpan.Zero, cancellationToken);

        result.ShouldBeTrue();
        handler.Calls.ShouldBe(3);
        handler.LastPath.ShouldBe("/health/live");
    }

    [Fact]
    public async Task WarmUpAsync_ProviderNaoResponde_DevolveFalseSemLancar()
    {
        var handler = new SequenceHandler(new HttpRequestException("fora"));
        var warmup = CreateWarmup(handler);

        var result = await warmup.WarmUpAsync(3, TimeSpan.Zero, cancellationToken);

        result.ShouldBeFalse();
        handler.Calls.ShouldBe(3);
    }

    [Fact]
    public async Task WarmUpAsync_TimeoutDoClient_ContaComoFalhaETentaDeNovo()
    {
        var handler = new SequenceHandler(
            new TaskCanceledException("timeout", new TimeoutException()),
            new HttpResponseMessage(HttpStatusCode.OK));
        var warmup = CreateWarmup(handler);

        var result = await warmup.WarmUpAsync(3, TimeSpan.Zero, cancellationToken);

        result.ShouldBeTrue();
        handler.Calls.ShouldBe(2);
    }

    [Fact]
    public async Task WarmUpAsync_DesligandoNaEspera_PropagaOCancelamentoSemTentarDeNovo()
    {
        using var cts = new CancellationTokenSource();
        var handler = new SequenceHandler(new HttpRequestException("fora"));
        var warmup = CreateWarmup(handler);

        var warming = warmup.WarmUpAsync(3, TimeSpan.FromMinutes(1), cts.Token);
        await cts.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => warming);
        handler.Calls.ShouldBe(1);
    }

    private static ProviderWarmup CreateWarmup(HttpMessageHandler handler)
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(ProviderHealthCheck.HttpClientName)
            .Returns(_ => new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("http://provider/") });
        return new ProviderWarmup(factory, NullLogger<ProviderWarmup>.Instance);
    }

    private sealed class SequenceHandler(params object[] outcomes) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? LastPath { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var outcome = outcomes[Math.Min(Calls, outcomes.Length - 1)];
            Calls++;
            LastPath = request.RequestUri!.AbsolutePath;

            return outcome is Exception exception
                ? Task.FromException<HttpResponseMessage>(exception)
                : Task.FromResult((HttpResponseMessage)outcome);
        }
    }
}
