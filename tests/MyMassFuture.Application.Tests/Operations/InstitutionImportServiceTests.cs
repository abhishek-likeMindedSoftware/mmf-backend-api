using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MyMassFuture.Application.Services.Reference;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

public sealed class InstitutionImportServiceTests : IDisposable
{
    private const string Header = "Code,Name,Short name,Segment,Region,Address line 1,City,State,Postal code,Latitude,Longitude,Housing available";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Import_adds_a_college_and_changes_only_the_filled_cells_of_an_existing_one()
    {
        await _host.SeedAsync();
        var existing = await _host.Query(db => db.Institutions.Select(i => new { i.Code, i.Name, i.City }).FirstAsync());
        var csv = $"{Header}\n"
            + "NEWC,New College,New,Community college,Metro Boston,10 High St,Boston,MA,2108,42.3601,-71.0589,Yes\n"
            + $"{existing.Code},,,,,,,,,,,No\n";

        var result = await ActAsync(await _host.ErinAsync(), s => ImportAsync(s, csv));

        result.Data!.Created.Should().Be(1);
        result.Data.Updated.Should().Be(1);
        result.Data.Skipped.Should().BeEmpty();
        var added = await _host.Query(db => db.Institutions.SingleAsync(i => i.Code == "NEWC"));
        (added.Slug, added.Segment, added.Region, added.PostalCode, added.HousingAvailable)
            .Should().Be(("new", InstitutionSegment.CommunityCollege, Region.MetroBoston, "02108", true));
        var changed = await _host.Query(db => db.Institutions.SingleAsync(i => i.Code == existing.Code));
        (changed.Name, changed.City, changed.HousingAvailable).Should().Be((existing.Name, existing.City, false));
    }

    [Fact]
    public async Task Import_reports_rows_with_a_wrong_value_and_a_repeated_code()
    {
        await _host.SeedAsync();
        var csv = $"{Header}\n"
            + "BADS,Bad State,Bad,UMass,Western,1 Main St,Amherst,ZZ,01002,42.1,-72.1,No\n"
            + "NOSEG,No Segment,No,,Western,1 Main St,Amherst,MA,01002,42.1,-72.1,No\n"
            + "REPT,Repeat,Rep,UMass,Western,1 Main St,Amherst,MA,01002,42.1,-72.1,No\n"
            + "REPT,Repeat Again,Rep2,UMass,Western,1 Main St,Amherst,MA,01002,42.1,-72.1,No\n";

        var result = await ActAsync(await _host.ErinAsync(), s => ImportAsync(s, csv));

        result.Data!.Created.Should().Be(1);
        result.Data.Skipped.Select(r => r.Name).Should().Equal("Row 2", "Row 3", "Row 5");
    }

    [Fact]
    public async Task Import_and_template_are_for_administrators_only()
    {
        await _host.SeedAsync();

        (await ActAsync(await _host.LuisAsync(), s => ImportAsync(s, $"{Header}\n"))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await ActAsync(await _host.LuisAsync(), s => Task.FromResult(s.GetTemplate()))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await ActAsync(await _host.ErinAsync(), s => Task.FromResult(s.GetTemplate()))).Success.Should().BeTrue();
    }

    private static async Task<Core.Models.ServiceResult<SpreadsheetImportResultDto>> ImportAsync(InstitutionImportService service, string csv)
    {
        var bytes = Encoding.UTF8.GetBytes(csv);
        using var stream = new MemoryStream(bytes);
        return await service.ImportAsync("colleges.csv", bytes.Length, stream, default);
    }

    private async Task<T> ActAsync<T>(FakeCurrentUser user, Func<InstitutionImportService, Task<T>> act)
    {
        _host.Db.CurrentUser = user;
        await using var context = _host.Db.NewContext();
        var service = new InstitutionImportService(
            new ReferenceDataRepository(context), new EfGridQueryExecutor(), new UnitOfWork(context), user, _host.Db.AuditContext,
            NullLogger<InstitutionImportService>.Instance);
        return await act(service);
    }
}
