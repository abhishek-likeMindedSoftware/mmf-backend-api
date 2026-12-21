using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Offers;
using MyMassFuture.Application.Services.Public;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.DTOs.Offers;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>"My offers": own offers only, claimability reasons, the planner totals, saving and asking a question.</summary>
public sealed class OfferServiceTests : IDisposable
{
    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static readonly DateTime WindowOpen = new(2027, 2, 1, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime WindowClosed = new(2027, 6, 1, 15, 0, 0, DateTimeKind.Utc);

    private async Task<Guid> MayaAsync()
    {
        var account = await _host.StudentAccountAsync("maya");
        return await _host.Query(db => db.Students.Where(s => s.UserId == account.UserId).Select(s => s.Id).SingleAsync());
    }

    private async Task<T> As<T>(Guid studentId, Func<OfferService, Task<T>> act, DateTime? now = null, bool preview = false)
    {
        var user = FakeCurrentUser.Student(studentId);
        user.IsPreview = preview;
        _host.Db.CurrentUser = user;
        ((FakeClock)_host.Db.Clock).UtcNow = now ?? WindowOpen;
        await using var context = _host.Db.NewContext();
        var service = new OfferService(new OfferRepository(context), new PublicService(new PublicRepository(context)), new UnitOfWork(context), user, _host.Db.Clock);
        return await act(service);
    }

    private async Task<OfferDetailDto> DetailAsync(Guid studentId, string slug, DateTime? now = null)
    {
        var result = await As(studentId, s => s.GetAsync(slug, default), now);
        result.Success.Should().BeTrue(result.Message);
        return result.Data!;
    }

    [Fact]
    public async Task A_student_sees_only_their_own_offers()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();

        var list = await As(maya, s => s.ListAsync(new OfferListQuery(), default));

        list.Success.Should().BeTrue(list.Message);
        list.Data!.Items.Should().NotBeEmpty();
        var mine = await _host.Query(db => db.Offers.Where(o => o.StudentId == maya).Select(o => o.Institution.Slug).Distinct().ToListAsync());
        list.Data.Items.Select(i => i.Slug).Should().OnlyContain(slug => mine.Contains(slug));

        var notMine = await _host.Query(db => db.Institutions.Where(i => !mine.Contains(i.Slug)).Select(i => i.Slug).FirstAsync());
        var other = await As(maya, s => s.GetAsync(notMine, default));
        other.Success.Should().BeFalse();
        other.ErrorCode.Should().Be("OFFER_NOT_FOUND");
    }

    [Fact]
    public async Task An_available_direct_admission_offer_can_be_claimed_while_the_window_is_open()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var slug = await FirstOfferSlugAsync(maya);

