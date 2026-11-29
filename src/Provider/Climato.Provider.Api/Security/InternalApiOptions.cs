namespace Climato.Provider.Api.Security;

public sealed class InternalApiOptions
{
    public const string SectionName = "InternalApi";
    public const string HeaderName = "X-Internal-Key";

    public string? Key { get; init; }
}
