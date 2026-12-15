namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>The hosting environment as the services need it, without a dependency on ASP.NET Core hosting.</summary>
public interface IAppEnvironment
{
    /// <summary>Development, Demo, Test or Production.</summary>
    string EnvironmentName { get; }

    /// <summary>
    /// True only when <c>Demo:Enabled</c> is true and the environment is Development or Demo (MASTER_PLAN.md section 5.2).
    /// Persona sign-in, the outbox and the demo reset depend on it.
    /// </summary>
    bool DemoEnabled { get; }
}
