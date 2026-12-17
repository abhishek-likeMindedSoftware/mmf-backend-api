using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Reference;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Reference;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>The Institution detail page (DHE_CONSOLE_PLAN.md section 8.3 "Institution detail"): DHE staff only, one college's rows only.</summary>
public sealed class InstitutionDetailServiceTests : IDisposable
{
    private const string Salem = "SSU";
    private const string Reason = "Updating the college profile for the new year.";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private Task<Guid> IdOfAsync(string code) => _host.Query(db => db.Institutions.Where(i => i.Code == code).Select(i => i.Id).SingleAsync());

    [Fact]
    public async Task Detail_holds_the_college_its_channel_and_counts_that_match_the_database()
    {
        await _host.SeedAsync();
        var salem = await IdOfAsync(Salem);

        var detail = (await _host.Institutions(await _host.ReadOnlyAsync(), s => s.GetAsync(salem, default))).Data!;

        detail.Institution.Id.Should().Be(salem);
        detail.Institution.Code.Should().Be(Salem);
        if (detail.Channel is not null)
        {
            detail.Channel.InstitutionCode.Should().Be(Salem);
        }

        var expected = await _host.Query(async db => new
        {
            Programs = await db.Programs.CountAsync(p => p.InstitutionId == salem),
            Offers = await db.Offers.CountAsync(o => o.InstitutionId == salem),
            Claims = await db.Claims.CountAsync(c => c.InstitutionId == salem && c.SubmittedAt != null),
            Users = await db.AppUsers.CountAsync(u => u.InstitutionId == salem && u.IsActive),
            CurrentTerm = await db.Terms.Where(t => t.IsCurrent).Select(t => t.Code).FirstOrDefaultAsync(),
        });
        detail.Counts.Programs.Should().Be(expected.Programs).And.BePositive();
        detail.Counts.Offers.Should().Be(expected.Offers);
        detail.Counts.Claims.Should().Be(expected.Claims);
        detail.Counts.Users.Should().Be(expected.Users);
        detail.CurrentTerm?.TermCode.Should().Be(expected.CurrentTerm);
    }

    [Fact]
    public async Task Programs_offers_and_claims_grids_hold_only_the_colleges_rows()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var salem = await IdOfAsync(Salem);
        var counts = await _host.Query(async db => new
        {
            Programs = await db.Programs.CountAsync(p => p.InstitutionId == salem),
            Offers = await db.Offers.CountAsync(o => o.InstitutionId == salem),
            Claims = await db.Claims.CountAsync(c => c.InstitutionId == salem && c.SubmittedAt != null),
            ShortName = await db.Institutions.Where(i => i.Id == salem).Select(i => i.ShortName).SingleAsync(),
        });

        var programs = (await _host.Institutions(luis, s => s.GetProgramsAsync(salem, new GridQuery(), default))).Data!;
        programs.TotalCount.Should().Be(counts.Programs);
        programs.Items.Should().OnlyContain(p => p.InstitutionCode == Salem);

        var offers = (await _host.Institutions(luis, s => s.GetOffersAsync(salem, new GridQuery(), default))).Data!;
        offers.TotalCount.Should().Be(counts.Offers);
        offers.Items.Should().OnlyContain(o => o.Institution.Code == Salem);

        var claims = (await _host.Institutions(luis, s => s.GetClaimsAsync(salem, new GridQuery(), default))).Data!;
        claims.TotalCount.Should().Be(counts.Claims);
        claims.Items.Should().OnlyContain(c => c.Institution == counts.ShortName);

        var values = (await _host.Institutions(luis, s => s.GetProgramValuesAsync(salem, new GridValuesQuery { Field = "institutionCode" }, default))).Data!;
        values.Should().OnlyContain(v => v.Value == Salem);
    }

    [Fact]
    public async Task History_lists_changes_to_the_college_newest_first()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var salem = await IdOfAsync(Salem);
        var college = (await _host.Reference(erin, s => s.GetAsync<InstitutionDto>(salem, default))).Data!;
        college.Overview = "A public university on the North Shore.";
        college.AddressLine1 = "352 Lafayette Street";
        college.State = "MA";
        college.PostalCode = "01970";
        (await _host.Reference(erin, s => s.UpdateAsync(salem, new SaveReferenceRequest<InstitutionDto> { Item = college, Reason = Reason }, default)))
            .Success.Should().BeTrue();

        var history = (await _host.Institutions(erin, s => s.GetHistoryAsync(salem, 0, default))).Data!;

        history.Page.Should().Be(1);
        history.PageSize.Should().Be(InstitutionDetailService.HistoryPageSize);
        history.Items.Should().BeInDescendingOrder(a => a.OccurredAt);
        history.Items.Should().Contain(a => a.EntityName == nameof(Institution) && a.EntityId == salem && a.Reason == Reason);
    }

    [Fact]
    public async Task College_users_and_unknown_colleges_get_not_found()
    {
        await _host.SeedAsync();
        var dana = await _host.InstitutionUserAsync();
        var luis = await _host.LuisAsync();
        var salem = await IdOfAsync(Salem);

        // Dana works at Salem State, and still has no Institution detail: it is a DHE staff page.
        (await _host.Institutions(dana, s => s.GetAsync(salem, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Institutions(dana, s => s.GetProgramsAsync(salem, new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Institutions(dana, s => s.GetOffersAsync(salem, new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Institutions(dana, s => s.GetClaimsAsync(salem, new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Institutions(dana, s => s.GetHistoryAsync(salem, 1, default))).Kind.Should().Be(ServiceResultKind.NotFound);

        var unknown = Guid.NewGuid();
        (await _host.Institutions(luis, s => s.GetAsync(unknown, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Institutions(luis, s => s.GetProgramsAsync(unknown, new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Institutions(luis, s => s.GetOfferValuesAsync(unknown, new GridValuesQuery { Field = "status" }, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Institutions(luis, s => s.ExportClaimsAsync(unknown, new GridExportQuery(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }
}
