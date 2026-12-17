using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Application.Services.Offers;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.OfferFiles;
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

    [Fact]
    public async Task Add_offer_creates_the_offer_in_the_published_file_notifies_the_student_and_audits_the_reason()
    {
        await _host.SeedAsync();
        var (request, studentId) = await NewOfferRequestAsync();

        var result = await _host.ConsoleOffers(await _host.ErinAsync(), s => s.CreateAsync(request, default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Status.Should().Be(OfferStatus.Available);
        result.Data.Costs.TotalCost.Should().Be(10_000 + 2_000 + 5_000);
        result.Data.Costs.TotalGrants.Should().Be(3_000);
        result.Data.Costs.EstimatedNetCost.Should().Be(14_000);
        result.Data.Aid.Should().ContainSingle(a => a.Name == "Federal Pell Grant" && a.Amount == 3_000);
        var offer = await _host.Query(db => db.Offers.Include(o => o.OfferFile).SingleAsync(o => o.Id == result.Data.Id));
        offer.StudentId.Should().Be(studentId);
        offer.OfferFile.IsCurrent.Should().BeTrue();
        offer.OfferFileRecordId.Should().BeNull();
        (await _host.Query(db => db.Notifications.CountAsync(n => n.StudentId == studentId && n.LinkUrl == ConsoleOfferService.PortalOffersRoute && n.Title == "You have a new offer")))
            .Should().Be(1);
        (await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == ConsoleOfferService.AuditCreate && a.EntityId == offer.Id))).Reason.Should().Be(Reason);
    }

    [Fact]
    public async Task Add_offer_refuses_a_second_live_offer_a_bad_row_analysts_colleges_and_unknown_students()
    {
        await _host.SeedAsync();
        var (request, _) = await NewOfferRequestAsync();
        var erin = await _host.ErinAsync();

        (await _host.ConsoleOffers(await _host.LuisAsync(), s => s.CreateAsync(request, default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.ConsoleOffers(await _host.InstitutionUserAsync(), s => s.CreateAsync(request, default))).Kind.Should().Be(ServiceResultKind.NotFound);

        request.Reason = "short";
        (await _host.ConsoleOffers(erin, s => s.CreateAsync(request, default))).ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        request.Reason = Reason;

        request.OfferType = OfferType.AdditionalStepRequired;
        request.AdditionalStepNote = null;
        var noNote = await _host.ConsoleOffers(erin, s => s.CreateAsync(request, default));
        noNote.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        noNote.Message.Should().Contain(OfferFileValidator.NoteMissing);
        request.OfferType = OfferType.DirectAdmission;

        request.InstitutionCode = "NOPE";
        (await _host.ConsoleOffers(erin, s => s.CreateAsync(request, default))).Message.Should().Contain(OfferFileValidator.UnknownInstitution);

        request.StudentId = Guid.NewGuid();
        (await _host.ConsoleOffers(erin, s => s.CreateAsync(request, default))).Kind.Should().Be(ServiceResultKind.NotFound);

        var existing = await _host.Query(db => db.Offers.Where(o => o.Student.Sasid == MayaSasid && o.Status != OfferStatus.Superseded)
            .Select(o => new { o.StudentId, o.Institution.Code, TermCode = o.Term.Code }).FirstAsync());
        var duplicate = (await NewOfferRequestAsync()).Request;
        duplicate.StudentId = existing.StudentId;
        duplicate.InstitutionCode = existing.Code;
        duplicate.TermCode = existing.TermCode;
        (await _host.ConsoleOffers(erin, s => s.CreateAsync(duplicate, default))).ErrorCode.Should().Be(OfferErrorCodes.Exists);
    }

    [Fact]
    public async Task Delete_offer_soft_deletes_it_with_its_cost_and_aid_and_audits_the_reason()
    {
        await _host.SeedAsync();
        var offerId = await AvailableOfferAsync();

        var result = await _host.ConsoleOffers(await _host.ErinAsync(), s => s.DeleteAsync(offerId, new ReasonRequest(Reason), default));

        result.Success.Should().BeTrue(result.Message);
        (await _host.Query(db => db.Offers.AnyAsync(o => o.Id == offerId))).Should().BeFalse();
        (await _host.Query(db => db.Offers.IgnoreQueryFilters().SingleAsync(o => o.Id == offerId))).IsDeleted.Should().BeTrue();
        (await _host.Query(db => db.OfferCosts.IgnoreQueryFilters().Where(c => c.OfferId == offerId).Select(c => c.IsDeleted).SingleAsync())).Should().BeTrue();
        (await _host.Query(db => db.AidItems.IgnoreQueryFilters().Where(a => a.OfferId == offerId).AllAsync(a => a.IsDeleted))).Should().BeTrue();
        (await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == ConsoleOfferService.AuditDelete && a.EntityId == offerId))).Reason.Should().Be(Reason);
        (await _host.ConsoleOffers(await _host.ErinAsync(), s => s.GetAsync(offerId, default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task Delete_offer_refuses_a_claimed_offer_analysts_a_short_reason_colleges_and_unknown_offers()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var claimed = await _host.Query(db => db.Offers.Where(o => o.Status == OfferStatus.Claimed).Select(o => o.Id).FirstAsync());
        var available = await AvailableOfferAsync();
        var erin = await _host.ErinAsync();

        (await _host.ConsoleOffers(erin, s => s.DeleteAsync(claimed, new ReasonRequest(Reason), default))).ErrorCode.Should().Be(OfferErrorCodes.Claimed);
        (await _host.ConsoleOffers(await _host.LuisAsync(), s => s.DeleteAsync(available, new ReasonRequest(Reason), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.ConsoleOffers(erin, s => s.DeleteAsync(available, new ReasonRequest("short"), default))).ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        (await _host.ConsoleOffers(await _host.InstitutionUserAsync(), s => s.DeleteAsync(available, new ReasonRequest(Reason), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.ConsoleOffers(erin, s => s.DeleteAsync(Guid.NewGuid(), new ReasonRequest(Reason), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Query(db => db.Offers.CountAsync(o => o.Id == claimed || o.Id == available))).Should().Be(2);
    }

    /// <summary>A valid request for a student and a participating college that have no live offer for the term yet.</summary>
    private async Task<(CreateOfferRequest Request, Guid StudentId)> NewOfferRequestAsync()
    {
        var taken = (await _host.Query(db => db.Offers.Where(o => o.Status != OfferStatus.Superseded).Select(o => new { o.StudentId, o.InstitutionId }).ToListAsync()))
            .Select(o => (o.StudentId, o.InstitutionId)).ToHashSet();
        var institutions = await _host.Query(db => db.Institutions.Where(i => i.IsActive && i.IsParticipating).Select(i => new { i.Id, i.Code }).ToListAsync());
        var students = await _host.Query(db => db.Students.Where(s => s.IsActive).Select(s => s.Id).ToListAsync());
        var pair = students.SelectMany(s => institutions.Select(i => (StudentId: s, Institution: i))).First(p => !taken.Contains((p.StudentId, p.Institution.Id)));
        var term = await _host.Query(db => db.OfferFiles.Where(f => f.IsCurrent).Select(f => f.Term.Code).FirstAsync());
        return (new CreateOfferRequest
        {
            StudentId = pair.StudentId,
            InstitutionCode = pair.Institution.Code,
            TermCode = term,
            OfferType = OfferType.DirectAdmission,
            Tuition = 10_000,
            MandatoryFees = 2_000,
            BooksAndSupplies = 5_000,
            Pell = 3_000,
            Reason = Reason,
        }, pair.StudentId);
    }

    /// <summary>One of Maya's Available offers with no claim.</summary>
    private Task<Guid> AvailableOfferAsync() =>
        _host.Query(db => db.Offers
            .Where(o => o.Student.Sasid == MayaSasid && o.Status == OfferStatus.Available && !db.Set<Claim>().Any(c => c.OfferId == o.Id))
            .OrderBy(o => o.IssuedAt)
            .Select(o => o.Id)
            .FirstAsync());
}
