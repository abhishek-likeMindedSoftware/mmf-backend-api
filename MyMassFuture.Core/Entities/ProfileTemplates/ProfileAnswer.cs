namespace MyMassFuture.Core.Entities;

/// <summary>
/// One typed answer to one question. Only the column for the question's field type is filled. A null
/// <see cref="ClaimId"/> means a profile answer, shared by every template that places the question.
/// Exactly one of Student or Guardian is set.
/// </summary>
public class ProfileAnswer : BaseEntity
{
    public Guid QuestionId { get; set; }
    public ProfileQuestion Question { get; set; } = null!;

    public Guid? StudentId { get; set; }
    public Student? Student { get; set; }

    public Guid? GuardianId { get; set; }
    public Guardian? Guardian { get; set; }

    public Guid? ClaimId { get; set; }
    public Claim? Claim { get; set; }

    public Guid? SectionEntryId { get; set; }
    public ProfileSectionEntry? SectionEntry { get; set; }

    /// <summary>ShortText, LongText, Email, Phone (E.164), SingleChoice (the LookupValue code).</summary>
    public string? ValueText { get; set; }

    /// <summary>Number; Currency in whole dollars.</summary>
    public decimal? ValueNumber { get; set; }

    public DateOnly? ValueDate { get; set; }

    /// <summary>YesNo, Acknowledgement.</summary>
    public bool? ValueBool { get; set; }

    /// <summary>JSON: MultiChoice codes as an array.</summary>
    public string? ValueJson { get; set; }

    /// <summary>File (student audience only).</summary>
    public Guid? DocumentId { get; set; }
    public StudentDocument? Document { get; set; }

    public DateTime AnsweredAt { get; set; }
}
