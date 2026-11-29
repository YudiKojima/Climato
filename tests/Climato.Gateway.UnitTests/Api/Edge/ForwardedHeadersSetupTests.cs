using System.Net;
using Climato.Gateway.Api.Edge;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Climato.Gateway.UnitTests.Api.Edge;

public class ForwardedHeadersSetupTests
{
    [Theory]
    [InlineData(1, "203.0.113.7", "203.0.113.7")]
    [InlineData(1, "1.2.3.4, 203.0.113.7", "203.0.113.7")]
    [InlineData(2, "1.2.3.4, 203.0.113.7", "1.2.3.4")]
    public async Task Configure_IpDoProxy_UsaOHopConformeOLimiteEOProtocolo(int forwardLimit, string forwardedFor, string expectedIp)
    {
        var options = new ForwardedHeadersOptions();
        ForwardedHeadersSetup.Configure(options, forwardLimit, "X-Forwarded-For");
        HttpContext? seen = null;
        var middleware = new ForwardedHeadersMiddleware(
            context => { seen = context; return Task.CompletedTask; },
            NullLoggerFactory.Instance,
            Options.Create(options));
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        context.Request.Headers["X-Forwarded-Proto"] = "https";

        await middleware.Invoke(context);

        seen!.Connection.RemoteIpAddress.ShouldBe(IPAddress.Parse(expectedIp));
        seen.Request.Scheme.ShouldBe("https");
    }

    [Fact]
    public async Task Configure_HeaderDaCloudflare_UsaOCfConnectingIpEIgnoraOXForwardedFor()
    {
        var options = new ForwardedHeadersOptions();
        ForwardedHeadersSetup.Configure(options, 1, "CF-Connecting-IP");
        HttpContext? seen = null;
        var middleware = new ForwardedHeadersMiddleware(
            context => { seen = context; return Task.CompletedTask; },
            NullLoggerFactory.Instance,
            Options.Create(options));
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");
        context.Request.Headers["CF-Connecting-IP"] = "203.0.113.7";
        context.Request.Headers["X-Forwarded-For"] = "1.2.3.4, 172.70.0.9";

        await middleware.Invoke(context);

        seen!.Connection.RemoteIpAddress.ShouldBe(IPAddress.Parse("203.0.113.7"));
    }
}
