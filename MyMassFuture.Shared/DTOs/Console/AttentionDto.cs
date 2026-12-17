namespace MyMassFuture.Shared.DTOs.Console;

/// <summary>
/// <c>GET /api/console/attention</c>: what waits on the caller, for the side menu badges and the notification bell
/// (DHE_CONSOLE_PLAN.md section 8.3). Only the things with a count above zero are listed, in the order the bell shows them.
/// </summary>
public sealed record AttentionDto(IReadOnlyList<AttentionItemDto> Items);

/// <summary>
/// One thing that needs attention. <see cref="Key"/> is an <c>AttentionKeys</c> value the menu uses to put the badge on an item.
/// <see cref="Count"/> counts students for messages, deliveries and documents (one student with three messages is one), and work
/// items for the work queue and corrections. <see cref="Message"/> is a plain sentence for the bell; <see cref="Route"/> is the console page.
/// </summary>
public sealed record AttentionItemDto(string Key, int Count, string Message, string Route);

/// <summary>The <see cref="AttentionItemDto.Key"/> values.</summary>
public static class AttentionKeys
{
    public const string WorkQueue = "workQueue";
    public const string Corrections = "corrections";
    public const string Messages = "messages";
    public const string Deliveries = "deliveries";
    public const string DocumentRequests = "documentRequests";
}
