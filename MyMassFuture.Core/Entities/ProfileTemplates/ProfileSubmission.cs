using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>
/// One person's progress on one template version: a summary row for completion, lists and reports. The answers
/// belong to the person (or the claim). Exactly one of Student or Guardian is set.
/// </summary>
public class ProfileSubmission : BaseEntity
{
    public Guid TemplateId { get; set; }
    public ProfileTemplate Template { get; set; } = null!;

    /// <summary>Copied from the template, for audit.</summary>
    public int TemplateVersion { get; set; }

    public Guid? StudentId { get; set; }
    public Student? Student { get; set; }

    public Guid? GuardianId { get; set; }
    public Guardian? Guardian { get; set; }

    /// <summary>ClaimQuestions only.</summary>
    public Guid? ClaimId { get; set; }
    public Claim? Claim { get; set; }

    public ProfileSubmissionStatus Status { get; set; } = ProfileSubmissionStatus.InProgress;
    public int CompletionPercent { get; set; }
    public DateTime? CompletedAt { get; set; }
}
