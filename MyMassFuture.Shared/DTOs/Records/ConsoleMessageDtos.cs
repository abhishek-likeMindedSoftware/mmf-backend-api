using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Records;

/// <summary>One conversation in the staff inbox. <c>UnreadCount</c> is what the student wrote that nobody on staff has opened yet.</summary>
public sealed record ConsoleThreadRowDto(
    Guid Id, string Subject, Guid StudentId, string StudentName, string SasidLast4, string With, ThreadCategory Category, ThreadStatus Status,
    DateTime LastMessageAt, int UnreadCount, string Preview);

public sealed record ConsoleMessageDto(Guid Id, ActorType SenderType, string SenderLabel, string Body, DateTime SentAt);

public sealed record ConsoleThreadDto(
    Guid Id, string Subject, Guid StudentId, string StudentName, string SasidLast4, string With, ThreadCategory Category, ThreadStatus Status,
    DateTime LastMessageAt, int UnreadCount, IReadOnlyList<ConsoleMessageDto> Messages);

public sealed record ReplyRequest(string? Body);

// ---------- document requests (staff side) ----------

public sealed record ConsoleDocumentRequestDto(
    Guid Id, Guid StudentId, string StudentName, string SasidLast4, string Title, string? Instructions, string RequestedBy, DocumentRequestStatus Status,
    DateOnly? DueDate, DateTime? RequestedAt, string? ReturnReason, string? ReviewedBy, DateTime? ReviewedAt, string? UploadedFileName, bool CanReview);

public sealed record CreateDocumentRequestRequest(string? Sasid, string? Title, string? Instructions, DateOnly? DueDate);

public sealed record ReturnDocumentRequest(string? Reason);
