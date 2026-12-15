using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace MyMassFuture.Api.Tests.Authorization;

/// <summary>
/// CLAUDE.md: every endpoint has an explicit <c>[Authorize(Policy = ...)]</c> or <c>[AllowAnonymous]</c>.
/// A bare <c>[Authorize]</c> (no policy) does not count.
/// </summary>
public static class EndpointPolicyRules
{
    public static IReadOnlyList<string> Violations(IEnumerable<Endpoint> endpoints) =>
        endpoints
            .Where(e => !Complies(e))
            .Select(Describe)
            .OrderBy(d => d, StringComparer.Ordinal)
            .ToList();

    public static IEnumerable<string> PolicyNames(IEnumerable<Endpoint> endpoints) =>
        endpoints
            .SelectMany(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>())
            .Select(a => a.Policy)
            .OfType<string>()
            .Where(p => p.Length > 0)
            .Distinct(StringComparer.Ordinal);

    private static bool Complies(Endpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
        || endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => !string.IsNullOrWhiteSpace(a.Policy));

    private static string Describe(Endpoint endpoint) =>
        endpoint is RouteEndpoint route
            ? $"{route.RoutePattern.RawText} ({endpoint.DisplayName})"
            : endpoint.DisplayName ?? "(unnamed endpoint)";
}
