using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A student's claim of one offer (03-business-rules.md section 4).</summary>
public class Claim : BaseEntity
{
    /// <summary><c>DA-{year}-{6-digit sequence}</c>, assigned when the draft is created. Unique.</summary>
    public string ClaimNumber { get; set; } = string.Empty;

    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public Guid OfferId { get; set; }
    public Offer Offer { get; set; } = null!;

    /// <summary>Copied from the offer, for institution scoping.</summary>
    public Guid InstitutionId { get; set; }
    public Institution Institution { get; set; } = null!;

    /// <summary>Chosen in step 2: the first of <see cref="ProgramChoices"/>; null for Undecided.</summary>
    public Guid? ProgramId { get; set; }
    public Program? Program { get; set; }

    public Guid TermId { get; set; }
    public Term Term { get; set; } = null!;

    public ClaimStatus Status { get; set; } = ClaimStatus.Draft;

    /// <summary>1 to 7. Step 5 is skipped when no claim question template applies.</summary>
    public int CurrentStep { get; set; } = 1;

    /// <summary>True when the student chose "not sure yet" in step 2 (then <see cref="ProgramId"/> is null).</summary>
    public bool ProgramUndecided { get; set; }

    public HousingInterest? HousingInterest { get; set; }

    /// <summary>Step 3, only meaningful when housing interest is on campus.</summary>
    public bool AccommodationFlag { get; set; }

    public bool LlcInterest { get; set; }

    /// <summary>Step 5: the full legal name the student typed as their signature.</summary>
    public string? TypedName { get; set; }

    /// <summary>Step 4: the contact details confirmed for this claim (also saved to the student's profile).</summary>
    public string? ContactEmail { get; set; }
    public string? ContactMobilePhone { get; set; }
    public bool ContactSmsOptIn { get; set; }

    /// <summary>The college's claim questions template and version this claim was started with. Frozen: a later publish does not change it.</summary>
    public Guid? ClaimFormTemplateId { get; set; }
    public int? ClaimFormVersion { get; set; }
    public DateTime? ConfirmedProfileAt { get; set; }
    public DateTime? ConfirmedContactAt { get; set; }
    public DateTime? ConfirmedClaimQuestionsAt { get; set; }
    public string? CommunicationLanguage { get; set; }
    public DateTime LastSavedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? WithdrawnAt { get; set; }
    public string? WithdrawReasonCode { get; set; }

    /// <summary><c>student:</c> or <c>staff:</c> actor id.</summary>
    public string? WithdrawnBy { get; set; }

    /// <summary>Set at submit from the student's age and the program setting.</summary>
    public bool RequiresGuardianConsent { get; set; }

    /// <summary>
    /// Every program chosen in step 2, in the order chosen: one row, or more when the college allows several
    /// (<see cref="Institution.AllowMultiplePrograms"/>). Empty for Undecided, and on claims saved before choices were kept.
    /// </summary>
    public ICollection<ClaimProgram> ProgramChoices { get; set; } = [];

    public ICollection<ClaimAcknowledgment> Acknowledgments { get; set; } = [];
    public ICollection<ClaimConsent> Consents { get; set; } = [];
    public ICollection<ClaimEvent> Events { get; set; } = [];
    public ICollection<Delivery> Deliveries { get; set; } = [];
}
