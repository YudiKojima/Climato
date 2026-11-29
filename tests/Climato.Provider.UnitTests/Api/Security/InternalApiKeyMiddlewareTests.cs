using Climato.Provider.Api.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Climato.Provider.UnitTests.Api.Security;

public class InternalApiKeyMiddlewareTests
{
    private const string Key = "chave-interna-de-teste-com-32-caracteres";
    private bool nextCalled;

    [Theory]
    [InlineData(null, "/weathers", null)]
    [InlineData(Key, "/weathers", Key)]
    [InlineData(Key, "/health/ready", null)]
    public async Task InvokeAsync_LiberaARequisicao(string? configuredKey, string path, string? sentKey)
    {
        var context = await InvokeAsync(configuredKey, path, sentKey);

        nextCalled.ShouldBeTrue();
        context.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("chave-errada")]
    public async Task InvokeAsync_ChaveAusenteOuErrada_Devolve401(string? sentKey)
    {
        var context = await InvokeAsync(Key, "/weathers", sentKey);

        nextCalled.ShouldBeFalse();
        context.Response.StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
    }

    private async Task<HttpContext> InvokeAsync(string? configuredKey, string path, string? sentKey)
    {
        var middleware = new InternalApiKeyMiddleware(
            _ => { nextCalled = true; return Task.CompletedTask; },
            Options.Create(new InternalApiOptions { Key = configuredKey }));
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider()
        };
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();

        if (sentKey != null)
        {
            context.Request.Headers[InternalApiOptions.HeaderName] = sentKey;
        }

        await middleware.InvokeAsync(context, context.RequestServices.GetRequiredService<IProblemDetailsService>());
        return context;
    }
}
