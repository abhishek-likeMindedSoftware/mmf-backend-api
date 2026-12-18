using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MyMassFuture.Api.Tests.Infrastructure;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Api.Tests.Authorization;

/// <summary>Fails the build if any endpoint of the real API lacks a policy or [AllowAnonymous] (CLAUDE.md).</summary>
public class EndpointPolicyTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public EndpointPolicyTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void Every_endpoint_declares_a_policy_or_AllowAnonymous()
    {
        var endpoints = GetEndpoints();

        endpoints.Should().NotBeEmpty("the scan must see the mapped endpoints, or it proves nothing");
        EndpointPolicyRules.Violations(endpoints).Should().BeEmpty();
    }

    [Fact]
    public async Task Every_named_policy_is_registered()
    {
        var provider = _factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();

        foreach (var name in EndpointPolicyRules.PolicyNames(GetEndpoints()))
        {
            (await provider.GetPolicyAsync(name)).Should().NotBeNull($"policy '{name}' is used by an endpoint");
        }
    }

    [Theory]
    [InlineData(PolicyConstants.SignedIn)]
    [InlineData(PolicyConstants.PortalUser)]
    [InlineData(PolicyConstants.Student)]
    [InlineData(PolicyConstants.Guardian)]
    [InlineData(PolicyConstants.ConsoleUser)]
    [InlineData(PolicyConstants.Staff)]
    [InlineData(PolicyConstants.StaffOperator)]
    [InlineData(PolicyConstants.ProgramAdministrator)]
    [InlineData(PolicyConstants.SuperAdministrator)]
    [InlineData(PolicyConstants.InstitutionUser)]
    [InlineData(PolicyConstants.DeliveryReader)]
    public async Task Planned_policies_are_registered(string policy)
    {
        var provider = _factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();

        (await provider.GetPolicyAsync(policy)).Should().NotBeNull();
    }

    [Fact]
    public void Rule_flags_endpoints_without_a_policy()
    {
        var endpoints = new[]
        {
            FakeEndpoint("none"),
            FakeEndpoint("bare-authorize", new AuthorizeAttribute()),
            FakeEndpoint("policy", new AuthorizeAttribute(PolicyConstants.Staff)),
            FakeEndpoint("anonymous", new AllowAnonymousAttribute()),
            FakeEndpoint("controller-policy-action-anonymous", new AuthorizeAttribute(PolicyConstants.Staff), new AllowAnonymousAttribute()),
        };

        EndpointPolicyRules.Violations(endpoints).Should().BeEquivalentTo(["bare-authorize (bare-authorize)", "none (none)"]);
    }

    private IReadOnlyList<Endpoint> GetEndpoints()
    {
        // Starting a client builds the app, which maps the endpoints.
        using var _ = _factory.CreateClient();
        return _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.ToList();
    }

    private static RouteEndpoint FakeEndpoint(string pattern, params object[] metadata) =>
        new(_ => Task.CompletedTask, Microsoft.AspNetCore.Routing.Patterns.RoutePatternFactory.Parse(pattern), 0,
            new EndpointMetadataCollection(metadata), pattern);
}
