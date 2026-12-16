using System.Linq.Expressions;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Application.Services.Reference;

/// <inheritdoc cref="IReferenceDataService"/>
public sealed class ReferenceDataService : IReferenceDataService
{
    private const string ReasonMessage = "Enter a reason of at least 10 characters.";

    /// <summary>Every set, by the DTO type its endpoints use.</summary>
    private static readonly IReadOnlyDictionary<Type, object> Sets = new Dictionary<Type, object>
    {
        [typeof(InstitutionDto)] = new InstitutionSet(),
        [typeof(ProgramRefDto)] = new ProgramSet(),
        [typeof(TermDetailDto)] = new TermSet(),
        [typeof(HighSchoolDto)] = new HighSchoolSet(),
        [typeof(InterestAreaDto)] = new InterestAreaSet(),
        [typeof(LookupCategoryDto)] = new LookupCategorySet(),
        [typeof(LookupValueDto)] = new LookupValueSet(),
        [typeof(ChannelDto)] = new ChannelSet(),
        [typeof(FieldPolicyDto)] = new FieldPolicySet(),
        [typeof(IdentityQuestionRuleDto)] = new IdentityQuestionSet(),
        [typeof(TaskTemplateDto)] = new TaskTemplateSet(),
    };

    private readonly IReferenceDataRepository _data;
    private readonly IGridQueryExecutor _query;
    private readonly IGridService _grid;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;

    public ReferenceDataService(
        IReferenceDataRepository data,
        IGridQueryExecutor query,
        IGridService grid,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext auditContext)
    {
        _data = data;
        _query = query;
        _grid = grid;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
    }

    public Task<ServiceResult<GridResult<TDto>>> GetPageAsync<TDto>(GridQuery query, CancellationToken cancellationToken)
        where TDto : class
    {
        var set = SetFor<TDto>();
        return CanRead(set)
            ? _grid.PageAsync(set.Grid, set.Rows(_data), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridResult<TDto>>.Forbidden());
    }

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync<TDto>(GridValuesQuery query, CancellationToken cancellationToken)
        where TDto : class
    {
        var set = SetFor<TDto>();
        return CanRead(set)
            ? _grid.ValuesAsync(set.Grid, set.Rows(_data), query, cancellationToken)
            : Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.Forbidden());
    }

    public Task<ServiceResult<GridFile>> ExportAsync<TDto>(GridExportQuery query, CancellationToken cancellationToken)
        where TDto : class
    {
        var set = SetFor<TDto>();
        return CanRead(set)
            ? _grid.ExportAsync(set.Grid, set.Rows(_data), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridFile>.Forbidden());
    }

    public async Task<ServiceResult<TDto>> GetAsync<TDto>(Guid id, CancellationToken cancellationToken)
        where TDto : class
    {
        var set = SetFor<TDto>();
        return CanRead(set) ? await ReadAsync(set, id, cancellationToken) : ServiceResult<TDto>.Forbidden();
    }

    public Task<ServiceResult<TDto>> CreateAsync<TDto>(SaveReferenceRequest<TDto> request, CancellationToken cancellationToken)
        where TDto : class =>
        SaveAsync(null, request, cancellationToken);

    public Task<ServiceResult<TDto>> UpdateAsync<TDto>(Guid id, SaveReferenceRequest<TDto> request, CancellationToken cancellationToken)
        where TDto : class =>
        SaveAsync(id, request, cancellationToken);

    private async Task<ServiceResult<TDto>> SaveAsync<TDto>(Guid? id, SaveReferenceRequest<TDto> request, CancellationToken cancellationToken)
        where TDto : class
    {
        ArgumentNullException.ThrowIfNull(request);
        var set = SetFor<TDto>();
        if (!ConsoleCaller.IsAdministrator(_currentUser))
        {
            return ServiceResult<TDto>.Forbidden();
        }

        if (!ReasonRules.IsValid(request.Reason))
        {
            return ServiceResult<TDto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        }

        if (request.Item is null)
        {
            return ServiceResult<TDto>.ValidationFailed(new Dictionary<string, string[]> { ["item"] = ["Send the item to save."] });
        }

        var reason = request.Reason.Trim();
        var context = new ReferenceSaveContext(_data, _query, async ct =>
        {
            _auditContext.Reason = reason;
            await _unitOfWork.SaveChangesAsync(ct);
        });

        // A set may save a first step itself (making a term current clears the old one), so the whole save is one transaction.
        ServiceResult<Guid> saved = ServiceResult<Guid>.NotFound();
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            saved = await set.SaveAsync(id, request.Item, context, ct);
            if (saved.Success)
            {
                await context.SaveAsync(ct);
            }
        }, cancellationToken);

        return saved.Success ? await ReadAsync(set, saved.Data, cancellationToken) : ServiceResult<TDto>.FailedFrom(saved);
    }

    private async Task<ServiceResult<TDto>> ReadAsync<TDto>(IReferenceSet<TDto> set, Guid id, CancellationToken cancellationToken)
        where TDto : class
    {
        var rows = await _query.ToListAsync(set.Rows(_data).Where(KeyIs(set, id)).Take(1), cancellationToken);
        return rows.Count == 0 ? ServiceResult<TDto>.NotFound() : ServiceResult<TDto>.Ok(rows[0]);
    }

    /// <summary>The grid's key expression compared with <paramref name="id"/>, so the filter runs in SQL.</summary>
    private static Expression<Func<TDto, bool>> KeyIs<TDto>(IReferenceSet<TDto> set, Guid id)
        where TDto : class
    {
        var key = set.Grid.Key;
        var body = Expression.Equal(key.Body, Expression.Constant(id));
        return Expression.Lambda<Func<TDto, bool>>(body, key.Parameters);
    }

    private bool CanRead<TDto>(IReferenceSet<TDto> set)
        where TDto : class =>
        set.AdministratorsOnly ? ConsoleCaller.IsAdministrator(_currentUser) : ConsoleCaller.IsStaff(_currentUser);

    private static IReferenceSet<TDto> SetFor<TDto>()
        where TDto : class =>
        Sets.TryGetValue(typeof(TDto), out var set)
            ? (IReferenceSet<TDto>)set
            : throw new NotSupportedException($"{typeof(TDto).Name} is not a reference data set.");
}
