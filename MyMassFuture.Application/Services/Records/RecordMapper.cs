using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Records;

/// <summary>Entity to DTO for the student's own records, shared by the services of this folder.</summary>
internal static class RecordMapper
{
    public const string PortalHome = "/portal";

    /// <summary>The page a checklist task opens, by task template code (templates carry no link of their own).</summary>
    public static string? TaskLink(string templateCode) => templateCode switch
    {
        "REVIEW_OFFERS" => "/portal/offers",
        "COMPARE_TOP_CHOICES" => "/portal/compare",
        "MAKE_COST_PLAN" => "/portal/planner",
        "INVITE_GUARDIAN" => "/portal/family",
        "CLAIM_SPOT" => "/portal/claim",
        "FINAL_TRANSCRIPT" or "DOCUMENT_REQUEST" => "/portal/documents",
        _ => null,
    };

    public static StudentDocumentDto Document(StudentDocument d, bool accepted) => new(
        d.Id, d.Category, d.FileName, d.ContentType, d.SizeBytes, d.UploadedAt, d.Source, d.Source == ActorType.Student && !accepted);

    public static ClaimEventDto Event(ClaimEvent e) => new(e.Id, e.EventType, e.Summary, e.ActorType, e.OccurredAt);

    public static string WithLabel(Institution? institution) => institution?.ShortName ?? "DHE";

    public static string SenderLabel(Message m, Institution? institution) => m.SenderType switch
    {
        ActorType.Student => "You",
        ActorType.Institution => institution?.ShortName ?? "The college",
        ActorType.Staff => "DHE",
        ActorType.Guardian => "Your guardian",
        _ => "MyMassFuture",
    };

    public static int Unread(MessageThread t) => t.Messages.Count(m => m.SenderType != ActorType.Student && m.ReadByStudentAt is null);
}
