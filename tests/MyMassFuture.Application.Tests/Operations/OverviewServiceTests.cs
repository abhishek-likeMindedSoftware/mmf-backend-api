using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Overview;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Console;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// The console Overview (DHE_CONSOLE_PLAN.md section 11, C10) over the demo seed plus a few claims: program figures for DHE staff,
/// Salem State's only for Dana, the work queue left out for read-only staff and college users.
/// </summary>
public sealed class OverviewServiceTests : IDisposable
{
    private const string SalemState = "SSU";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    // Claim figures are checked as the change the added claims make, so they hold whatever claims the seed already has.

    [Fact]
    public async Task Staff_see_program_figures_the_funnel_and_the_work_queue()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var before = (await Overview(erin, null)).Data!;
        var otherDelivered = await AddClaimsAsync();
        var expected = await StudentsWithOffersAsync(null);
        var today = _host.Db.Clock.EasternToday;
        var open = await _host.Query(db => db.WorkQueueItems.Where(w => w.Status != WorkItemStatus.Resolved)
            .GroupBy(w => w.Type).Select(g => new { Type = g.Key, Count = g.Count(), Overdue = g.Count(w => w.DueDate < today) }).ToListAsync());

        var overview = (await Overview(erin, null)).Data!;

        overview.Term.Code.Should().Be(await CurrentTermCodeAsync());
        overview.Institution.Should().BeNull();
        overview.Tiles.StudentsWithOffers.Should().Be(expected.All).And.BeGreaterThan(0);
        overview.Tiles.Linked.Should().Be(expected.Linked);
        overview.Tiles.LinkedPercent.Should().Be(OverviewService.Percent(expected.Linked, expected.All));
        (overview.Tiles.ClaimsSubmitted - before.Tiles.ClaimsSubmitted).Should().Be(4);
        (overview.Tiles.Delivered - before.Tiles.Delivered).Should().Be(3);
        (overview.Tiles.Acknowledged - before.Tiles.Acknowledged).Should().Be(1);
        overview.Tiles.OpenWorkItems.Should().Be(open.Sum(o => o.Count)).And.BeGreaterThan(0);

        overview.Funnel.Select(f => f.Stage).Should().Equal(Enum.GetValues<OverviewFunnelStage>());
        Count(overview.Funnel, OverviewFunnelStage.Offers).Should().Be(expected.All);
        Count(overview.Funnel, OverviewFunnelStage.Linked).Should().Be(expected.Linked);
        (Count(overview.Funnel, OverviewFunnelStage.ClaimStarted) - Count(before.Funnel, OverviewFunnelStage.ClaimStarted)).Should().Be(5);
        (Count(overview.Funnel, OverviewFunnelStage.Submitted) - Count(before.Funnel, OverviewFunnelStage.Submitted)).Should().Be(4);

        overview.ClaimsBySegment.Select(s => s.Segment).Should().Equal(Enum.GetValues<InstitutionSegment>());
        (overview.ClaimsBySegment.Sum(s => s.Count) - before.ClaimsBySegment.Sum(s => s.Count)).Should().Be(4);
        (Segment(overview, InstitutionSegment.StateUniversity) - Segment(before, InstitutionSegment.StateUniversity))
            .Should().Be(otherDelivered == InstitutionSegment.StateUniversity ? 4 : 3);

        // 30 Eastern dates ending today; the added submissions land on today (2), yesterday and two days ago.
        overview.ClaimsPerDay.Should().HaveCount(OverviewService.ClaimsPerDayDays);
        overview.ClaimsPerDay[^1].Date.Should().Be(today);
        overview.ClaimsPerDay[0].Date.Should().Be(today.AddDays(1 - OverviewService.ClaimsPerDayDays));
        (overview.ClaimsPerDay[^1].Count - before.ClaimsPerDay[^1].Count).Should().Be(2);
        (overview.ClaimsPerDay[^2].Count - before.ClaimsPerDay[^2].Count).Should().Be(1);
        (overview.ClaimsPerDay[^3].Count - before.ClaimsPerDay[^3].Count).Should().Be(1);

        var actions = overview.ActionsWaiting!;
        actions.Select(a => a.Key).Should().Equal(Enum.GetNames<WorkItemType>());
        foreach (var action in actions)
        {
            var counted = open.SingleOrDefault(o => o.Type.ToString() == action.Key);
            action.Count.Should().Be(counted?.Count ?? 0, action.Key);
            action.Overdue.Should().Be(counted?.Overdue ?? 0, action.Key);
        }

