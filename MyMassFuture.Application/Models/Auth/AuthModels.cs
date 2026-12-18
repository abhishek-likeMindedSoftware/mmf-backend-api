using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Auth;

/// <summary>What goes into an access token: the account, its roles and its scope ids.</summary>
public sealed record TokenSubject(
    Guid UserId,
    string UserName,
    string Email,
    IReadOnlyList<string> Roles,
    Guid? StudentId,
    Guid? GuardianId,
    Guid? InstitutionId);

public sealed record IssuedAccessToken(string Token, DateTime ExpiresAt);

/// <summary>
/// The staff user of an impersonation session (MASTER_PLAN.md section 5.2): who they are, and when the session ends
/// (UTC). Every token of the session expires by <see cref="EndsAt"/>.
/// </summary>
public sealed record Impersonator(Guid UserId, string UserName, string DisplayName, DateTime EndsAt);

/// <summary>The staff user and end time of an impersonation session, for <c>MeDto.Impersonation</c>.</summary>
public sealed record ImpersonationView(Guid ImpersonatorUserId, string ImpersonatorDisplayName, DateTime EndsAt);

/// <summary>The refresh token value goes to the cookie; only <see cref="Hash"/> is stored.</summary>
public sealed record IssuedRefreshToken(string Token, string Hash, DateTime ExpiresAt);

/// <summary>
/// A signed-in session: the access token and user for the response body, and the refresh token the controller puts
/// in the HttpOnly cookie for <see cref="App"/>.
/// </summary>
public sealed record AuthSession<TUser>(
    string App,
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    TUser User);

/// <summary>The scope ids of an account: the linked student record and the guardian record, when there are any.</summary>
public sealed record AccountScope(Guid? StudentId, Guid? GuardianId);

/// <summary>The student fields <c>MeDto</c> needs.</summary>
public sealed record StudentSummaryView(
    Guid StudentId,
    LinkStatus LinkStatus,
    string FirstName,
    string LastName,
    string? PreferredName,
    string? Email,
    DateOnly DateOfBirth,
    string PreferredLanguage,
    DateTime? OnboardingCompletedAt,
    DateTime? OnboardingSkippedAt);

public sealed record GuardianStudentView(Guid StudentId, string FirstName, string LastName, string? PreferredName);

/// <summary>A portal account and everything <c>GET /auth/me</c> shows.</summary>
public sealed record PortalAccountView(
    Guid UserId,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles,
    DateTime? EmailVerifiedAt,
    StudentSummaryView? Student,
    bool HasLockedLinkAttempt,
    Guid? GuardianId,
    IReadOnlyList<GuardianStudentView> GuardianStudents);

/// <summary>A console account and everything <c>GET /auth/console/me</c> shows.</summary>
public sealed record ConsoleAccountView(
    Guid UserId,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles,
    bool MustChangePassword,
    string? InstitutionCode,
    string? InstitutionShortName,
    string? InstitutionSlug,
    InstitutionSegment? InstitutionSegment);
