using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.OpenApi.Models;

namespace MyMassFuture.Api.Extensions;

/// <summary>
/// Swagger with the JWT bearer scheme, as axcces-manager. Schema ids stay the short class names (axcces-manager
/// uses full names) because the front ends generate TypeScript types from them and the DTO names must match
/// the plan's type names. So DTO class names must be unique across namespaces.
/// </summary>
public static class SwaggerExtensions
{
    public static IServiceCollection AddMmfSwagger(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo { Title = "MyMassFuture API", Version = "v1" });
            options.SupportNonNullableReferenceTypes();

            var jwtScheme = new OpenApiSecurityScheme
            {
                Scheme = "bearer",
                BearerFormat = "JWT",
                Name = "Authorization",
                In = ParameterLocation.Header,
                Type = SecuritySchemeType.Http,
                Description = "Paste the access token (without the word Bearer).",
                Reference = new OpenApiReference
                {
                    Id = JwtBearerDefaults.AuthenticationScheme,
                    Type = ReferenceType.SecurityScheme,
                },
            };

            options.AddSecurityDefinition(jwtScheme.Reference.Id, jwtScheme);
            options.AddSecurityRequirement(new OpenApiSecurityRequirement { { jwtScheme, Array.Empty<string>() } });
        });

        return services;
    }
}
