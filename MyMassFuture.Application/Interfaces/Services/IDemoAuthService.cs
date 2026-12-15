using MyMassFuture.Application.Models.Auth;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Auth;

namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>One-click persona sign-in, only when <see cref="IAppEnvironment.DemoEnabled"/> (MASTER_PLAN.md section 5.2).</summary>
public interface IDemoAuthService
{
    /// <summary>The personas of <paramref name="app"/> (portal when null). 404 when demo is off.</summary>
    ServiceResult<IReadOnlyList<DemoPersonaDto>> GetPersonas(string? app);

    /// <summary>Signs in to the persona's seeded account without a password. 404 when demo is off or the persona is not seeded.</summary>
    Task<ServiceResult<DemoSignIn>> SignInAsync(string key, CancellationToken cancellationToken);
}

/// <summary>A persona session: exactly one of <see cref="Portal"/> or <see cref="Console"/> is set, by the persona's app.</summary>
public sealed record DemoSignIn(AuthSession<MeDto>? Portal, AuthSession<ConsoleMeDto>? Console);
