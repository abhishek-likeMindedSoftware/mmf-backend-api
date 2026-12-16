using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Models.Demo;

/// <summary>The flat query row of the Outbox grid; every column is one SQL expression.</summary>
public sealed class OutboxGridSource
{
    public Guid Id { get; init; }
    public NotificationChannel Channel { get; init; }
    public string To { get; init; } = string.Empty;
    public string? Subject { get; init; }
    public string Body { get; init; } = string.Empty;
    public string? TemplateCode { get; init; }
    public Guid? StudentId { get; init; }
    public string? StudentFirstName { get; init; }
    public string? StudentLastName { get; init; }
    public string? StudentPreferredName { get; init; }
    public string? SasidLast4 { get; init; }
    public DateTime SentAt { get; init; }
}
