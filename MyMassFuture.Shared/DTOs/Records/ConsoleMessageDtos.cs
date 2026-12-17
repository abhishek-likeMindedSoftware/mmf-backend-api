using MyMassFuture.Shared.DTOs.Common;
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

/// <summary>One document request: a grid row, and the Student 360 list. <c>UploadedFileName</c> is the newest upload; <c>UploadCount</c> counts every upload still kept.</summary>
public sealed record ConsoleDocumentRequestDto(
    Guid Id, Guid StudentId, string StudentName, string SasidLast4, string Title, string? Instructions, string RequestedBy, DocumentRequestStatus Status,
    DateOnly? DueDate, DateTime? RequestedAt, string? ReturnReason, string? ReviewedBy, DateTime? ReviewedAt, string? UploadedFileName, bool CanReview,
    int UploadCount);

/// <summary>
/// One request with every file the student uploaded for it, newest first (each opens through <c>GET /console/documents/{id}/file</c>),
/// and the Accept and Return actions.
/// </summary>
public sealed record ConsoleDocumentRequestDetailDto(
    ConsoleDocumentRequestDto Request, IReadOnlyList<StudentDocumentDto> Uploads, IReadOnlyList<ActionStateDto> Actions);

/// <summary>Names the student by <c>Sasid</c> (the Document requests page) or by <c>StudentId</c> (Student 360, which only holds the masked SASID); <c>StudentId</c> wins when both are sent.</summary>
public sealed record CreateDocumentRequestRequest(string? Sasid, string? Title, string? Instructions, DateOnly? DueDate, Guid? StudentId = null);

/// <summary>
/// One student in the "New document request" picker (<c>GET /api/console/document-requests/students</c>). <see cref="Detail"/> is what tells
/// two students with the same name apart: a college sees the claim number and its status, DHE staff the last four digits of the SASID.
/// </summary>
public sealed record DocumentRequestStudentDto(Guid StudentId, string Name, string Detail);

public sealed record ReturnDocumentRequest(string? Reason);
