using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A file in the student's Documents: uploads, offer letters and claim receipts. The bytes live in file storage.</summary>
public class StudentDocument : BaseEntity
{
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public DocumentCategory Category { get; set; }

    public Guid? DocumentRequestId { get; set; }
    public DocumentRequest? DocumentRequest { get; set; }

    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }

    /// <summary>The key in <c>IFileStorage</c>.</summary>
    public string StorageKey { get; set; } = string.Empty;

    public ActorType Source { get; set; }
    public DateTime UploadedAt { get; set; }
    public bool IsRemoved { get; set; }
}
