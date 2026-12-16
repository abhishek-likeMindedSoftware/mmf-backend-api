using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using MyMassFuture.Api.Auth;
using MyMassFuture.Api.Configurations;
using MyMassFuture.Api.Extensions;
using MyMassFuture.Api.Middlewares;
using MyMassFuture.Application;
using MyMassFuture.Infrastructure;
using MyMassFuture.Infrastructure.Seeding;
using MyMassFuture.Infrastructure.Services;
using MyMassFuture.Shared.DTOs;
using Serilog;

namespace MyMassFuture.Api;

/// <summary>
/// The API host. Same order as axcces-manager <c>Axcces.Hub.API/Program.cs</c>: Serilog, services,
/// JWT, policies, CORS, rate limiter, Swagger, then the pipeline. The XAF, SignalR, Stripe, AI and Hangfire parts are left out.
/// </summary>
public class Program
{
    public static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // -------------------- Logging --------------------
        LoggingConfiguration.ConfigureSerilog(builder);

        // -------------------- MVC --------------------
        // Persona sign-in exists only when Demo:Enabled is true in Development or Demo (MASTER_PLAN.md section 5.2).
        var demoEnabled = AppEnvironment.IsDemoAllowed(builder.Environment)
            && builder.Configuration.GetValue<bool>($"{DemoSettings.SectionName}:{nameof(DemoSettings.Enabled)}");

        builder.Services.AddControllers()
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .ConfigureApplicationPartManager(m => m.FeatureProviders.Add(new DemoControllerFeatureProvider(
                demoEnabled,
                fakeInstitutionEnabled: AppEnvironment.IsDemoAllowed(builder.Environment))));
        // The same enum handling for envelopes written outside MVC (ApiResponses.WriteAsync).
        builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        builder.Services.Configure<ApiBehaviorOptions>(o => o.InvalidModelStateResponseFactory = ApiResponses.FromModelState);

        // -------------------- Layers --------------------
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure();
        // The live message channel: the app's notifier replaces the do-nothing one the Application layer registers.
        builder.Services.AddSignalR();
        builder.Services.AddSingleton<MyMassFuture.Application.Interfaces.Services.IMessageNotifier, MyMassFuture.Api.Hubs.SignalRMessageNotifier>();

        // -------------------- Security --------------------
        builder.Services.AddMmfAuthentication(builder.Configuration);
        builder.Services.AddMmfAuthorization();
        builder.Services.AddMmfCors(builder.Configuration);
        builder.Services.AddMmfRateLimiting(builder.Configuration);

        // -------------------- Swagger, health --------------------
        builder.Services.AddMmfSwagger();
        builder.Services.AddMmfHealthChecks();

        // -------------------- Pipeline --------------------
        var app = builder.Build();

        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseMiddleware<ExceptionHandlingMiddleware>();
        app.UseSerilogRequestLogging();
        app.UseMiddleware<SecurityHeadersMiddleware>();

        if (app.Environment.IsSwaggerEnabled())
        {
            app.UseSwagger();
            app.UseSwaggerUI(o => o.DocumentTitle = "MyMassFuture API");
        }

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseHttpsRedirection();
        app.UseStatusCodePages(ApiResponses.WriteStatusCodePageAsync);
        app.UseRouting();
        app.UseCors(CorsExtensions.PolicyName);
        app.UseAuthentication();
        // A staff preview token may only read; checked before any policy runs.
        app.UseMiddleware<PreviewTokenGuardMiddleware>();
        app.UseAuthorization();
        // After authentication, so per-user partitions can see the caller's claims.
        app.UseRateLimiter();

        app.MapControllers();
        app.MapHub<MyMassFuture.Api.Hubs.MessagesHub>(MyMassFuture.Api.Hubs.MessagesHub.Path);
        app.MapMmfHealthChecks();
        if (app.Environment.IsSwaggerEnabled())
        {
            app.MapGet("/", () => Results.Redirect("/swagger/index.html")).AllowAnonymous().ExcludeFromDescription();
        }

        // Loads the demo data into an empty database when Seed:Enabled is true (Development and Demo only).
        await app.Services.SeedDatabaseIfEnabledAsync(app.Lifetime.ApplicationStopping);

        await app.RunAsync();
    }
}
