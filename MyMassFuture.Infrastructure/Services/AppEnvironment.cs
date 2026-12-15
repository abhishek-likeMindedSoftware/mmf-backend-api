using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Shared.DTOs;

namespace MyMassFuture.Infrastructure.Services;

/// <inheritdoc cref="IAppEnvironment"/>
public sealed class AppEnvironment : IAppEnvironment
{
    /// <summary>The environment for the DHE demo: persona sign-in, captured email and the demo reset.</summary>
    public const string DemoEnvironmentName = "Demo";

    public AppEnvironment(IHostEnvironment environment, IOptions<DemoSettings> demoOptions)
    {
        EnvironmentName = environment.EnvironmentName;
        DemoEnabled = IsDemoAllowed(environment) && demoOptions.Value.Enabled;
    }

    public string EnvironmentName { get; }

    public bool DemoEnabled { get; }

    /// <summary>Demo features are possible only in Development and Demo, whatever <c>Demo:Enabled</c> says.</summary>
    public static bool IsDemoAllowed(IHostEnvironment environment) =>
        environment.IsDevelopment() || environment.IsEnvironment(DemoEnvironmentName);
}
