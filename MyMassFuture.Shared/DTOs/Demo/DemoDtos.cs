using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Shared.DTOs.Demo;

/// <summary>
/// One email or text message in the demo outbox (DHE_CONSOLE_PLAN.md section 8.2). <c>Html</c> is the full email body and comes
/// only from <c>GET /console/outbox/{id}</c>; grid rows carry the plain text <c>BodyPreview</c>.
/// </summary>
public sealed record OutboxItemDto(
    Guid Id, NotificationChannel Channel, string To, string? Subject, string BodyPreview, string? Html, string? TemplateCode, StudentRef? Student,
    DateTime SentAt);

/// <summary>The body of <c>POST /console/demo/reset</c>: Maya's starting state, <c>fresh</c> (no claim) or <c>claimed</c> (claimed at Salem State).</summary>
public sealed class ResetDemoRequest
{
    public const string Fresh = "fresh";
    public const string Claimed = "claimed";

    public string? MayaState { get; set; }
}

/// <summary>When the reset finished, and what it put back.</summary>
public sealed record ResetDemoResultDto(DateTime ResetAt, string MayaState, IReadOnlyList<string> Changes);
