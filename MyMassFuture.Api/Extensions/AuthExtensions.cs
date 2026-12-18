using System.Net;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MyMassFuture.Api.Auth;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Api.Extensions;

/// <summary>JWT bearer authentication and role policies (MASTER_PLAN.md sections 5.2 and 5.3).</summary>
public static class AuthExtensions
{
    public static IServiceCollection AddMmfAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtSettings>()
            .Bind(configuration.GetSection(JwtSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        AddValidatedSettings<AuthSettings>(services, configuration, AuthSettings.SectionName);
        AddValidatedSettings<AppLinkSettings>(services, configuration, AppLinkSettings.SectionName);
        AddValidatedSettings<EmailSettings>(services, configuration, EmailSettings.SectionName);
        services.AddOptions<SendGridSettings>()
            .Bind(configuration.GetSection(SendGridSettings.SectionName))
            .Validate<IOptions<EmailSettings>>(
                (sendGrid, email) => !email.Value.UsesSendGrid
                    || (!string.IsNullOrWhiteSpace(sendGrid.ApiKey) && !string.IsNullOrWhiteSpace(sendGrid.SenderEmail)),
                "SendGrid:ApiKey and SendGrid:SenderEmail are required when Email:Provider is SendGrid.")
            .ValidateOnStart();
        services.AddOptions<DemoSettings>().Bind(configuration.GetSection(DemoSettings.SectionName));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer()
            .AddJwtBearer(FamilyAuth.Scheme, _ => { });

        // The family scheme is the same signed token read from its own HttpOnly cookie, so the bearer scheme (students, staff)
        // never sees it and a family session cannot reach /portal or /console (E21).
        services.AddOptions<JwtBearerOptions>(FamilyAuth.Scheme)
            .Configure<IOptions<JwtSettings>>((options, jwtOptions) =>
            {
                Configure(options, jwtOptions.Value);
                options.Events.OnMessageReceived = context =>
                {
                    context.Token = context.Request.Cookies.TryGetValue(FamilyAuth.CookieName, out var cookie) ? cookie : null;
                    return Task.CompletedTask;
                };
            });

        // Configured from IOptions so the key is read when the app starts, not while services are registered.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtSettings>>((options, jwtOptions) =>
            {
                Configure(options, jwtOptions.Value);
                // A browser cannot set a header on a WebSocket, so the live message channel carries the access token in the query string.
                options.Events.OnMessageReceived = context =>
                {
                    if (context.Request.Path.StartsWithSegments(Hubs.MessagesHub.Path, StringComparison.OrdinalIgnoreCase)
                        && context.Request.Query.TryGetValue("access_token", out var token))
                    {
                        context.Token = token;
                    }

                    return Task.CompletedTask;
                };
            });

        return services;
    }

    private static void Configure(JwtBearerOptions options, JwtSettings jwt)
    {

                // Keep "sub", "role" and the other short claim names as they are.
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    NameClaimType = MmfClaimTypes.Name,
                    RoleClaimType = MmfClaimTypes.Role,
                    // axcces-manager learned that zero skew turns small clock drift into unrecoverable 401s.
                    ClockSkew = TimeSpan.FromMinutes(2),
                };

