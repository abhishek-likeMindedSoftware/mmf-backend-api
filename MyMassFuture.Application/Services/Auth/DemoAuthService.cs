using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Auth;

namespace MyMassFuture.Application.Services.Auth;

/// <inheritdoc cref="IDemoAuthService"/>
public sealed class DemoAuthService : IDemoAuthService
{
    private const string NotSeededMessage = "This demo persona is not in the database. Run the seed loader first.";

    private readonly IAccountRepository _accounts;
    private readonly IUnitOfWork _unitOfWork;
    private readonly AccountSessionFactory _sessions;
    private readonly IAppEnvironment _environment;
    private readonly IClock _clock;
    private readonly IAuditContext _auditContext;

    public DemoAuthService(
        IAccountRepository accounts,
        IUnitOfWork unitOfWork,
        AccountSessionFactory sessions,
        IAppEnvironment environment,
        IClock clock,
        IAuditContext auditContext)
    {
        _accounts = accounts;
        _unitOfWork = unitOfWork;
        _sessions = sessions;
        _environment = environment;
        _clock = clock;
        _auditContext = auditContext;
    }

    public ServiceResult<IReadOnlyList<DemoPersonaDto>> GetPersonas(string? app)
    {
        if (!_environment.DemoEnabled)
        {
            return ServiceResult<IReadOnlyList<DemoPersonaDto>>.NotFound();
        }

        var wanted = string.IsNullOrWhiteSpace(app) ? AppNames.Portal : app;
        IReadOnlyList<DemoPersonaDto> personas = DemoPersonas.All
            .Where(p => p.App == wanted)
            .Select(p => new DemoPersonaDto(p.Key, p.DisplayName, p.Description, p.Role))
            .ToArray();
        return ServiceResult<IReadOnlyList<DemoPersonaDto>>.Ok(personas);
    }

    public async Task<ServiceResult<DemoSignIn>> SignInAsync(string key, CancellationToken cancellationToken)
    {
        if (!_environment.DemoEnabled || DemoPersonas.Find(key) is not { } persona)
        {
            return ServiceResult<DemoSignIn>.NotFound();
        }

        var user = await _accounts.FindUserByEmailAsync(persona.Email, cancellationToken);
        if (user is null || !user.IsActive || !AccountSessionFactory.RolesOf(user).Contains(persona.Role))
        {
            return ServiceResult<DemoSignIn>.NotFound(NotSeededMessage);
        }

        user.LastLoginAt = _clock.UtcNow;
        var tokens = await _sessions.IssueAsync(user, persona.App, Guid.NewGuid(), knownScope: null, cancellationToken);
        _auditContext.AddAction(AuthAuditActions.DemoSignedIn, nameof(Core.Entities.AppUser), user.Id, newValue: persona.Key);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var signIn = persona.App == AppNames.Portal
            ? new DemoSignIn(await _sessions.CompleteAsync<MeDto>(user, persona.App, tokens, cancellationToken), null)
            : new DemoSignIn(null, await _sessions.CompleteAsync<ConsoleMeDto>(user, persona.App, tokens, cancellationToken));

        return signIn.Portal is null && signIn.Console is null
            ? throw new InvalidOperationException($"Account {user.Id} could not be read back after demo sign-in.")
            : ServiceResult<DemoSignIn>.Ok(signIn, "Signed in.");
    }
}
