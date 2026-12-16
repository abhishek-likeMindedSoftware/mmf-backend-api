using Bogus;
using Microsoft.AspNetCore.Identity;
using MyMassFuture.Application.Common;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// Creates seed accounts. Persona accounts get the demo password, each with its own salted hash. Every other account
/// shares one hash of a random password that is thrown away, so nobody can sign in to it (hashing hundreds of passwords
/// one by one would make the seed take minutes). Every seed account is email-verified.
/// </summary>
internal sealed class SeedAccounts
{
    /// <summary>Email domain of generated accounts (reserved for examples, so nothing is ever delivered).</summary>
    public const string EmailDomain = "example.org";

    private readonly MyMassFutureDbContext _db;
    private readonly IPasswordHasher<AppUser> _hasher;
    private readonly string _demoPassword;
    private readonly DateTime _verifiedAt;
    private readonly Dictionary<string, AppRole> _roles;
    private readonly HashSet<string> _emails = new(StringComparer.Ordinal);
    private string? _unknownPasswordHash;

    public SeedAccounts(MyMassFutureDbContext db, IPasswordHasher<AppUser> hasher, string demoPassword, DateTime verifiedAt)
    {
        _db = db;
        _hasher = hasher;
        _demoPassword = demoPassword;
        _verifiedAt = verifiedAt;

        string[] roleNames = [.. RoleConstants.PortalRoles, .. RoleConstants.ConsoleRoles];
        _roles = roleNames.ToDictionary(name => name, name => new AppRole { Name = name }, StringComparer.Ordinal);
        _db.AppRoles.AddRange(_roles.Values);
    }

    /// <summary>The account of a demo persona, signed in to with the demo password.</summary>
    public AppUser AddPersona(string personaKey, Institution? institution = null)
    {
        var persona = DemoPersonas.Find(personaKey)
            ?? throw new InvalidOperationException($"Demo persona '{personaKey}' is not defined in {nameof(DemoPersonas)}.");
        // "Super Admin" is first name Super, last name Admin; a one-word name has no last name.
        var space = persona.DisplayName.IndexOf(' ', StringComparison.Ordinal);
        var (first, last) = space < 0 ? (persona.DisplayName, string.Empty) : (persona.DisplayName[..space], persona.DisplayName[(space + 1)..]);
        var user = Add(persona.Email, first, last, persona.Role, institution);
        user.PasswordHash = _hasher.HashPassword(user, _demoPassword);
        return user;
    }

    /// <summary>An account nobody can sign in to until its owner resets the password.</summary>
    public AppUser AddGenerated(string email, string firstName, string lastName, string role, Institution? institution = null)
    {
        var user = Add(email, firstName, lastName, role, institution);
        user.PasswordHash = _unknownPasswordHash ??= _hasher.HashPassword(user, SecureToken.Create());
        return user;
    }

    /// <summary>
    /// An unused <c>first.last@example.org</c> address built from a name: letters only, lowercase, numbered when taken.
    /// </summary>
    public string UniqueEmail(string firstName, string lastName)
    {
        var local = $"{LettersOnly(firstName)}.{LettersOnly(lastName)}";
        var email = $"{local}@{EmailDomain}";
        for (var n = 2; _emails.Contains(email); n++)
        {
            email = $"{local}{n}@{EmailDomain}";
        }

        return email;
    }

    /// <summary>
    /// A <see cref="UniqueEmail"/> kept for a student record that has no account yet, so no later generated account takes it.
    /// </summary>
    public string ReserveEmail(string firstName, string lastName)
    {
        var email = UniqueEmail(firstName, lastName);
        _emails.Add(AccountRules.NormalizeEmail(email));
        return email;
    }

    private AppUser Add(string email, string firstName, string lastName, string role, Institution? institution)
    {
        var normalized = AccountRules.NormalizeEmail(email);
        if (!_emails.Add(normalized))
        {
            throw new InvalidOperationException($"The seed creates the account {normalized} twice.");
        }

        // Every seed email is unique on one domain, so the part before the @ is a unique username.
        var userName = normalized[..normalized.IndexOf('@', StringComparison.Ordinal)];
        if (!AccountRules.IsValidUserName(userName))
        {
            throw new InvalidOperationException($"The seed email {normalized} does not give a valid username.");
        }

        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            UserName = userName,
            Email = normalized,
            FirstName = firstName,
            LastName = lastName,
            DisplayName = AccountRules.DisplayName(firstName, lastName),
            EmailVerifiedAt = _verifiedAt,
            Institution = institution,
        };
        user.UserRoles.Add(new AppUserRole { User = user, Role = _roles[role] });
        _db.AppUsers.Add(user);
        return user;
    }

    private static string LettersOnly(string value) =>
        new(value.Where(char.IsAsciiLetter).Select(char.ToLowerInvariant).ToArray());
}

/// <summary>
/// Step 3 of the seed (adds the rows; the caller saves): the console accounts. The persona staff, generated DHE staff,
/// and one admissions account per participating college (06-seed-data.md "Personas").
/// </summary>
internal static class AccountSeed
{
    public const string SalemStateCode = "SSU";

    // Generated DHE staff besides the personas, so the Users page and work queue assignment have real choices.
    private static readonly (string Role, int Count)[] GeneratedStaff =
    [
        (RoleConstants.ProgramAdministrator, 2),
        (RoleConstants.OperationsAnalyst, 3),
        (RoleConstants.ReadOnly, 1),
    ];

    public static void Add(SeedAccounts accounts, ReferenceData reference, Faker faker)
    {
        var salemState = reference.Institutions.Single(i => i.Code == SalemStateCode);

        accounts.AddPersona("superadmin");
        accounts.AddPersona("erin");
        accounts.AddPersona("luis");
        accounts.AddPersona("readonly");
        accounts.AddPersona("dana", salemState);

        foreach (var (role, count) in GeneratedStaff)
        {
            for (var i = 0; i < count; i++)
            {
                var first = faker.Name.FirstName();
                var last = faker.Name.LastName();
                accounts.AddGenerated(accounts.UniqueEmail(first, last), first, last, role);
            }
        }

        foreach (var institution in reference.Institutions.Where(i => i.IsParticipating))
        {
            accounts.AddGenerated($"admissions.{institution.Slug}@{SeedAccounts.EmailDomain}", institution.ShortName, "Admissions",
                RoleConstants.InstitutionUser, institution);
        }
    }
}
