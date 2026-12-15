using Serilog;

namespace MyMassFuture.Api.Configurations;

/// <summary>
/// Serilog, as axcces-manager <c>LoggingConfiguration</c>: settings from the <c>Serilog</c> section, enriched
/// with the application, environment and the request's CorrelationId (pushed by <c>CorrelationIdMiddleware</c>).
/// The SQL Server error sink is not added yet; production sinks are chosen with the hosting decision.
/// Never log tokens, passwords or identity answers.
/// </summary>
public static class LoggingConfiguration
{
    public static void ConfigureSerilog(WebApplicationBuilder builder)
    {
        builder.Services.AddSerilog((services, logger) => logger
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Application", "MyMassFuture.Api")
            .Enrich.WithProperty("Environment", builder.Environment.EnvironmentName)
            .Destructure.ToMaximumDepth(4)
            .WriteTo.Console(outputTemplate:
                "[{Timestamp:HH:mm:ss} {Level:u3}] {CorrelationId} {SourceContext}: {Message:lj}{NewLine}{Exception}"));
    }
}
