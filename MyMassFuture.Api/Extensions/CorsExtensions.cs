namespace MyMassFuture.Api.Extensions;

/// <summary>CORS limited to the two front-end origins (<c>Cors:Origins</c>), with credentials for the refresh cookie.</summary>
public static class CorsExtensions
{
    public const string PolicyName = "MmfFrontEnds";

    public static IServiceCollection AddMmfCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];

        services.AddCors(options => options.AddPolicy(PolicyName, policy =>
        {
            if (origins.Length > 0)
            {
                policy.WithOrigins(origins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials()
                    .WithExposedHeaders("X-Correlation-Id", "Content-Disposition");
            }
        }));

        return services;
    }
}
