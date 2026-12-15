namespace MyMassFuture.Core.Entities;

/// <summary>
/// The Cost Planner's inputs for one offer, in whole dollars. The gap is computed by <c>PlannerService</c>
/// (02-data-model.md section 4), never stored. Unique on (Student, Offer).
/// </summary>
public class AffordabilityPlan : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public Guid OfferId { get; set; }
    public Offer Offer { get; set; } = null!;

    public int ScholarshipsOutside { get; set; }
    public int FamilyContributionPerYear { get; set; }
    public int SavingsPerYear { get; set; }
    public int WorkHoursPerWeek { get; set; }
    public int HourlyWage { get; set; }
    public int OtherResources { get; set; }
    public DateTime LastSavedAt { get; set; }
}
