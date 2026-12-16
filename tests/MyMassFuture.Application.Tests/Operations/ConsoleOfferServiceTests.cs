using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Offers;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>The console Offers pages and Withdraw offer (DHE_CONSOLE_PLAN.md section 8.3) over the seeded offers.</summary>
public sealed class ConsoleOfferServiceTests : IDisposable
{
    private const string MayaSasid = "1012345678";
    private const string Reason = "The college closed this program for the fall term.";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Staff_page_every_offer_and_read_only_users_too()
    {
        await _host.SeedAsync();
        var total = await _host.Query(db => db.Offers.CountAsync());

        var page = await _host.ConsoleOffers(await _host.ReadOnlyAsync(), s => s.GetPageAsync(new GridQuery(), default));

        page.Success.Should().BeTrue(page.Message);
        page.Data!.TotalCount.Should().Be(total).And.BeGreaterThan(0);
        var maya = await _host.ConsoleOffers(await _host.LuisAsync(), s => s.GetPageAsync(new GridQuery { Q = MayaSasid }, default));
        maya.Data!.TotalCount.Should().Be(5);
    }

    [Fact]
    public async Task The_detail_has_the_cost_lines_aid_and_withdraw_for_Program_Administrators_only()
    {
        await _host.SeedAsync();
        var offerId = await AvailableOfferAsync();

        var asErin = (await _host.ConsoleOffers(await _host.ErinAsync(), s => s.GetAsync(offerId, default))).Data!;
        var asLuis = (await _host.ConsoleOffers(await _host.LuisAsync(), s => s.GetAsync(offerId, default))).Data!;

        asErin.Id.Should().Be(offerId);
        asErin.Costs.TotalCost.Should().BeGreaterThan(0);
        asErin.Costs.EstimatedNetCost.Should().Be(asErin.EstimatedNetCost);
        asErin.ClaimNumber.Should().BeNull();
        asErin.Actions.Should().ContainSingle(a => a.Action == ConsoleOfferService.ActionWithdraw && a.Allowed);
        asLuis.Actions.Should().ContainSingle(a => a.Action == ConsoleOfferService.ActionWithdraw && !a.Allowed && a.Reason != null);
    }

    [Fact]
    public async Task Withdraw_hides_the_offer_tells_the_student_and_audits_the_reason()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var offerId = await AvailableOfferAsync();

        var result = await _host.ConsoleOffers(erin, s => s.WithdrawAsync(offerId, new ReasonRequest(Reason), default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Status.Should().Be(OfferStatus.Withdrawn);
        result.Data.Actions.Should().OnlyContain(a => !a.Allowed);
        var offer = await _host.Query(db => db.Offers.SingleAsync(o => o.Id == offerId));
        offer.Status.Should().Be(OfferStatus.Withdrawn);
        (await _host.Query(db => db.Notifications.CountAsync(n => n.StudentId == offer.StudentId && n.LinkUrl == ConsoleOfferService.PortalOffersRoute)))
            .Should().Be(1);
        var audit = await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == ConsoleOfferService.AuditWithdraw && a.EntityId == offerId));
        audit.Reason.Should().Be(Reason);

        (await _host.ConsoleOffers(erin, s => s.WithdrawAsync(offerId, new ReasonRequest(Reason), default)))
            .ErrorCode.Should().Be(OfferErrorCodes.NotWithdrawable);
    }

    [Fact]
    public async Task A_claimed_offer_cannot_be_withdrawn()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var claimed = await _host.Query(db => db.Offers.Where(o => o.Status == OfferStatus.Claimed).Select(o => o.Id).FirstAsync());

        var result = await _host.ConsoleOffers(await _host.ErinAsync(), s => s.WithdrawAsync(claimed, new ReasonRequest(Reason), default));

        result.ErrorCode.Should().Be(OfferErrorCodes.Claimed);
        (await _host.Query(db => db.Offers.Where(o => o.Id == claimed).Select(o => o.Status).SingleAsync())).Should().Be(OfferStatus.Claimed);
    }

    [Fact]
    public async Task Withdraw_refuses_analysts_a_short_reason_colleges_and_unknown_offers()
    {
        await _host.SeedAsync();
        var offerId = await AvailableOfferAsync();
        var college = await _host.InstitutionUserAsync();

        (await _host.ConsoleOffers(await _host.LuisAsync(), s => s.WithdrawAsync(offerId, new ReasonRequest(Reason), default)))
            .Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.ConsoleOffers(await _host.ErinAsync(), s => s.WithdrawAsync(offerId, new ReasonRequest("short"), default)))
            .ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        (await _host.ConsoleOffers(college, s => s.WithdrawAsync(offerId, new ReasonRequest(Reason), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.ConsoleOffers(college, s => s.GetAsync(offerId, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.ConsoleOffers(college, s => s.GetPageAsync(new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.ConsoleOffers(await _host.ErinAsync(), s => s.GetAsync(Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Query(db => db.Offers.Where(o => o.Id == offerId).Select(o => o.Status).SingleAsync())).Should().Be(OfferStatus.Available);
    }

    /// <summary>One of Maya's Available offers with no claim.</summary>
    private Task<Guid> AvailableOfferAsync() =>
        _host.Query(db => db.Offers
            .Where(o => o.Student.Sasid == MayaSasid && o.Status == OfferStatus.Available && !db.Set<Claim>().Any(c => c.OfferId == o.Id))
            .OrderBy(o => o.IssuedAt)
            .Select(o => o.Id)
            .FirstAsync());
}