        (await DetailAsync(maya, slug)).Claimability.Should().Be(new ClaimabilityDto(true, null, null));
    }

    [Fact]
    public async Task The_window_being_closed_blocks_claiming()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var slug = await FirstOfferSlugAsync(maya);

        var detail = await DetailAsync(maya, slug, WindowClosed);

        detail.Claimability.CanClaim.Should().BeFalse();
        detail.Claimability.ReasonCode.Should().Be("CLAIM_WINDOW_CLOSED");
    }

    [Fact]
    public async Task An_additional_step_offer_shows_the_colleges_note()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var slug = await FirstOfferSlugAsync(maya);
        await ChangeOfferAsync(maya, slug, o => { o.OfferType = OfferType.AdditionalStepRequired; o.AdditionalStepNote = "Send your portfolio first."; });

        var detail = await DetailAsync(maya, slug);

        detail.Claimability.ReasonCode.Should().Be("OFFER_ADDITIONAL_STEP");
        detail.Claimability.ReasonText.Should().Be("Send your portfolio first.");
    }

    [Theory]
    [InlineData(OfferStatus.Expired)]
    [InlineData(OfferStatus.Claimed)]
    public async Task An_offer_that_is_not_available_cannot_be_claimed(OfferStatus status)
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var slug = await FirstOfferSlugAsync(maya);
        await ChangeOfferAsync(maya, slug, o => o.Status = status);

        var detail = await DetailAsync(maya, slug);

        detail.Claimability.ReasonCode.Should().Be("OFFER_NOT_AVAILABLE");
    }

    [Fact]
    public async Task An_active_claim_blocks_this_offer_and_every_other_one()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var slugs = (await As(maya, s => s.ListAsync(new OfferListQuery(), default))).Data!.Items.Select(i => i.Slug).ToList();
        await AddActiveClaimAsync(maya, slugs[0]);

        var here = await DetailAsync(maya, slugs[0]);
        var elsewhere = await DetailAsync(maya, slugs[1]);

        here.Claimability.ReasonCode.Should().Be("CLAIM_ACTIVE_EXISTS");
        here.Claimability.ReasonText.Should().Contain("DA-2027-000001");
        elsewhere.Claimability.ReasonCode.Should().Be("CLAIM_ACTIVE_EXISTS");
        elsewhere.Claimability.ReasonText.Should().Contain("Change your selection");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(null)]
    public async Task Under_a_higher_claim_limit_another_college_stays_claimable_but_the_claimed_one_does_not(int? limit)
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var slugs = (await As(maya, s => s.ListAsync(new OfferListQuery(), default))).Data!.Items
            .Where(i => i.OfferType == OfferType.DirectAdmission).Select(i => i.Slug).ToList();
        await _host.Query(async db =>
        {
            (await db.ProgramSettings.SingleAsync()).MaxActiveClaims = limit;
            return await db.SaveChangesAsync();
        });
        await AddActiveClaimAsync(maya, slugs[0]);

        var here = await DetailAsync(maya, slugs[0]);
        var elsewhere = await DetailAsync(maya, slugs[1]);

        here.Claimability.ReasonCode.Should().Be("CLAIM_ACTIVE_EXISTS");
        elsewhere.Claimability.CanClaim.Should().BeTrue();
        elsewhere.Claimability.ReasonCode.Should().BeNull();
    }

    [Fact]
    public async Task Plan_totals_follow_the_planner_formula_and_are_saved()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var slug = await FirstOfferSlugAsync(maya);
        var net = (await DetailAsync(maya, slug)).Costs.EstimatedNetCost;

        var saved = await As(maya, s => s.SavePlanAsync(slug, new PlanInputsDto(1000, 500, 0, 10, 15, 0), default));
        var again = await As(maya, s => s.GetPlanAsync(slug, default));

        saved.Success.Should().BeTrue(saved.Message);
        var computed = again.Data!.Computed;
        computed.WorkEarnings.Should().Be(10 * 15 * 30);
        computed.Covered.Should().Be(1000 + 500 + 4500);
        computed.GapPerYear.Should().Be(Math.Max(0, net - 6000));
        computed.GapProgramLength.Should().Be(computed.GapPerYear * computed.ProgramYears);
        again.Data.Inputs.ScholarshipsOutside.Should().Be(1000);
        again.Data.LastSavedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Plan_amounts_out_of_range_are_refused()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var slug = await FirstOfferSlugAsync(maya);

        (await As(maya, s => s.SavePlanAsync(slug, new PlanInputsDto(100001, 0, 0, 0, 0, 0), default))).Success.Should().BeFalse();
        (await As(maya, s => s.SavePlanAsync(slug, new PlanInputsDto(0, 0, 0, 41, 10, 0), default))).Success.Should().BeFalse();
        (await As(maya, s => s.SavePlanAsync(slug, new PlanInputsDto(0, 0, 0, 10, 101, 0), default))).Success.Should().BeFalse();
    }

    [Fact]
    public async Task Saving_an_offer_and_a_note_are_remembered_and_a_question_starts_a_thread()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var slug = await FirstOfferSlugAsync(maya);

        (await As(maya, s => s.SetSavedAsync(slug, true, default))).Data!.IsSaved.Should().BeTrue();
        (await As(maya, s => s.SetNoteAsync(slug, "  ask about housing  ", default))).Data!.Note.Should().Be("ask about housing");
        (await As(maya, s => s.SetNoteAsync(slug, new string('x', 1001), default))).Success.Should().BeFalse();
        var asked = await As(maya, s => s.AskAsync(slug, new AskQuestionRequest("Housing", "Is first-year housing guaranteed?"), default));
        (await As(maya, s => s.AskAsync(slug, new AskQuestionRequest("Housing", "short"), default))).Success.Should().BeFalse();

        var detail = await DetailAsync(maya, slug);
        detail.IsSaved.Should().BeTrue();
        detail.PrivateNote.Should().Be("ask about housing");
        asked.Success.Should().BeTrue(asked.Message);
        var events = await _host.Query(db => db.ClaimEvents.Where(e => e.StudentId == maya).Select(e => e.EventType).ToListAsync());
        events.Should().Contain(ClaimEventType.OfferSaved).And.Contain(ClaimEventType.OfferViewed);
        (await _host.Query(db => db.MessageThreads.CountAsync(t => t.Id == asked.Data!.ThreadId && t.Category == ThreadCategory.Question))).Should().Be(1);
    }

    [Fact]
    public async Task Staff_preview_can_look_but_not_change_anything()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var slug = await FirstOfferSlugAsync(maya);

        var detail = await As(maya, s => s.GetAsync(slug, default), preview: true);
        var save = await As(maya, s => s.SetSavedAsync(slug, true, default), preview: true);

        detail.Success.Should().BeTrue();
        save.Success.Should().BeFalse();
        (await _host.Query(db => db.ClaimEvents.CountAsync(e => e.StudentId == maya))).Should().Be(0);
    }

    [Fact]
    public async Task Compare_lists_the_cheapest_offer()
    {
        await _host.SeedAsync();
        var maya = await MayaAsync();
        var slugs = (await As(maya, s => s.ListAsync(new OfferListQuery(), default))).Data!.Items.Take(3).Select(i => i.Slug).ToList();

        var result = await As(maya, s => s.CompareAsync(string.Join(',', slugs), default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Columns.Should().HaveCount(slugs.Count);
        var min = result.Data.Columns.Min(c => c.Costs.EstimatedNetCost);
        result.Data.Columns.Where(c => result.Data.LowestSlugs.Contains(c.Slug)).Should().OnlyContain(c => c.Costs.EstimatedNetCost == min);
    }

    private async Task<string> FirstOfferSlugAsync(Guid studentId) =>
        (await As(studentId, s => s.ListAsync(new OfferListQuery(), default))).Data!.Items.First().Slug;

    private async Task ChangeOfferAsync(Guid studentId, string slug, Action<Offer> change)
    {
        await using var context = _host.Db.NewContext();
        var offer = await context.Offers.Where(o => o.StudentId == studentId && o.Institution.Slug == slug && o.Status != OfferStatus.Superseded).SingleAsync();
        change(offer);
        await context.SaveChangesAsync();
    }

    private async Task AddActiveClaimAsync(Guid studentId, string slug)
    {
        await using var context = _host.Db.NewContext();
        var offer = await context.Offers.Where(o => o.StudentId == studentId && o.Institution.Slug == slug && o.Status != OfferStatus.Superseded).SingleAsync();
        context.Claims.Add(new Claim
        {
            ClaimNumber = "DA-2027-000001", StudentId = studentId, OfferId = offer.Id, InstitutionId = offer.InstitutionId, TermId = offer.TermId,
            Status = ClaimStatus.Submitted, CurrentStep = 6, LastSavedAt = DateTime.UtcNow, SubmittedAt = DateTime.UtcNow,
        });
        await context.SaveChangesAsync();
    }
}
