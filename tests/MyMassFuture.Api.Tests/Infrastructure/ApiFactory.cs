using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MyMassFuture.Api;

namespace MyMassFuture.Api.Tests.Infrastructure;

/// <summary>
/// The real API in memory. Development environment with a test signing key.
/// Nothing here opens a database connection unless a test calls an endpoint that needs one.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string Issuer = "MyMassFuture";
    public const string Audience = "MyMassFuture.Apps";
    public const string SigningKey = "test-signing-key-for-integration-tests-only-0123456789";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Jwt:Key", SigningKey);
        builder.UseSetting("Jwt:Issuer", Issuer);
        builder.UseSetting("Jwt:Audience", Audience);
    }
}

/// <summary>
/// The API plus <see cref="ProbeController"/>, to exercise the pipeline (envelope, auth, errors) before
/// real controllers exist. Not used by the endpoint-policy scan, which checks the real API only.
/// </summary>
public sealed class ProbeApiFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.AddControllers().AddApplicationPart(typeof(ProbeController).Assembly));
    }
}
