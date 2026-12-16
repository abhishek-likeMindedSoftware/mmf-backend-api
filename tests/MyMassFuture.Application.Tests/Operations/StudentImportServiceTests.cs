using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Application.Tests.Operations;

public sealed class StudentImportServiceTests : IDisposable
{
    private const string Header = "SASID,First name,Last name,Date of birth,High school code,Graduation year,Address line 1,City,State,Postal code,Email";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Import_adds_a_new_student_and_updates_an_unlinked_one_and_leaves_a_linked_one_alone()
    {
        await _host.SeedAsync();
        var school = await _host.Query(db => db.HighSchools.Select(h => h.DeseOrgCode).FirstAsync());
        var open = await _host.Query(db => db.Students.Where(s => s.UserId == null).Select(s => s.Sasid).FirstAsync());
        var linked = await _host.Query(db => db.Students.Where(s => s.UserId != null).Select(s => s.Sasid).FirstAsync());
        var csv = $"{Header}\n"
            + $"1999999999,Sam,Rivera,2009-05-14,{school},2027,1 Main St,Lowell,ma,1852,Sam.Rivera@Example.org\n"
            + $"{open},,Renamed,,,,,,,,\n"
            + $"{linked},,Changed,,,,,,,,\n";

        var result = await ActAsync(await _host.ErinAsync(), s => ImportAsync(s, csv));

        result.Data!.Created.Should().Be(1);
        result.Data.Updated.Should().Be(1);
        result.Data.Skipped.Should().ContainSingle(r => r.Name == "Row 4" && r.Reason.StartsWith("Already linked", StringComparison.Ordinal));
        var added = await _host.Query(db => db.Students.SingleAsync(s => s.Sasid == "1999999999"));
        (added.Email, added.State, added.PostalCode, added.DateOfBirth).Should().Be(("sam.rivera@example.org", "MA", "01852", new DateOnly(2009, 5, 14)));
        (await _host.Query(db => db.Students.Where(s => s.Sasid == open).Select(s => s.LastName).SingleAsync())).Should().Be("Renamed");
        (await _host.Query(db => db.Students.Where(s => s.Sasid == linked).Select(s => s.LastName).SingleAsync())).Should().NotBe("Changed");
    }

    [Fact]
    public async Task Import_reports_the_rows_that_cannot_be_saved()
    {
        await _host.SeedAsync();
        var school = await _host.Query(db => db.HighSchools.Select(h => h.DeseOrgCode).FirstAsync());
        var csv = $"{Header}\n"
            + $"1999999998,Only,Name,,,,,,,,\n"
            + $"1999999997,Bad,School,2009-05-14,NOPE,2027,1 Main St,Lowell,MA,01852,\n"
            + $"1999999996,Bad,State,2009-05-14,{school},2027,1 Main St,Lowell,ZZ,01852,\n"
            + $"12ab,Bad,Id,2009-05-14,{school},2027,1 Main St,Lowell,MA,01852,\n";

        var result = await ActAsync(await _host.ErinAsync(), s => ImportAsync(s, csv));

        result.Data!.Created.Should().Be(0);
        result.Data.Skipped.Select(r => r.Name).Should().Equal("Row 2", "Row 3", "Row 4", "Row 5");
        result.Data.Skipped[0].Reason.Should().StartWith("A new student needs");
    }

    [Fact]
    public async Task Import_needs_a_sasid_column_and_a_staff_operator()
    {
        await _host.SeedAsync();

        (await ActAsync(await _host.ErinAsync(), s => ImportAsync(s, "Name\nx\n"))).ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        (await ActAsync(await _host.ReadOnlyAsync(), s => ImportAsync(s, $"{Header}\n"))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await ActAsync(await _host.ReadOnlyAsync(), s => Task.FromResult(s.GetTemplate()))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task Template_is_an_empty_workbook_for_staff_operators()
    {
        await _host.SeedAsync();

        var result = await ActAsync(await _host.LuisAsync(), s => Task.FromResult(s.GetTemplate()));

        result.Data!.FileName.Should().EndWith(".xlsx");
        result.Data.Content.Should().NotBeEmpty();
    }

    private static async Task<Core.Models.ServiceResult<SpreadsheetImportResultDto>> ImportAsync(StudentImportService service, string csv)
    {
        var bytes = Encoding.UTF8.GetBytes(csv);
        using var stream = new MemoryStream(bytes);
        return await service.ImportAsync("students.csv", bytes.Length, stream, default);
    }

    private async Task<T> ActAsync<T>(FakeCurrentUser user, Func<StudentImportService, Task<T>> act)
    {
        _host.Db.CurrentUser = user;
        await using var context = _host.Db.NewContext();
        var service = new StudentImportService(
            new InvitationRepository(context), new StudentImportRepository(context), new UnitOfWork(context), user, _host.Db.AuditContext,
            _host.Db.Clock, NullLogger<StudentImportService>.Instance);
        return await act(service);
    }
}
