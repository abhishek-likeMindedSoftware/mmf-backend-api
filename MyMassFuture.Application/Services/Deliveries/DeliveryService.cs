using System.Text.Json;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Deliveries;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Deliveries;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Deliveries;

/// <inheritdoc cref="IDeliveryService"/>
public sealed class DeliveryService : IDeliveryService
{
    public const string GridName = "deliveries";
    public const int HistoryMax = 100;
    public const int AcknowledgeMax = 200;

    public const string ActionResend = "Resend";
    public const string ActionAcknowledge = "Acknowledge";

    private const string NotFoundMessage = "We could not find that record.";
    private const string ReasonMessage = "Enter a reason of 10 to 500 characters.";

    /// <summary>
    /// The Deliveries grid. <c>q</c> searches the claim number, the student's names and the college. Newest first
    /// (index IX_Deliveries_InstitutionId_Status serves a college's views).
    /// </summary>
    public static readonly GridDefinition<DeliveryGridSource, DeliveryRowDto> Grid =
        new GridDefinition<DeliveryGridSource, DeliveryRowDto>(GridName, d => d.Id, ToRow)
            .Field("claimNumber", "Claim number", d => d.ClaimNumber)
            .Field("action", "Action", d => d.Action)
            .Field("student.lastName", "Student", d => d.StudentName)
            .Field("institution", "College", d => d.InstitutionShortName)
            .Field("channelType", "Channel", d => d.ChannelType)
            .Field("status", "Status", d => d.Status)
            .Field("attemptCount", "Attempts", d => d.AttemptCount)
            .Field("lastAttemptAt", "Last attempt", d => d.LastAttemptAt)
            .Field("lastError", "Last error", d => d.LastError)
            .Field("program", "Program", d => d.ProgramName)
            .Field("housing", "Housing", d => d.Housing)
            .Field("acknowledgedAt", "Acknowledged", d => d.AcknowledgedAt)
            .Field("acknowledgedBy", "Acknowledged by", d => d.AcknowledgedBy)
            .Field("createdAt", "Created", d => d.CreatedAt)
            .Search(d => d.ClaimNumber, d => d.StudentFirstName, d => d.StudentLastName, d => d.StudentPreferredName, d => d.InstitutionShortName)
            .SortBy("createdAt", descending: true)
            .SortBy("claimNumber");

