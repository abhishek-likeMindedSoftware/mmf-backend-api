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

    /// <summary>Chosen in step 2; null for Undecided.</summary>
    public Guid? ProgramId { get; set; }
    public Program? Program { get; set; }

    public Guid TermId { get; set; }
    public Term Term { get; set; } = null!;

    public ClaimStatus Status { get; set; } = ClaimStatus.Draft;

    /// <summary>1 to 7. Step 5 is skipped when no claim question template applies.</summary>
    public int CurrentStep { get; set; } = 1;

    public HousingInterest? HousingInterest { get; set; }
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

    public ICollection<ClaimAcknowledgment> Acknowledgments { get; set; } = [];
    public ICollection<ClaimConsent> Consents { get; set; } = [];
    public ICollection<ClaimEvent> Events { get; set; } = [];
    public ICollection<Delivery> Deliveries { get; set; } = [];
}
