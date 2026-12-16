using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Audit;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Application.Services.Audit;

/// <inheritdoc cref="IAuditService"/>
public sealed class AuditService : IAuditService
{
    public const string GridName = "audit";

    /// <summary>The text columns that hold up to 1,000 characters: filtered and exported, never sorted or grouped.</summary>
    private const GridFieldUse LongText = GridFieldUse.Filter | GridFieldUse.Export;

    /// <summary>
    /// The Audit Log grid. Filters cover the plan's <c>user</c> (<c>actorId</c> or <c>actorUserId</c>), <c>action</c>, <c>entityName</c>,
    /// <c>entityId</c> and <c>from</c>/<c>to</c> (<c>occurredAt</c> range). <c>q</c> searches who, the action, the entity and field names
    /// and the correlation id; old and new values are found with a column filter. Newest first (index IX_AuditLogs_OccurredAt).
    /// </summary>
    public static readonly GridDefinition<AuditGridSource, AuditEntryDto> Grid =
        new GridDefinition<AuditGridSource, AuditEntryDto>(GridName, a => a.Id, ToRow)
            .Field("occurredAt", "When", a => a.OccurredAt)
            .Field("actorType", "Actor type", a => a.ActorType)
            .Field("actorId", "Who", a => a.ActorId)
            .Field("actorUserId", "User id", a => a.ActorUserId, GridFieldUse.Filter)
            .Field("action", "Action", a => a.Action)
            .Field("entityName", "Entity", a => a.EntityName)
            .Field("entityId", "Entity id", a => a.EntityId, GridFieldUse.Filter | GridFieldUse.Export)
            .Field("fieldName", "Field", a => a.FieldName)
            .Field("oldValue", "Old value", a => a.OldValue, LongText)
            .Field("newValue", "New value", a => a.NewValue, LongText)
            .Field("reason", "Reason", a => a.Reason, LongText)
            .Field("correlationId", "Correlation id", a => a.CorrelationId, GridFieldUse.Filter | GridFieldUse.Export)
            .Search(a => a.ActorId, a => a.Action, a => a.EntityName, a => a.FieldName, a => a.CorrelationId)
            .SortBy("occurredAt", descending: true);

    private readonly IAuditRepository _audit;
    private readonly IGridService _grid;
    private readonly ICurrentUser _currentUser;

    public AuditService(IAuditRepository audit, IGridService grid, ICurrentUser currentUser)
    {
        _audit = audit;
        _grid = grid;
        _currentUser = currentUser;
    }

    public Task<ServiceResult<GridResult<AuditEntryDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken) =>
        CanRead()
            ? _grid.PageAsync(Grid, _audit.GridRows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridResult<AuditEntryDto>>.Forbidden());

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken) =>
        CanRead()
            ? _grid.ValuesAsync(Grid, _audit.GridRows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.Forbidden());

    public Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken) =>
        CanRead()
            ? _grid.ExportAsync(Grid, _audit.GridRows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridFile>.Forbidden());

    private static AuditEntryDto ToRow(AuditGridSource a) =>
        new(a.Id, a.OccurredAt, a.ActorType, a.ActorId, a.Action, a.EntityName, a.EntityId, a.FieldName, a.OldValue, a.NewValue, a.Reason, a.CorrelationId);

    /// <summary>The roles holding <c>audit.view</c> (the AuditReader policy says the same).</summary>
    private bool CanRead() => RoleConstants.AuditReaderRoles.Any(_currentUser.IsInRole);
}
