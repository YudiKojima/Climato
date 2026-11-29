using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Climato.Provider.Api.Security;

public sealed class InternalApiKeyMiddleware
{
    private readonly RequestDelegate next;
    private readonly byte[]? expectedKey;

    public InternalApiKeyMiddleware(RequestDelegate next, IOptions<InternalApiOptions> options)
    {
        this.next = next;
        var key = options.Value.Key;
        expectedKey = string.IsNullOrEmpty(key) ? null : Encoding.UTF8.GetBytes(key);
    }

    public async Task InvokeAsync(HttpContext context, IProblemDetailsService problemDetailsService)
    {
        if (expectedKey == null || context.Request.Path.StartsWithSegments("/health") || HasValidKey(context))
        {
            await next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status401Unauthorized,
                Title = "Chave interna inválida."
            }
        });
    }

    private bool HasValidKey(HttpContext context)
    {
        var received = Encoding.UTF8.GetBytes(context.Request.Headers[InternalApiOptions.HeaderName].ToString());
        return CryptographicOperations.FixedTimeEquals(received, expectedKey);
    }
}
