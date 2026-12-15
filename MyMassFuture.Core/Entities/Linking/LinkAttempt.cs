using MyMassFuture.Core.Auditing;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>One row per linking step attempt. Never stores identity question answers.</summary>
public class LinkAttempt : BaseEntity
{
    /// <summary>The signed-in account making the attempt.</summary>
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public LinkStep Step { get; set; }
    public string? EnteredFirstName { get; set; }
    public string? EnteredLastName { get; set; }

    [AuditMask(AuditMaskKind.YearOnly)]
    public DateOnly? EnteredDateOfBirth { get; set; }

    public string? EnteredEmail { get; set; }

    /// <summary>The single match, if any.</summary>
    public Guid? CandidateStudentId { get; set; }
    public Student? CandidateStudent { get; set; }

    /// <summary>Comma-separated IdentityQuestion codes.</summary>
    public string? QuestionCodesAsked { get; set; }

    public LinkResult Result { get; set; }

    /// <summary>Running count for this user and candidate.</summary>
    public int FailedSetCount { get; set; }

    [NotAudited]
    public string? ClientIpHash { get; set; }
}
