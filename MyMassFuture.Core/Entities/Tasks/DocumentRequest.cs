using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A request from DHE or a college for the student to upload a document.</summary>
public class DocumentRequest : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    /// <summary>Null means DHE.</summary>
    public Guid? InstitutionId { get; set; }
    public Institution? Institution { get; set; }

    public string Title { get; set; } = string.Empty;
    public string? Instructions { get; set; }
    public DocumentRequestStatus Status { get; set; } = DocumentRequestStatus.Requested;
    public string? ReturnReason { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateTime? RequestedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedByUserName { get; set; }
}
