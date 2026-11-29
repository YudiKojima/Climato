using Microsoft.AspNetCore.HttpOverrides;

namespace Climato.Gateway.Api.Edge;

public static class ForwardedHeadersSetup
{
    public const string EnabledKey = "ForwardedHeaders:Enabled";
    public const string ForwardLimitKey = "ForwardedHeaders:ForwardLimit";
    public const string ForwardedForHeaderNameKey = "ForwardedHeaders:ForwardedForHeaderName";

    public static void Configure(ForwardedHeadersOptions options, int forwardLimit, string forwardedForHeaderName)
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardedForHeaderName = forwardedForHeaderName;
        options.ForwardLimit = forwardLimit;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    }
}