                // 401 and 403 use the same ApiResponse envelope as everything else.
                options.Events = new JwtBearerEvents
                {
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        var hadToken = context.Request.Headers.Authorization.Count > 0;
                        await ApiResponses.WriteAsync(context.Response, HttpStatusCode.Unauthorized,
                            hadToken ? "Your session has ended. Please sign in again." : "Please sign in.");
                    },
                    OnForbidden = context => ApiResponses.WriteAsync(context.Response, HttpStatusCode.Forbidden,
                        "You do not have access to this page.", ErrorCodes.Forbidden),
                };
    }

    private static void AddValidatedSettings<TSettings>(IServiceCollection services, IConfiguration configuration, string sectionName)
        where TSettings : class =>
        services.AddOptions<TSettings>()
            .Bind(configuration.GetSection(sectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

    public static IServiceCollection AddMmfAuthorization(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            // Anything that forgets [Authorize]/[AllowAnonymous] still needs a signed-in user (the build test catches it too).
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(PolicyConstants.SignedIn, p => p.RequireAuthenticatedUser())
            .AddPolicy(PolicyConstants.PortalUser, p => p
                .RequireRole(RoleConstants.PortalRoles)
                .RequireClaim(MmfClaimTypes.App, AppNames.Portal))
            .AddPolicy(PolicyConstants.StudentAccount, p => p
                .RequireRole(RoleConstants.Student)
                .RequireClaim(MmfClaimTypes.App, AppNames.Portal))
            .AddPolicy(PolicyConstants.Student, p => p
                .RequireRole(RoleConstants.Student)
                .RequireClaim(MmfClaimTypes.App, AppNames.Portal)
                .RequireClaim(MmfClaimTypes.StudentId))
            .AddPolicy(PolicyConstants.LinkedStudent, p => p
                .RequireRole(RoleConstants.Student)
                .RequireClaim(MmfClaimTypes.App, AppNames.Portal)
                .RequireClaim(MmfClaimTypes.StudentId)
                .AddRequirements(new LinkedStudentRequirement()))
            .AddPolicy(PolicyConstants.Guardian, p => p
                .RequireRole(RoleConstants.Guardian)
                .RequireClaim(MmfClaimTypes.App, AppNames.Portal))
            .AddPolicy(PolicyConstants.FamilyGuest, p => p
                .AddAuthenticationSchemes(FamilyAuth.Scheme)
                .RequireRole(RoleConstants.Guardian)
                .RequireClaim(MmfClaimTypes.App, AppNames.Family)
                .RequireClaim(MmfClaimTypes.AccessId)
                .RequireClaim(MmfClaimTypes.StudentId)
                .RequireClaim(MmfClaimTypes.GuardianId))
            .AddPolicy(PolicyConstants.ConsoleUser, p => p
                .RequireRole(RoleConstants.ConsoleRoles)
                .RequireClaim(MmfClaimTypes.App, AppNames.Console))
            .AddPolicy(PolicyConstants.Staff, p => p
                .RequireRole(RoleConstants.StaffRoles)
                .RequireClaim(MmfClaimTypes.App, AppNames.Console))
            .AddPolicy(PolicyConstants.StaffOperator, p => p
                .RequireRole(RoleConstants.StaffOperatorRoles)
                .RequireClaim(MmfClaimTypes.App, AppNames.Console))
            .AddPolicy(PolicyConstants.ProgramAdministrator, p => p
                .RequireRole(RoleConstants.AdministratorRoles)
                .RequireClaim(MmfClaimTypes.App, AppNames.Console))
            .AddPolicy(PolicyConstants.SuperAdministrator, p => p
                .RequireRole(RoleConstants.SuperAdministrator)
                .RequireClaim(MmfClaimTypes.App, AppNames.Console))
            .AddPolicy(PolicyConstants.InstitutionUser, p => p
                .RequireRole(RoleConstants.InstitutionUser)
                .RequireClaim(MmfClaimTypes.App, AppNames.Console)
                .RequireClaim(MmfClaimTypes.InstitutionId))
            .AddPolicy(PolicyConstants.DeliveryReader, p => p
                .RequireRole([.. RoleConstants.StaffRoles, RoleConstants.InstitutionUser])
                .RequireClaim(MmfClaimTypes.App, AppNames.Console))
            .AddPolicy(PolicyConstants.AuditReader, p => p
                .RequireRole(RoleConstants.AuditReaderRoles)
                .RequireClaim(MmfClaimTypes.App, AppNames.Console));

        // Scoped: it reads the link status through the request's IAuthService.
        services.AddScoped<IAuthorizationHandler, LinkedStudentHandler>();

        return services;
    }
}
