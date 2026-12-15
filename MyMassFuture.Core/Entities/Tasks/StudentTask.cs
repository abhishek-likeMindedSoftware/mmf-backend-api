using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A checklist task for one student. Overdue is computed: not Done and DueDate before today.</summary>
public class StudentTask : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public Guid TaskTemplateId { get; set; }
    public TaskTemplate TaskTemplate { get; set; } = null!;

    /// <summary>The template title with merge fields filled.</summary>
    public string Title { get; set; } = string.Empty;

    public Guid? InstitutionId { get; set; }
    public Institution? Institution { get; set; }

    public Guid? DocumentRequestId { get; set; }
    public DocumentRequest? DocumentRequest { get; set; }

    public DateOnly? DueDate { get; set; }
    public StudentTaskStatus Status { get; set; } = StudentTaskStatus.NotStarted;
    public DateTime? CompletedAt { get; set; }
}
