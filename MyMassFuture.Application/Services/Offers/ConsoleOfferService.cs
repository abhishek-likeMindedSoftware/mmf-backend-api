using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.OfferFiles;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Offers;

/// <inheritdoc cref="IConsoleOfferService"/>
public sealed class ConsoleOfferService : IConsoleOfferService
{
    public const string AuditWithdraw = "Staff.WithdrawOffer";
    public const string ActionWithdraw = "Withdraw";

    /// <summary>The portal page the withdrawal notice opens.</summary>
    public const string PortalOffersRoute = "/portal/offers";

    private const string ReasonMessage = "Enter a reason of at least 10 characters.";
    private const string NoAdministrator = "Only a Program Administrator can withdraw an offer.";
    private const string ClaimedMessage = "This offer has a claim. Withdraw the claim first.";
    private const string NotWithdrawableMessage = "Only an available offer can be withdrawn.";

    private readonly IOfferFileRepository _offers;
    private readonly IRecordsRepository _records;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;
    private readonly IGridService _grid;
    private readonly IGridQueryExecutor _query;

    public ConsoleOfferService(
        IOfferFileRepository offers,
        IRecordsRepository records,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IClock clock,
        IGridService grid,
        IGridQueryExecutor query)
    {
        _offers = offers;
        _records = records;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
        _grid = grid;
        _query = query;
    }

    public Task<ServiceResult<GridResult<ConsoleOfferRowDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken) =>
        ConsoleCaller.IsStaff(_currentUser)
            ? _grid.PageAsync(OfferFileGrids.Offers, _offers.OfferGridRows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridResult<ConsoleOfferRowDto>>.NotFound());

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken) =>
        ConsoleCaller.IsStaff(_currentUser)
            ? _grid.ValuesAsync(OfferFileGrids.Offers, _offers.OfferGridRows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.NotFound());

    public Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken) =>
        ConsoleCaller.IsStaff(_currentUser)
            ? _grid.ExportAsync(OfferFileGrids.Offers, _offers.OfferGridRows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridFile>.NotFound());

    public async Task<ServiceResult<ConsoleOfferDetailDto>> GetAsync(Guid id, CancellationToken cancellationToken) =>
        ConsoleCaller.IsStaff(_currentUser) ? await DetailAsync(id, cancellationToken) : ServiceResult<ConsoleOfferDetailDto>.NotFound();

    public async Task<ServiceResult<ConsoleOfferDetailDto>> WithdrawAsync(Guid id, ReasonRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var row = ConsoleCaller.IsStaff(_currentUser) ? await RowAsync(id, cancellationToken) : null;
        if (row is null)
        {
            return ServiceResult<ConsoleOfferDetailDto>.NotFound();
        }

        if (!ConsoleCaller.IsAdministrator(_currentUser))
        {
            return ServiceResult<ConsoleOfferDetailDto>.Forbidden(NoAdministrator);
        }

        var claimNumber = await _offers.GetActiveClaimNumberAsync(id, cancellationToken);
        if (row.Status == OfferStatus.Claimed || claimNumber is not null)
        {
            return ServiceResult<ConsoleOfferDetailDto>.Conflict(OfferErrorCodes.Claimed, ClaimedMessage);
        }

        if (row.Status != OfferStatus.Available)
        {
            return ServiceResult<ConsoleOfferDetailDto>.Conflict(OfferErrorCodes.NotWithdrawable, NotWithdrawableMessage);
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<ConsoleOfferDetailDto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        }

        var offer = (await _offers.FindOfferAsync(id, forUpdate: true, cancellationToken))!;
        offer.Status = OfferStatus.Withdrawn;
        _records.AddNotification(new Notification
        {
            StudentId = offer.StudentId,
            Type = NotificationType.Offer,
            Channel = NotificationChannel.InApp,
            Title = "An offer was withdrawn",
            Body = $"Your offer from {row.InstitutionShortName} was withdrawn. Contact DHE if you have questions.",
            LinkUrl = PortalOffersRoute,
            Status = NotificationStatus.Sent,
            SentAt = _clock.UtcNow,
        });
        _auditContext.Reason = request.Reason.Trim();
        _auditContext.AddAction(AuditWithdraw, nameof(Offer), offer.Id, nameof(Offer.Status), nameof(OfferStatus.Available), nameof(OfferStatus.Withdrawn));
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var detail = await DetailAsync(id, cancellationToken);
        return detail.Success ? ServiceResult<ConsoleOfferDetailDto>.Ok(detail.Data!, "The offer is withdrawn.") : detail;
    }

    private async Task<ConsoleOfferGridSource?> RowAsync(Guid id, CancellationToken cancellationToken) =>
        (await _query.ToListAsync(_offers.OfferGridRows().Where(o => o.Id == id), cancellationToken)).FirstOrDefault();

    private async Task<ServiceResult<ConsoleOfferDetailDto>> DetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await RowAsync(id, cancellationToken);
        var offer = row is null ? null : await _offers.FindOfferAsync(id, forUpdate: false, cancellationToken);
        if (row is null || offer is null)
        {
            return ServiceResult<ConsoleOfferDetailDto>.NotFound();
        }

        var claimNumber = await _offers.GetActiveClaimNumberAsync(id, cancellationToken);
        var basics = OfferFileGrids.ToOffer(row);
        return ServiceResult<ConsoleOfferDetailDto>.Ok(new ConsoleOfferDetailDto
        {
            Id = basics.Id,
            Student = basics.Student,
            Institution = basics.Institution,
            ProgramName = basics.ProgramName,
            Term = basics.Term,
            OfferType = basics.OfferType,
            Status = basics.Status,
            EstimatedNetCost = basics.EstimatedNetCost,
            FileVersion = basics.FileVersion,
            IssuedAt = basics.IssuedAt,
            OfferFileId = row.OfferFileId,
            AdditionalStepNote = offer.AdditionalStepNote,
            Costs = OfferService.CostOf(offer),
            Aid = OfferService.AidOf(offer),
            ClaimNumber = claimNumber,
            Actions = [WithdrawState(row.Status, claimNumber)],
        });
    }

    private ActionStateDto WithdrawState(OfferStatus status, string? claimNumber)
    {
        var administrator = ConsoleCaller.IsAdministrator(_currentUser);
        var reason = !administrator ? NoAdministrator
            : status == OfferStatus.Claimed || claimNumber is not null ? ClaimedMessage
            : status != OfferStatus.Available ? NotWithdrawableMessage
            : null;
        return new ActionStateDto(ActionWithdraw, reason is null, reason);
    }
}
