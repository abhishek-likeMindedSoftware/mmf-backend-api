using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Students;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Students;

namespace MyMassFuture.Application.Services.Students;

/// <inheritdoc cref="IStudentGridService"/>
public sealed class StudentGridService : IStudentGridService
{
    public const string GridName = "students";

    /// <summary>
    /// The Students grid. <c>q</c> searches first, last and preferred name, the SASID (full or last 4), email and
    /// claim number. Opens sorted by last name and first name (index IX_Students_LastName_FirstName_DateOfBirth).
    /// </summary>
    public static readonly GridDefinition<StudentGridSource, StudentRowDto> Grid =
        new GridDefinition<StudentGridSource, StudentRowDto>(GridName, s => s.Id, ToRow)
            .Field("lastName", "Last name", s => s.LastName)
            .Field("firstName", "First name", s => s.FirstName)
            .Field("preferredName", "Preferred name", s => s.PreferredName)
            .Field("sasidLast4", "SASID (last 4)", s => s.SasidLast4)
            .Field("email", "Email", s => s.Email)
            .Field("mobilePhone", "Phone", s => s.MobilePhone)
            .Field("highSchool", "High school", s => s.HighSchool)
            .Field("district", "District", s => s.District)
            .Field("classYear", "Class year", s => s.ClassYear)
            .Field("linkStatus", "Link status", s => s.LinkStatus)
            .Field("offerCount", "Offers", s => s.OfferCount)
            .Field("claim.claimNumber", "Claim number", s => s.ClaimNumber)
            .Field("claim.status", "Claim status", s => s.ClaimStatus)
            .Field("lastActivityAt", "Last activity", s => s.LastActivityAt)
            .Search(s => s.FirstName, s => s.LastName, s => s.PreferredName, s => s.Sasid, s => s.Email, s => s.ClaimNumber)
            .SortBy("lastName")
            .SortBy("firstName");

    private readonly IStudentRepository _students;
    private readonly IGridService _grid;
    private readonly ICurrentUser _currentUser;

    public StudentGridService(IStudentRepository students, IGridService grid, ICurrentUser currentUser)
    {
        _students = students;
        _grid = grid;
        _currentUser = currentUser;
    }

    public Task<ServiceResult<GridResult<StudentRowDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken) =>
        IsStaff() ? _grid.PageAsync(Grid, _students.GridRows(), query, cancellationToken) : Task.FromResult(ServiceResult<GridResult<StudentRowDto>>.Forbidden());

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken) =>
        IsStaff() ? _grid.ValuesAsync(Grid, _students.GridRows(), query, cancellationToken) : Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.Forbidden());

    public Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken) =>
        IsStaff() ? _grid.ExportAsync(Grid, _students.GridRows(), query, cancellationToken) : Task.FromResult(ServiceResult<GridFile>.Forbidden());

    private static StudentRowDto ToRow(StudentGridSource s) => new()
    {
        Id = s.Id,
        LastName = s.LastName,
        FirstName = s.FirstName,
        PreferredName = s.PreferredName,
        SasidLast4 = s.SasidLast4,
        Email = s.Email,
        MobilePhone = s.MobilePhone,
        HighSchool = s.HighSchool,
        District = s.District,
        ClassYear = s.ClassYear,
        LinkStatus = s.LinkStatus,
        OfferCount = s.OfferCount,
        Claim = s.ClaimNumber is not null && s.ClaimStatus is { } status ? new StudentClaimDto(s.ClaimNumber, status) : null,
        LastActivityAt = s.LastActivityAt,
    };

    /// <summary>Students are DHE data: institution users never see this grid (the Staff policy says the same).</summary>
    private bool IsStaff() => RoleConstants.StaffRoles.Any(_currentUser.IsInRole);
}
