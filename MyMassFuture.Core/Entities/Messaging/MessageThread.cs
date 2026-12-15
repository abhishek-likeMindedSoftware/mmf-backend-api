using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A conversation between a student and DHE or a college.</summary>
public class MessageThread : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    /// <summary>Null means DHE.</summary>
    public Guid? InstitutionId { get; set; }
    public Institution? Institution { get; set; }

    public Guid? OfferId { get; set; }
    public Offer? Offer { get; set; }

    public string Subject { get; set; } = string.Empty;
    public ThreadCategory Category { get; set; }
    public ThreadStatus Status { get; set; } = ThreadStatus.Open;
    public DateTime LastMessageAt { get; set; }

    public ICollection<Message> Messages { get; set; } = [];
}
