using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Reports;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Reports;

namespace MyMassFuture.Application.Services.Reports.Builder;

/// <inheritdoc cref="ISavedReportService"/>
/// <remarks>Changes are audited field by field by the DbContext, like every entity change.</remarks>
public sealed class SavedReportService : ISavedReportService
{
    public const int NameMaxLength = 150;

    private const string NotFoundMessage = "We could not find that saved report.";
    private const string RoleSeparator = ",";

    private readonly ISavedReportRepository _reports;
    private readonly ReportDatasetCatalog _catalog;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;

    public SavedReportService(ISavedReportRepository reports, ReportDatasetCatalog catalog, IUnitOfWork unitOfWork, ICurrentUser currentUser)
    {
        _reports = reports;
        _catalog = catalog;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
    }

    public async Task<ServiceResult<IReadOnlyList<SavedReportDto>>> ListAsync(CancellationToken cancellationToken)
    {
        if (Caller() is not { } userId) return ServiceResult<IReadOnlyList<SavedReportDto>>.Forbidden();
        var views = await _reports.ListVisibleAsync(userId, _currentUser.Roles, cancellationToken);
        return ServiceResult<IReadOnlyList<SavedReportDto>>.Ok(views.Where(Usable).Select(v => ToDto(v, userId)).ToList());
    }

    public async Task<ServiceResult<SavedReportDto>> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        if (Caller() is not { } userId) return ServiceResult<SavedReportDto>.Forbidden();
        var view = await _reports.GetVisibleAsync(id, userId, _currentUser.Roles, cancellationToken);
        return view is not null && Usable(view) ? ServiceResult<SavedReportDto>.Ok(ToDto(view, userId)) : ServiceResult<SavedReportDto>.NotFound(NotFoundMessage);
    }

    public async Task<ServiceResult<SavedReportDto>> CreateAsync(SaveReportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Caller() is not { } userId) return ServiceResult<SavedReportDto>.Forbidden();
        var checkedRequest = Check(request);
        if (!checkedRequest.Success || checkedRequest.Data is not { } valid) return ServiceResult<SavedReportDto>.FailedFrom(checkedRequest);

        var report = new SavedReport { OwnerId = userId };
        Apply(report, valid);
        _reports.Add(report);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetAsync(report.Id, cancellationToken);
    }

    public async Task<ServiceResult<SavedReportDto>> UpdateAsync(Guid id, SaveReportRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owned = await OwnedAsync(id, cancellationToken);
        if (!owned.Success || owned.Data is not { } report) return ServiceResult<SavedReportDto>.FailedFrom(owned);
        var checkedRequest = Check(request);
        if (!checkedRequest.Success || checkedRequest.Data is not { } valid) return ServiceResult<SavedReportDto>.FailedFrom(checkedRequest);

        Apply(report, valid);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetAsync(report.Id, cancellationToken);
    }

    public async Task<ServiceResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var owned = await OwnedAsync(id, cancellationToken);
        if (!owned.Success || owned.Data is not { } report) return owned;

        _reports.Remove(report);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult.Ok("The saved report was deleted.");
    }

    // ---------- rules ----------

    private sealed record ValidRequest(string Name, string Dataset, ReportBuilderQuery Definition, IReadOnlyList<string> Roles);

    /// <summary>A console user's account id; null for anyone else (students, college users without a college).</summary>
    private Guid? Caller()
    {
        var console = ConsoleCaller.IsStaff(_currentUser) || ConsoleCaller.InstitutionScope(_currentUser) is { } college && college != Guid.Empty;
        return console ? _currentUser.UserId : null;
    }

    /// <summary>Listed only when the caller may use its dataset (a college user never sees a Students report shared with staff).</summary>
    private bool Usable(SavedReportView view) => _catalog.FindFor(view.Dataset, _currentUser) is not null;

    /// <summary>The report to change: 404 when the caller cannot see it, 403 when they see it but do not own it.</summary>
    private async Task<ServiceResult<SavedReport>> OwnedAsync(Guid id, CancellationToken cancellationToken)
    {
        if (Caller() is not { } userId) return ServiceResult<SavedReport>.Forbidden();
        var view = await _reports.GetVisibleAsync(id, userId, _currentUser.Roles, cancellationToken);
        if (view is null || !Usable(view)) return ServiceResult<SavedReport>.NotFound(NotFoundMessage);
        if (view.OwnerId != userId) return ServiceResult<SavedReport>.Forbidden("Only the person who saved this report can change or delete it.");
        return await _reports.FindAsync(id, cancellationToken) is { } report ? ServiceResult<SavedReport>.Ok(report) : ServiceResult<SavedReport>.NotFound(NotFoundMessage);
    }

    private ServiceResult<ValidRequest> Check(SaveReportRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length == 0) errors["name"] = ["Enter a name."];
        else if (name.Length > NameMaxLength) errors["name"] = [$"Use at most {NameMaxLength} characters."];

        var roles = (request.SharedWithRoles ?? []).Select(r => r?.Trim() ?? string.Empty).Where(r => r.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (roles.Any(r => !RoleConstants.ConsoleRoles.Contains(r)))
        {
            errors["sharedWithRoles"] = ["Share only with console roles."];
        }
        else if (roles.Count > 0 && !ConsoleCaller.IsStaff(_currentUser))
        {
            errors["sharedWithRoles"] = ["Only DHE staff can share saved reports."];
        }

        var definition = ReportDefinitions.Normalize(request.Definition);
        var dataset = _catalog.FindFor(definition.Dataset, _currentUser);
        if (dataset is null) errors["definition.dataset"] = ["Choose a dataset you can use."];
        if (errors.Count > 0) return ServiceResult<ValidRequest>.ValidationFailed(errors);

        if (dataset!.Check(definition) is { } problem) return ServiceResult<ValidRequest>.FailedFrom(problem);
        definition.Dataset = dataset.Name;
        return ServiceResult<ValidRequest>.Ok(new ValidRequest(name, dataset.Name, definition, roles));
    }

    private static void Apply(SavedReport report, ValidRequest request)
    {
        report.Name = request.Name;
        report.Dataset = request.Dataset;
        report.DefinitionJson = ReportDefinitions.ToJson(request.Definition);
        report.SharedWithRoles = string.Join(RoleSeparator, request.Roles);
    }

    private static SavedReportDto ToDto(SavedReportView view, Guid userId) => new(
        view.Id,
        view.Name,
        view.Dataset,
        ReportDefinitions.FromJson(view.DefinitionJson),
        new UserRef(view.OwnerId, view.OwnerName),
        view.SharedWithRoles.Split(RoleSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        view.OwnerId == userId,
        view.UpdatedAt);
}
