using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyMassFuture.Application;
using MyMassFuture.Infrastructure;
using MyMassFuture.Infrastructure.Seeding;

// The seed loader (MASTER_PLAN.md section 13, 06-seed-data.md). It shares the API's appsettings files and user secrets
// (same UserSecretsId), so it targets the same database, and it runs only when Seed:Enabled is true, exactly as the API
// does at startup. From Backend/:
//   dotnet run --project MyMassFuture.Seed
//   dotnet run --project MyMassFuture.Seed -- --Seed:Enabled=true     (turns the flag on for this run only)
// The environment comes from launchSettings.json (Development) or DOTNET_ENVIRONMENT.

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    // The appsettings files are copied next to the app, so read them from there wherever the command is run.
    ContentRootPath = AppContext.BaseDirectory,
});
builder.Configuration.AddUserSecrets(typeof(Program).Assembly, optional: true);

builder.Services.AddApplication();
builder.Services.AddInfrastructure();

using var host = builder.Build();

var logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("MyMassFuture.Seed");
var outcome = await host.Services.SeedDatabaseIfEnabledAsync();
if (outcome == SeedOutcome.Disabled)
{
    logger.LogWarning("Set Seed:Enabled to true in appsettings, or pass --Seed:Enabled=true, to load the demo data.");
}

return outcome is SeedOutcome.Seeded or SeedOutcome.AlreadySeeded or SeedOutcome.Disabled ? 0 : 1;
