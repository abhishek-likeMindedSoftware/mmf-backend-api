namespace MyMassFuture.Core.Entities;

/// <summary>A program the student chose on a claim (step 2). <see cref="SortOrder"/> keeps the order chosen, from 1.</summary>
public class ClaimProgram : BaseEntity
{
    public Guid ClaimId { get; set; }
    public Claim Claim { get; set; } = null!;

    public Guid ProgramId { get; set; }
    public Program Program { get; set; } = null!;

    public int SortOrder { get; set; }
}