        actions.Single(a => a.Key == nameof(WorkItemType.LockedAccount)).Count.Should().BeGreaterThan(0);
        actions.Single(a => a.Key == nameof(WorkItemType.LockedAccount)).Route
            .Should().Be("/work-queue?filter=status%3Ain%3ANew%7CInProgress&filter=type%3Ain%3ALockedAccount");
    }

    [Fact]
    public async Task Dana_sees_only_Salem_State_and_her_own_actions()
    {
        await _host.SeedAsync();
        var dana = await DanaAsync();
        var before = (await Overview(dana, null)).Data!;
        await AddClaimsAsync();
        var expected = await StudentsWithOffersAsync(SalemState);
        var documents = await _host.Query(db => db.DocumentRequests
            .CountAsync(r => r.Institution!.Code == SalemState && r.Status == DocumentRequestStatus.Uploaded));
        var delivered = await _host.Query(db => db.Deliveries
            .CountAsync(d => d.Institution.Code == SalemState && d.Status == DeliveryStatus.Delivered));

        var overview = (await Overview(dana, null)).Data!;

        overview.Institution!.Code.Should().Be(SalemState);
        overview.Tiles.StudentsWithOffers.Should().Be(expected.All).And.BeGreaterThan(0);
        overview.Tiles.Linked.Should().Be(expected.Linked);
        (overview.Tiles.ClaimsSubmitted - before.Tiles.ClaimsSubmitted).Should().Be(3);
        (overview.Tiles.Delivered - before.Tiles.Delivered).Should().Be(2);
        (overview.Tiles.Acknowledged - before.Tiles.Acknowledged).Should().Be(1);
        overview.Tiles.OpenWorkItems.Should().BeNull();
        overview.ClaimsBySegment.Should().ContainSingle().Which.Segment.Should().Be(InstitutionSegment.StateUniversity);
        (overview.ClaimsBySegment[0].Count - before.ClaimsBySegment[0].Count).Should().Be(3);
        (Count(overview.Funnel, OverviewFunnelStage.ClaimStarted) - Count(before.Funnel, OverviewFunnelStage.ClaimStarted)).Should().Be(3);
        (Count(overview.Funnel, OverviewFunnelStage.Submitted) - Count(before.Funnel, OverviewFunnelStage.Submitted)).Should().Be(3);

        overview.ActionsWaiting!.Select(a => a.Key).Should().Equal(
            OverviewService.ActionDeliveredNotAcknowledged, OverviewService.ActionDocumentsToReview);
        overview.ActionsWaiting![0].Count.Should().Be(delivered);
        overview.ActionsWaiting![1].Count.Should().Be(documents);
        overview.ActionsWaiting![0].Route.Should().Be("/deliveries?filter=status%3Aeq%3ADelivered");
    }

    [Fact]
    public async Task Read_only_staff_see_figures_without_the_work_queue()
    {
        await _host.SeedAsync();

        var overview = (await Overview(await _host.ReadOnlyAsync(), null)).Data!;

        overview.Tiles.StudentsWithOffers.Should().BeGreaterThan(0);
        overview.Tiles.OpenWorkItems.Should().BeNull();
        overview.ActionsWaiting.Should().BeNull();
    }

    [Fact]
    public async Task A_term_can_be_chosen_and_an_unknown_one_is_not_found()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var code = await CurrentTermCodeAsync();

        (await Overview(erin, code)).Data!.Term.Code.Should().Be(code);

        var unknown = await Overview(erin, "NOPE2099");
        unknown.ErrorCode.Should().Be(ErrorCodes.NotFound);

        var tooLong = await Overview(erin, new string('X', OverviewService.TermCodeMaxLength + 1));
        tooLong.Success.Should().BeFalse();
        tooLong.Errors.Should().ContainKey("term");
    }

    [Fact]
    public async Task Students_and_college_users_without_a_college_are_forbidden()
    {
        await _host.SeedAsync();
        var noCollege = await _host.StaffAsync("dana", RoleConstants.InstitutionUser);
        noCollege.InstitutionId = null;

        (await Overview(FakeCurrentUser.Student(Guid.NewGuid()), null)).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await Overview(noCollege, null)).ErrorCode.Should().Be(ErrorCodes.Forbidden);
    }

    private async Task<ServiceResult<OverviewDto>> Overview(FakeCurrentUser user, string? term)
    {
        _host.Db.CurrentUser = user;
        await using var context = _host.Db.NewContext();
        var service = new OverviewService(
            new OverviewRepository(context), new ReferenceRepository(context), new WorkItemRepository(context), user, _host.Db.Clock);
        return await service.GetAsync(term, default);
    }

    private static int Count(IEnumerable<OverviewFunnelStageDto> funnel, OverviewFunnelStage stage) => funnel.Single(f => f.Stage == stage).Count;

    private static int Segment(OverviewDto overview, InstitutionSegment segment) => overview.ClaimsBySegment.Single(s => s.Segment == segment).Count;

    private async Task<FakeCurrentUser> DanaAsync()
    {
        var dana = await _host.StaffAsync("dana", RoleConstants.InstitutionUser);
        dana.InstitutionId = await _host.Query(db => db.AppUsers.Where(u => u.Id == dana.UserId).Select(u => u.InstitutionId).SingleAsync());
        return dana;
    }

    private Task<string> CurrentTermCodeAsync() => _host.Query(db => db.Terms.Where(t => t.IsCurrent).Select(t => t.Code).SingleAsync());

    /// <summary>Students with an offer that still counts (not superseded or withdrawn), counted the slow way, and how many are linked.</summary>
    private Task<(int All, int Linked)> StudentsWithOffersAsync(string? institutionCode) => _host.Query(async db =>
    {
        var students = await db.Offers
            .Where(o => o.Term.IsCurrent && o.Status != OfferStatus.Superseded && o.Status != OfferStatus.Withdrawn)
            .Where(o => institutionCode == null || o.Institution.Code == institutionCode)
            .Select(o => new { o.StudentId, o.Student.LinkStatus })
            .Distinct()
            .ToListAsync();
        return (students.Count,
            students.Count(s => s.LinkStatus is LinkStatus.LinkedByVerification or LinkStatus.LinkedByDhe));
    });

    /// <summary>
    /// Three Salem State claims (Submitted today, Delivered yesterday, Acknowledged two days ago) and two elsewhere (a Draft, and one
    /// Delivered today), each for a different student who had no claim yet. Returns the segment of the college of the claim delivered elsewhere.
    /// </summary>
    private async Task<InstitutionSegment> AddClaimsAsync()
    {
        await using var db = _host.Db.NewContext();
        var now = _host.Db.Clock.UtcNow;
        var offers = await db.Offers
            .Where(o => o.Term.IsCurrent && o.Status == OfferStatus.Available && !db.Claims.Any(c => c.StudentId == o.StudentId))
            .OrderBy(o => o.Id)
            .Select(o => new { o.Id, o.StudentId, o.InstitutionId, o.TermId, o.Institution.Code, o.Institution.Segment })
            .ToListAsync();
        var salem = offers.Where(o => o.Code == SalemState).DistinctBy(o => o.StudentId).Take(3).ToList();
        var taken = salem.Select(o => o.StudentId).ToHashSet();
        var other = offers.Where(o => o.Code != SalemState && !taken.Contains(o.StudentId)).DistinctBy(o => o.StudentId).Take(2).ToList();
        salem.Should().HaveCount(3);
        other.Should().HaveCount(2);

        var plan = new[]
        {
            (Offer: salem[0], Status: ClaimStatus.Submitted, SubmittedAt: (DateTime?)now),
            (Offer: salem[1], Status: ClaimStatus.Delivered, SubmittedAt: (DateTime?)now.AddDays(-1)),
            (Offer: salem[2], Status: ClaimStatus.Acknowledged, SubmittedAt: (DateTime?)now.AddDays(-2)),
            (Offer: other[0], Status: ClaimStatus.Draft, SubmittedAt: (DateTime?)null),
            (Offer: other[1], Status: ClaimStatus.Delivered, SubmittedAt: (DateTime?)now),
        };
        var number = 900;
        foreach (var (offer, status, submittedAt) in plan)
        {
            db.Claims.Add(new Claim
            {
                ClaimNumber = $"DA-2027-99{number++}",
                StudentId = offer.StudentId,
                OfferId = offer.Id,
                InstitutionId = offer.InstitutionId,
                TermId = offer.TermId,
                Status = status,
                LastSavedAt = submittedAt ?? now,
                SubmittedAt = submittedAt,
            });
        }

        await db.SaveChangesAsync();
        return other[1].Segment;
    }
}
