using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.TestSupport;

/// <summary>
/// Roles, accounts, students and the account email templates for auth tests. Adds rows to the context; the caller saves.
/// The password is a test constant, never a real one.
/// </summary>
public sealed class AccountSeeder
{
    public const string Password = "Test-password-42";

    private static readonly PasswordHasher<AppUser> Hasher = new();

    private readonly MyMassFutureDbContext _db;
    private readonly Dictionary<string, AppRole> _roles = new(StringComparer.Ordinal);
    private HighSchool? _highSchool;

    public AccountSeeder(MyMassFutureDbContext db)
    {
        _db = db;
    }

    /// <summary>The context being seeded, for rows this class has no helper for.</summary>
    public MyMassFutureDbContext Context => _db;

    /// <summary>Every role in <see cref="RoleConstants"/> and the Published English verify and reset email templates.</summary>
    public async Task SeedReferenceDataAsync()
    {
        foreach (var role in await _db.AppRoles.ToListAsync())
        {
            _roles[role.Name] = role;
        }

        string[] all = [.. RoleConstants.PortalRoles, .. RoleConstants.ConsoleRoles];
        foreach (var name in all.Where(n => !_roles.ContainsKey(n)))
        {
            var role = new AppRole { Name = name };
            _roles[name] = role;
            _db.AppRoles.Add(role);
        }

        if (!await _db.EmailTemplates.AnyAsync())
        {
            _db.EmailTemplates.AddRange(
                PublishedTemplate(EmailTemplateCodes.VerifyEmail, "Confirm your email", "<p>Hi {{display_name}}, <a href=\"{{action_link}}\">confirm your email</a>.</p>"),
                PublishedTemplate(EmailTemplateCodes.PasswordReset, "Reset your password", "<p>Hi {{display_name}}, <a href=\"{{action_link}}\">reset your password</a>.</p>"));
        }

        await _db.SaveChangesAsync();
    }

    public AppUser AddUser(
        string email,
        string role,
        bool emailVerified = true,
        Guid? institutionId = null,
        bool mustChangePassword = false,
        bool isActive = true)
    {
        var normalized = AccountRules.NormalizeEmail(email);
        var userName = normalized.Split('@')[0];
        var nameParts = userName.Split('.', 2);
        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            UserName = userName,
            Email = normalized,
            FirstName = nameParts[0],
            LastName = nameParts.Length > 1 ? nameParts[1] : string.Empty,
            DisplayName = userName,
            EmailVerifiedAt = emailVerified ? new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) : null,
            InstitutionId = institutionId,
            MustChangePassword = mustChangePassword,
            IsActive = isActive,
        };
        user.PasswordHash = Hasher.HashPassword(user, Password);
        user.UserRoles.Add(new AppUserRole { User = user, Role = _roles[role] });
        _db.AppUsers.Add(user);
        return user;
    }

    /// <summary>A student record, linked to <paramref name="user"/> when given.</summary>
    public Student AddStudent(AppUser? user, LinkStatus linkStatus, DateOnly? dateOfBirth = null, string sasid = "1012345678")
    {
        _highSchool ??= _db.HighSchools.FirstOrDefault(h => h.DeseOrgCode == "DEMO0001")
            ?? new HighSchool { DeseOrgCode = "DEMO0001", Name = "Lawrence High School", District = "Lawrence", City = "Lawrence" };
        var student = new Student
        {
            Id = Guid.NewGuid(),
            Sasid = sasid,
            FirstName = "Maya",
            LastName = "Santos",
            PreferredName = "Maya",
            DateOfBirth = dateOfBirth ?? new DateOnly(2009, 6, 2),
            HighSchool = _highSchool,
            GraduationYear = 2027,
            AddressLine1 = "12 Example St",
            City = "Lawrence",
            State = "MA",
            PostalCode = "01841",
            LinkStatus = linkStatus,
            UserId = user?.Id,
        };
        _db.Students.Add(student);
        return student;
    }

    public Institution AddInstitution(string code = "SSU") =>
        _db.Institutions.Add(new Institution
        {
            Id = Guid.NewGuid(),
            Code = code,
            Name = "Salem State University",
            ShortName = "Salem State",
            Slug = "salem-state",
            Segment = InstitutionSegment.StateUniversity,
            Region = Region.Northeast,
            City = "Salem",
            Latitude = 42.502m,
            Longitude = -70.892m,
            HousingAvailable = true,
            IsParticipating = true,
        }).Entity;

    private static EmailTemplate PublishedTemplate(string code, string subject, string body) => new()
    {
        Code = code,
        Language = "en",
        Subject = subject,
        BodyHtml = body,
        Status = PublishStatus.Published,
        Version = 1,
        PublishedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
    };
}
