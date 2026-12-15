using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyMassFuture.Application.Common;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// Keeps the demo persona accounts usable on a database that was seeded before (06-seed-data.md "Personas"). Runs every
/// time the seed is on, after the base data exists: adds any role that is missing, creates any missing console persona
/// (one per console role), and makes every persona sign in with the current <c>Seed:DemoPassword</c> (the hash is
/// replaced only when the password no longer matches, and a sign-in lockout is cleared). Student personas are linked to
/// their records by the base stage, so a missing one is reported, not invented. Deactivated accounts stay deactivated.
/// </summary>
internal sealed class PersonaAccountSeed
{
    private readonly MyMassFutureDbContext _db;
    private readonly IPasswordHasher<AppUser> _hasher;
    private readonly ILogger _logger;
    private readonly DateTime _now;

    public PersonaAccountSeed(MyMassFutureDbContext db, IPasswordHasher<AppUser> hasher, ILogger logger, DateTime now)
    {
        _db = db;
        _hasher = hasher;
        _logger = logger;
        _now = now;
    }

    /// <summary>Adds and repairs the rows (the caller saves). Returns how many accounts were created or repaired.</summary>
    public async Task<int> SyncAsync(string demoPassword, CancellationToken cancellationToken)
    {
        string[] roleNames = [.. RoleConstants.PortalRoles, .. RoleConstants.ConsoleRoles];
        var roles = await _db.AppRoles.ToDictionaryAsync(r => r.Name, StringComparer.Ordinal, cancellationToken);
        foreach (var name in roleNames.Where(name => !roles.ContainsKey(name)))
        {
            var role = new AppRole { Name = name };
            _db.AppRoles.Add(role);
            roles[name] = role;
        }

        var personas = DemoPersonas.All.DistinctBy(p => p.Email, StringComparer.OrdinalIgnoreCase).ToList();
        var emails = personas.Select(p => AccountRules.NormalizeEmail(p.Email)).ToList();
        var existing = await _db.AppUsers.Where(u => emails.Contains(u.Email)).ToDictionaryAsync(u => u.Email, StringComparer.Ordinal, cancellationToken);

        var changed = 0;
        foreach (var persona in personas)
        {
            var email = AccountRules.NormalizeEmail(persona.Email);
            if (existing.TryGetValue(email, out var user))
            {
                if (Repair(user, demoPassword))
                {
                    changed++;
                }

                continue;
            }

            if (persona.App != AppNames.Console)
            {
                _logger.LogWarning("The demo persona {Email} has no account. Student and guardian personas are created with their records "
                    + "on an empty database; reset the database and seed again to get it back.", email);
                continue;
            }

            await CreateAsync(persona, email, roles[persona.Role], demoPassword, cancellationToken);
            changed++;
        }

        return changed;
    }

    private bool Repair(AppUser user, string demoPassword)
    {
        var matches = _hasher.VerifyHashedPassword(user, user.PasswordHash, demoPassword) != PasswordVerificationResult.Failed;
        var locked = user.LockoutEndAt is not null || user.FailedLoginCount > 0;
        if (matches && !locked && !user.MustChangePassword)
        {
            return false;
        }

        if (!matches)
        {
            user.PasswordHash = _hasher.HashPassword(user, demoPassword);
        }

        user.MustChangePassword = false;
        user.FailedLoginCount = 0;
        user.LockoutEndAt = null;
        return true;
    }

    private async Task CreateAsync(DemoPersona persona, string email, AppRole role, string demoPassword, CancellationToken cancellationToken)
    {
        Institution? institution = null;
        if (persona.Role == RoleConstants.InstitutionUser)
        {
            institution = await _db.Institutions.FirstOrDefaultAsync(i => i.Code == AccountSeed.SalemStateCode, cancellationToken)
                ?? throw new InvalidOperationException($"The institution {AccountSeed.SalemStateCode} for the persona {email} is missing.");
        }

        // "Super Admin" is first name Super, last name Admin; a one-word name has no last name.
        var space = persona.DisplayName.IndexOf(' ', StringComparison.Ordinal);
        var (first, last) = space < 0 ? (persona.DisplayName, string.Empty) : (persona.DisplayName[..space], persona.DisplayName[(space + 1)..]);
        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            UserName = await FreeUserNameAsync(email[..email.IndexOf('@', StringComparison.Ordinal)], cancellationToken),
            Email = email,
            FirstName = first,
            LastName = last,
            DisplayName = AccountRules.DisplayName(first, last),
            EmailVerifiedAt = _now,
            Institution = institution,
        };
        user.PasswordHash = _hasher.HashPassword(user, demoPassword);
        user.UserRoles.Add(new AppUserRole { User = user, Role = role });
        _db.AppUsers.Add(user);
        _logger.LogInformation("Created the demo persona account {Email} ({Role}).", email, persona.Role);
    }

    /// <summary>The email's local part as the username, numbered when another account already has it.</summary>
    private async Task<string> FreeUserNameAsync(string local, CancellationToken cancellationToken)
    {
        var candidate = AccountRules.NormalizeUserName(local);
        // Usernames are unique among accounts that are not deleted (the index ignores deleted rows), as for emails.
        for (var n = 2; await _db.AppUsers.AnyAsync(u => u.UserName == candidate, cancellationToken); n++)
        {
            candidate = AccountRules.NormalizeUserName($"{local}{n}");
        }

        if (!AccountRules.IsValidUserName(candidate))
        {
            throw new InvalidOperationException($"The persona username {candidate} is not valid.");
        }

        return candidate;
    }
}
