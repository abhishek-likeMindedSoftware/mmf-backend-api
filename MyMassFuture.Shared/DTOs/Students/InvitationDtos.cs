using System.ComponentModel.DataAnnotations;

namespace MyMassFuture.Shared.DTOs.Students;

/// <summary>The students to email a link invitation to.</summary>
public sealed record SendInvitationsRequest([Required] IReadOnlyList<Guid> StudentIds);

/// <summary>A student (or file row) that was left out, and why.</summary>
public sealed record SkippedItemDto(string Name, string Reason);

public sealed record SendInvitationsResultDto(int Sent, IReadOnlyList<SkippedItemDto> Skipped);

public sealed record ImportContactsResultDto(int Updated, IReadOnlyList<SkippedItemDto> Skipped);

public sealed record InvitationTokenRequest([Required, MaxLength(200)] string Token);

/// <summary>What the accept page shows before the student chooses a password.</summary>
public sealed record InvitationPreviewDto(string FirstName, string EmailMasked, DateTime ExpiresAt);

/// <summary>Creates the student's account from an invitation. The record is linked later, through Find your record.</summary>
public sealed record AcceptInvitationRequest(
    [Required, MaxLength(200)] string Token,
    [Required, MaxLength(128)] string Password);
