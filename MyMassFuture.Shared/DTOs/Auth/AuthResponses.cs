using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Users;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Auth;

// Response bodies of the auth endpoints. Portal shapes: STUDENT_GUARDIAN_PORTAL_PLAN.md section 8;
// console shapes: DHE_CONSOLE_PLAN.md section 8. The refresh token is never in a body: it is an HttpOnly cookie.

/// <summary>Portal sign-in, refresh and guardian registration.</summary>
public sealed record LoginResponse(string AccessToken, DateTime AccessTokenExpiresAt, MeDto User);

/// <summary>Console sign-in and refresh.</summary>
public sealed record ConsoleLoginResponse(string AccessToken, DateTime AccessTokenExpiresAt, ConsoleMeDto User);

/// <summary>Who is signed in to the portal (<c>GET /auth/me</c>); drives where the portal sends the user.</summary>
public sealed record MeDto(
    Guid UserId,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles,
    bool EmailVerified,
    MeStudentDto? Student,
    MeGuardianDto? Guardian,
    bool IsPreview,
    MeImpersonationDto? Impersonation = null);

/// <summary>
/// Set when a DHE staff user is signed in to the portal as the student ("Impersonate"): the portal shows a banner with
/// the staff user's name and when the session ends, and turns off what only the student may do.
/// </summary>
public sealed record MeImpersonationDto(string StaffName, DateTime EndsAt);

/// <summary>
/// The student side of <see cref="MeDto"/>. Before linking, <see cref="StudentId"/> and the record fields are null and
/// <see cref="LinkStatus"/> is NotLinked, or Locked when the account's attempts locked the record it matched.
/// </summary>
public sealed record MeStudentDto(
    Guid? StudentId,
    LinkStatus LinkStatus,
    string? PreferredName,
    bool? IsUnder18,
    bool OnboardingCompleted,
    bool OnboardingSkipped,
    string PreferredLanguage);

/// <summary>The guardian side of <see cref="MeDto"/>: the students with an Active access.</summary>
public sealed record MeGuardianDto(Guid GuardianId, IReadOnlyList<MeGuardianStudentDto> Students);

public sealed record MeGuardianStudentDto(Guid StudentId, string DisplayName);

/// <summary>
/// Who is signed in to the console (<c>GET /auth/console/me</c>): their console roles and everything those roles allow
/// (DHE_CONSOLE_PLAN.md section 7.3). The console checks <see cref="Permissions"/>, never role names.
/// </summary>
public sealed record ConsoleMeDto(
    Guid UserId,
    string Email,
    string DisplayName,
    IReadOnlyList<RoleRef> Roles,
    IReadOnlyList<string> Permissions,
    InstitutionRef? Institution,
    bool MustChangePassword,
    string Environment,
    bool DemoEnabled);

/// <summary><c>POST /auth/portal/register</c>.</summary>
public sealed record RegisterResponse(Guid UserId, bool EmailVerificationRequired);

/// <summary><c>POST /auth/verify-email</c>.</summary>
public sealed record VerifyEmailResponse(bool Verified);

/// <summary>A one-click demo sign-in button (Development and Demo only).</summary>
public sealed record DemoPersonaDto(string Key, string DisplayName, string Description, string Role);
