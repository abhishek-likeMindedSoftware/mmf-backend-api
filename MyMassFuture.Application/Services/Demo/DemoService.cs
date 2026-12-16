using System.Net;
using System.Text.RegularExpressions;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Demo;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Demo;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Demo;

/// <inheritdoc cref="IDemoService"/>
public sealed partial class DemoService : IDemoService
{
    public const string AuditReset = "Demo.Reset";
    public const string AuditEntityName = "Demo";
    public const string ResetReason = "Demo reset";

    /// <summary>The longest plain text preview of a message body in the grid.</summary>
    public const int PreviewLength = 160;

    private const string NoAdmin = "Only a Program Administrator can reset the demo.";
    private const string NoOperator = "Only a Program Administrator or Operations Analyst can open the outbox.";

    /// <summary>The Outbox grid. <c>q</c> searches the address, the subject, the template and the student's name. Newest first.</summary>
    public static readonly GridDefinition<OutboxGridSource, OutboxItemDto> OutboxGrid =
        new GridDefinition<OutboxGridSource, OutboxItemDto>("outbox", m => m.Id, m => ToDto(m, withHtml: false))
            .Field("channel", "Channel", m => m.Channel)
            .Field("to", "To", m => m.To)
            .Field("subject", "Subject", m => m.Subject)
            .Field("templateCode", "Template", m => m.TemplateCode)
            .Field("student.lastName", "Student last name", m => m.StudentLastName)
            .Field("sentAt", "Sent", m => m.SentAt)
            .Search(m => m.To, m => m.Subject, m => m.TemplateCode, m => m.StudentLastName, m => m.StudentFirstName)
            .SortBy("sentAt", descending: true);

    private readonly IOutboxRepository _outbox;
    private readonly IDemoResetter _resetter;
    private readonly IAppEnvironment _app;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;
    private readonly IGridService _grid;

    public DemoService(
        IOutboxRepository outbox,
        IDemoResetter resetter,
        IAppEnvironment app,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IClock clock,
        IGridService grid)
    {
        _outbox = outbox;
        _resetter = resetter;
        _app = app;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
        _grid = grid;
    }

    // ---------- outbox ----------

    public Task<ServiceResult<GridResult<OutboxItemDto>>> GetOutboxPageAsync(GridQuery query, CancellationToken cancellationToken) =>
        OutboxRefusal() is { } refusal
            ? Task.FromResult(ServiceResult<GridResult<OutboxItemDto>>.FailedFrom(refusal))
            : _grid.PageAsync(OutboxGrid, _outbox.GridRows(), query, cancellationToken);

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetOutboxValuesAsync(GridValuesQuery query, CancellationToken cancellationToken) =>
        OutboxRefusal() is { } refusal
            ? Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.FailedFrom(refusal))
            : _grid.ValuesAsync(OutboxGrid, _outbox.GridRows(), query, cancellationToken);

    public Task<ServiceResult<GridFile>> ExportOutboxAsync(GridExportQuery query, CancellationToken cancellationToken) =>
        OutboxRefusal() is { } refusal
            ? Task.FromResult(ServiceResult<GridFile>.FailedFrom(refusal))
            : _grid.ExportAsync(OutboxGrid, _outbox.GridRows(), query, cancellationToken);

    public async Task<ServiceResult<OutboxItemDto>> GetOutboxItemAsync(Guid id, CancellationToken cancellationToken)
    {
        if (OutboxRefusal() is { } refusal) return ServiceResult<OutboxItemDto>.FailedFrom(refusal);
        var message = await _outbox.FindAsync(id, cancellationToken);
        return message is null ? ServiceResult<OutboxItemDto>.NotFound("We could not find that message.") : ServiceResult<OutboxItemDto>.Ok(ToDto(message, withHtml: true));
    }

    // ---------- reset ----------

    public async Task<ServiceResult<ResetDemoResultDto>> ResetAsync(ResetDemoRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!_app.DemoEnabled) return ServiceResult<ResetDemoResultDto>.NotFound();
        if (!ConsoleCaller.IsAdministrator(_currentUser)) return ServiceResult<ResetDemoResultDto>.Forbidden(NoAdmin);

        var state = request.MayaState?.Trim().ToLowerInvariant();
        if (state is not (ResetDemoRequest.Fresh or ResetDemoRequest.Claimed))
        {
            return ServiceResult<ResetDemoResultDto>.ValidationFailed(new Dictionary<string, string[]>
            {
                ["mayaState"] = [$"Choose {ResetDemoRequest.Fresh} or {ResetDemoRequest.Claimed}."],
            });
        }

        // The resetter saves in its own transaction; this action and reason go with its first save.
        _auditContext.Reason = ResetReason;
        _auditContext.AddAction(AuditReset, AuditEntityName, Guid.Empty, newValue: $"maya={state}");
        var changes = await _resetter.ResetAsync(state == ResetDemoRequest.Claimed, cancellationToken);
        return ServiceResult<ResetDemoResultDto>.Ok(new ResetDemoResultDto(_clock.UtcNow, state, changes));
    }

    // ---------- helpers ----------

    /// <summary>Not found while demo features are off; forbidden for anyone but a Program Administrator or Operations Analyst.</summary>
    private ServiceResult? OutboxRefusal() =>
        !_app.DemoEnabled ? ServiceResult.NotFound()
        : !ConsoleCaller.IsStaffOperator(_currentUser) ? ServiceResult.Forbidden(NoOperator)
        : null;

    public static OutboxItemDto ToDto(OutboxGridSource m, bool withHtml) => new(
        m.Id,
        m.Channel,
        m.To,
        m.Subject,
        Preview(m.Channel == NotificationChannel.Email ? m.Body : WebUtility.HtmlEncode(m.Body)),
        withHtml && m.Channel == NotificationChannel.Email ? m.Body : null,
        m.TemplateCode,
        m.StudentId is { } id
            ? new StudentRef(id, $"{m.StudentPreferredName ?? m.StudentFirstName} {m.StudentLastName}", m.StudentLastName ?? string.Empty,
                m.StudentFirstName ?? string.Empty, m.SasidLast4 ?? string.Empty)
            : null,
        m.SentAt);

    /// <summary>The body as one line of plain text, at most <see cref="PreviewLength"/> characters.</summary>
    public static string Preview(string html)
    {
        var text = Whitespace().Replace(WebUtility.HtmlDecode(Tags().Replace(html, " ")), " ").Trim();
        return text.Length <= PreviewLength ? text : string.Concat(text.AsSpan(0, PreviewLength - 3), "...");
    }

    [GeneratedRegex("<[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();
}