    private readonly IDeliveryRepository _deliveries;
    private readonly IClaimRepository _claims;
    private readonly IDeliveryDispatcher _dispatcher;
    private readonly IGridService _grid;
    private readonly IGridQueryExecutor _query;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public DeliveryService(
        IDeliveryRepository deliveries,
        IClaimRepository claims,
        IDeliveryDispatcher dispatcher,
        IGridService grid,
        IGridQueryExecutor query,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IClock clock)
    {
        _deliveries = deliveries;
        _claims = claims;
        _dispatcher = dispatcher;
        _grid = grid;
        _query = query;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public Task<ServiceResult<GridResult<DeliveryRowDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken) =>
        Allowed() ? _grid.PageAsync(Grid, Rows(), query, cancellationToken) : Task.FromResult(ServiceResult<GridResult<DeliveryRowDto>>.Forbidden());

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken) =>
        Allowed() ? _grid.ValuesAsync(Grid, Rows(), query, cancellationToken) : Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.Forbidden());

    public Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken) =>
        Allowed() ? _grid.ExportAsync(Grid, Rows(), query, cancellationToken) : Task.FromResult(ServiceResult<GridFile>.Forbidden());

    public async Task<ServiceResult<DeliveryDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Allowed() ? await DetailAsync(id, cancellationToken) : ServiceResult<DeliveryDetailDto>.Forbidden();

    public async Task<ServiceResult<DeliveryDetailDto>> ResendAsync(Guid id, ReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!ConsoleCaller.IsStaffOperator(_currentUser))
        {
            return ServiceResult<DeliveryDetailDto>.Forbidden();
        }

        var delivery = await _deliveries.FindAsync(id, cancellationToken);
        if (delivery is null)
        {
            return ServiceResult<DeliveryDetailDto>.NotFound(NotFoundMessage);
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<DeliveryDetailDto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        }

        if (!IsResendable(delivery.Status))
        {
            return ServiceResult<DeliveryDetailDto>.Conflict(
                DeliveryErrorCodes.NotResendable, "Only queued, failed or delivered records can be sent again.");
        }

        await _dispatcher.SendAsync(id, request.Reason.Trim(), cancellationToken);
        var detail = await DetailAsync(id, cancellationToken);
        if (!detail.Success || detail.Data is null)
        {
            return detail;
        }

        var sent = detail.Data.Attempts.Count > 0 && detail.Data.Attempts[^1].Succeeded;
        return ServiceResult<DeliveryDetailDto>.Ok(
            detail.Data, sent ? "The record was sent again." : "The college did not accept the record. See the attempts for the error.");
    }

    public async Task<ServiceResult<AcknowledgeResultDto>> AcknowledgeAsync(AcknowledgeDeliveriesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Only the college that received a record confirms it; DHE staff read.
        if (ConsoleCaller.InstitutionScope(_currentUser) is not { } college)
        {
            return ServiceResult<AcknowledgeResultDto>.Forbidden();
        }

        var ids = (request.Ids ?? []).Distinct().ToList();
        if (ids.Count is 0 or > AcknowledgeMax)
        {
            return ServiceResult<AcknowledgeResultDto>.ValidationFailed(
                new Dictionary<string, string[]> { ["ids"] = [$"Choose between 1 and {AcknowledgeMax} records."] });
        }

        // Another college's record is "not found", never "forbidden".
        var found = (await _deliveries.FindManyAsync(ids, cancellationToken)).Where(d => d.InstitutionId == college).ToDictionary(d => d.Id);
        var now = _clock.UtcNow;
        var by = _currentUser.UserName ?? _currentUser.ActorId;
        var skipped = new List<AcknowledgeSkippedDto>();
        var acknowledged = 0;
        foreach (var id in ids)
        {
            if (!found.TryGetValue(id, out var delivery))
            {
                skipped.Add(new AcknowledgeSkippedDto(id, string.Empty, NotFoundMessage));
                continue;
            }

            if (Refusal(delivery) is { } reason)
            {
                skipped.Add(new AcknowledgeSkippedDto(id, delivery.Claim.ClaimNumber, reason));
                continue;
            }

            var claim = delivery.Claim;
            if (delivery.Action == DeliveryAction.Claim && claim.Status is ClaimStatus.Submitted or ClaimStatus.Delivered)
            {
                CollegeAcknowledgement.Apply(claim, delivery, _claims, by, now);
            }
            else
            {
                // A withdrawal record, or a claim already confirmed on the Claims page: only the record changes.
                CollegeAcknowledgement.MarkDelivery(delivery, by, now);
            }

            acknowledged++;
        }

        if (acknowledged > 0)
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var message = acknowledged == 1 ? "1 record acknowledged." : $"{acknowledged} records acknowledged.";
        return ServiceResult<AcknowledgeResultDto>.Ok(new AcknowledgeResultDto(acknowledged, skipped), message);
    }

    // ---------- rules ----------

    /// <summary>Queued too: without the background worker (MASTER_PLAN.md D8) a record that was never sent waits for staff.</summary>
    public static bool IsResendable(DeliveryStatus status) => status is DeliveryStatus.Queued or DeliveryStatus.Failed or DeliveryStatus.Delivered;

    /// <summary>Why a college cannot acknowledge the record, or null when it can.</summary>
    private static string? Refusal(Delivery delivery) => delivery switch
    {
        { Status: DeliveryStatus.Acknowledged } => "This record is already acknowledged.",
        { Status: not DeliveryStatus.Delivered } => "Only delivered records can be acknowledged.",
        { Action: DeliveryAction.Claim, Claim.Status: ClaimStatus.Withdrawn } => "The student withdrew this claim, so there is nothing to confirm.",
        _ => null,
    };

    // ---------- scope ----------

    /// <summary>A DHE staff role or a college user; anyone else is turned away (the controller's policy says the same).</summary>
    private bool Allowed() => ConsoleCaller.IsStaff(_currentUser) || ConsoleCaller.InstitutionScope(_currentUser) is not null;

    private IQueryable<DeliveryGridSource> Rows()
    {
        var rows = _deliveries.GridRows();
        return ConsoleCaller.InstitutionScope(_currentUser) is { } college ? rows.Where(r => r.InstitutionId == college) : rows;
    }

    // ---------- shaping ----------

    private async Task<ServiceResult<DeliveryDetailDto>> DetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = (await _query.ToListAsync(Rows().Where(r => r.Id == id), cancellationToken)).FirstOrDefault();
        var view = row is null ? null : await _deliveries.GetDetailAsync(id, cancellationToken);
        if (row is null || view is null)
        {
            return ServiceResult<DeliveryDetailDto>.NotFound(NotFoundMessage);
        }

        var history = await _deliveries.GetHistoryAsync(id, view.Attempts.Select(a => a.Id).ToList(), HistoryMax, cancellationToken);
        using var payload = JsonDocument.Parse(view.PayloadJson);
        var basics = ToRow(row);
        return ServiceResult<DeliveryDetailDto>.Ok(new DeliveryDetailDto
        {
            Id = basics.Id,
            ClaimNumber = basics.ClaimNumber,
            Action = basics.Action,
            Student = basics.Student,
            Institution = basics.Institution,
            ChannelType = basics.ChannelType,
            Status = basics.Status,
            AttemptCount = basics.AttemptCount,
            LastAttemptAt = basics.LastAttemptAt,
            LastError = basics.LastError,
            ProgramName = basics.ProgramName,
            HousingInterest = basics.HousingInterest,
            AcknowledgedAt = basics.AcknowledgedAt,
            AcknowledgedBy = basics.AcknowledgedBy,
            CreatedAt = basics.CreatedAt,
            PayloadVersion = view.PayloadVersion,
            Payload = payload.RootElement.Clone(),
            Attempts = view.Attempts
                .Select(a => new DeliveryAttemptDto(a.AttemptNumber, a.AttemptedAt, a.Succeeded, a.HttpStatus, a.Error, a.DurationMs, a.TriggeredBy, a.ResendReason))
                .ToList(),
            History = history,
            Actions = ActionsFor(row),
        });
    }

    private IReadOnlyList<ActionStateDto> ActionsFor(DeliveryGridSource row)
    {
        if (ConsoleCaller.InstitutionScope(_currentUser) is not null)
        {
            var refusal = row.Status switch
            {
                DeliveryStatus.Delivered when row.Action == DeliveryAction.Claim && row.ClaimWithdrawn => "The student withdrew this claim, so there is nothing to confirm.",
                DeliveryStatus.Delivered => null,
                DeliveryStatus.Acknowledged => "This record is already acknowledged.",
                _ => "Only delivered records can be acknowledged.",
            };
            return [new ActionStateDto(ActionAcknowledge, refusal is null, refusal)];
        }

        var operatorRole = ConsoleCaller.IsStaffOperator(_currentUser);
        var resendable = IsResendable(row.Status);
        return
        [
            new ActionStateDto(ActionResend, operatorRole && resendable,
                !operatorRole ? "Only Program Administrators and Operations Analysts can send a record again."
                : resendable ? null : "The college already acknowledged this record."),
        ];
    }

    private static DeliveryRowDto ToRow(DeliveryGridSource d) => new()
    {
        Id = d.Id,
        ClaimNumber = d.ClaimNumber,
        Action = DeliveryPayload.ActionName(d.Action),
        Student = new DeliveryStudentDto(d.StudentId, $"{d.StudentPreferredName ?? d.StudentFirstName} {d.StudentLastName}"),
        Institution = new InstitutionRef(d.InstitutionCode, d.InstitutionShortName, d.InstitutionSlug, d.InstitutionSegment),
        ChannelType = d.ChannelType,
        Status = d.Status,
        AttemptCount = d.AttemptCount,
        LastAttemptAt = d.LastAttemptAt,
        LastError = d.LastError,
        ProgramName = d.ProgramName,
        HousingInterest = d.Housing,
        AcknowledgedAt = d.AcknowledgedAt,
        AcknowledgedBy = d.AcknowledgedBy,
        CreatedAt = d.CreatedAt,
    };
}
