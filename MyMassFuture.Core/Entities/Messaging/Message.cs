using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>One message in a thread. Attachments are student documents, through the join table <c>MessageAttachments</c>.</summary>
public class Message : BaseEntity
{
    public Guid ThreadId { get; set; }
    public MessageThread Thread { get; set; } = null!;

    public ActorType SenderType { get; set; }
    public string? SenderUserName { get; set; }
    public string Body { get; set; } = string.Empty;
    public DateTime SentAt { get; set; }
    public DateTime? ReadByStudentAt { get; set; }
    public DateTime? ReadByStaffAt { get; set; }

    public ICollection<StudentDocument> Attachments { get; set; } = [];
}
