using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services;
using MyMassFuture.Application.Services.ClaimForms;
using MyMassFuture.Application.Services.Family;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Application.Tests.Data;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Family;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>The claim itself up to review: start and resume, each step's rules, the blockers, the frozen form, and who can reach a claim.</summary>
public sealed class ClaimServiceTests : IDisposable
{
    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static readonly DateTime WindowOpen = new(2027, 2, 1, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime WindowClosed = new(2027, 6, 1, 15, 0, 0, DateTimeKind.Utc);

    private async Task<Guid> StudentAsync(string persona)
    {
        var account = await _host.StudentAccountAsync(persona);
        return await _host.Query(db => db.Students.Where(s => s.UserId == account.UserId).Select(s => s.Id).SingleAsync());
    }

    private async Task<T> As<T>(Guid studentId, Func<ClaimService, Task<T>> act, DateTime? now = null, bool preview = false)
    {
        var user = FakeCurrentUser.Student(studentId);
        user.IsPreview = preview;
        _host.Db.CurrentUser = user;
        ((FakeClock)_host.Db.Clock).UtcNow = now ?? WindowOpen;
        await using var context = _host.Db.NewContext();
        return await act(ClaimServices.Claims(context, user, _host.Db.Clock, _host.Db.AuditContext, _sender));
    }

    /// <summary>The college that receives delivered claims (only colleges with an active channel get one).</summary>
    private readonly FakeDeliverySender _sender = new();

    private ClaimCollegeFormService CollegeForm(TestDbContext context, FakeCurrentUser user) => ClaimServices.CollegeForm(context, user, _host.Db.Clock);

    private Task<List<string>> OfferSlugsAsync(Guid studentId) =>
        _host.Query(db => db.Offers.Where(o => o.StudentId == studentId && o.Status == OfferStatus.Available && o.OfferType == OfferType.DirectAdmission)
            .Select(o => o.Institution.Slug).Distinct().OrderBy(s => s).ToListAsync());

    private async Task MakeAdultAsync(Guid studentId) =>
        await _host.Query(async db =>
        {
            var student = await db.Students.SingleAsync(s => s.Id == studentId);
            student.DateOfBirth = new DateOnly(2005, 1, 1);
            await db.SaveChangesAsync();
            return 0;
        });

    private async Task<ClaimDto> StartAsync(Guid studentId, string slug)
    {
        var result = await As(studentId, s => s.StartAsync(new StartClaimRequest(slug), default));
        result.Success.Should().BeTrue(result.Message);
        return result.Data!;
    }

    /// <summary>Fills every step with valid answers for the claim's college.</summary>
    private async Task CompleteAllStepsAsync(Guid studentId, ClaimDto claim, string legalName)
    {
        var n = claim.ClaimNumber;
        (await As(studentId, s => s.SaveProfileStepAsync(n, new SaveStep1Request(true), default))).Success.Should().BeTrue();
        (await As(studentId, s => s.SaveProgramStepAsync(n, new SaveStep2Request(null, true), default))).Success.Should().BeTrue();
        (await As(studentId, s => s.SaveHousingStepAsync(n, new SaveStep3Request(HousingInterest.Commute), default))).Success.Should().BeTrue();
        (await As(studentId, s => s.SaveContactStepAsync(n, new SaveStep4Request("maya@example.org", "+16175550123", true, "en"), default))).Success.Should().BeTrue();
        var items = (await As(studentId, s => s.GetAsync(n, default))).Data!;
        if (items.HasCollegeQuestions)
        {
            // The college's own questions: the standard form asks one required question (college credits), so answer it.
            var user = FakeCurrentUser.Student(studentId);
            _host.Db.CurrentUser = user;
            await using var context = _host.Db.NewContext();
            (await CollegeForm(context, user).SaveAsync(n, new ClaimFormValuesRequest { Values = new Dictionary<string, System.Text.Json.JsonElement> { ["claim_credits"] = System.Text.Json.JsonSerializer.SerializeToElement(false) } }, default)).Success.Should().BeTrue();
        }

        var save = await As(studentId, s => s.SaveAgreementsStepAsync(
            n, new SaveStep5Request(items.Acknowledgments.Select(a => a.Code).ToList(), items.Consents.Select(c => c.Code).ToList(), legalName), default));
        save.Success.Should().BeTrue(save.Message);
    }

    private async Task<string> LegalNameAsync(Guid studentId) =>
        await _host.Query(db => db.Students.Where(s => s.Id == studentId).Select(s => s.FirstName + " " + s.LastName).SingleAsync());

    [Fact]
    public async Task Starting_a_claim_makes_a_numbered_draft_that_uses_the_colleges_current_form()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slug = (await OfferSlugsAsync(maya))[0];

        var claim = await StartAsync(maya, slug);

        claim.Status.Should().Be(ClaimStatus.Draft);
        claim.CurrentStep.Should().Be(1);
        claim.ClaimNumber.Should().MatchRegex(@"^DA-2027-\d{6}$");
        claim.Offer.Slug.Should().Be(slug);
        claim.Programs.Should().OnlyContain(p => p.DirectAdmissionEligible);
        claim.Acknowledgments.Should().NotBeEmpty().And.OnlyContain(a => !a.Accepted && a.IsRequired);
        var stored = await _host.Query(db => db.Claims.SingleAsync(c => c.ClaimNumber == claim.ClaimNumber));
        stored.ClaimFormTemplateId.Should().NotBeNull();
        stored.ClaimFormVersion.Should().BeGreaterThan(0);
        (await _host.Query(db => db.ClaimEvents.CountAsync(e => e.ClaimId == stored.Id && e.EventType == ClaimEventType.ClaimStarted))).Should().Be(1);
    }

    [Fact]
    public async Task Starting_the_same_offer_again_resumes_the_draft_and_current_finds_it()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slug = (await OfferSlugsAsync(maya))[0];
        var first = await StartAsync(maya, slug);
        await As(maya, s => s.SaveProfileStepAsync(first.ClaimNumber, new SaveStep1Request(true), default));

        var again = await StartAsync(maya, slug);
        var current = await As(maya, s => s.GetCurrentAsync(default));

        again.ClaimNumber.Should().Be(first.ClaimNumber);
        again.ProfileConfirmed.Should().BeTrue();
        current.Data!.ClaimNumber.Should().Be(first.ClaimNumber);
        (await _host.Query(db => db.Claims.CountAsync(c => c.StudentId == maya))).Should().Be(1);
    }

    [Fact]
    public async Task A_student_with_no_claim_gets_null_from_current()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");

        var current = await As(maya, s => s.GetCurrentAsync(default));

        current.Success.Should().BeTrue();
        current.Data.Should().BeNull();
    }

    [Fact]
    public async Task Another_open_draft_needs_to_be_discarded_first_and_its_number_is_not_reused()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var first = await StartAsync(maya, slugs[0]);

        var blocked = await As(maya, s => s.StartAsync(new StartClaimRequest(slugs[1]), default));
        var second = await As(maya, s => s.StartAsync(new StartClaimRequest(slugs[1], DiscardDraft: true), default));

        blocked.Success.Should().BeFalse();
        blocked.ErrorCode.Should().Be("CLAIM_DRAFT_EXISTS");
        second.Success.Should().BeTrue(second.Message);
        second.Data!.ClaimNumber.Should().NotBe(first.ClaimNumber);
        (await _host.Query(db => db.Claims.Where(c => c.StudentId == maya).Select(c => c.ClaimNumber).ToListAsync())).Should().Equal(second.Data.ClaimNumber);
    }

    [Fact]
    public async Task A_claim_cannot_start_when_the_window_is_closed_or_the_offer_needs_an_extra_step()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);

        var closed = await As(maya, s => s.StartAsync(new StartClaimRequest(slugs[0]), default), WindowClosed);
        await _host.Query(async db =>
        {
            var offer = await db.Offers.FirstAsync(o => o.StudentId == maya && o.Institution.Slug == slugs[1]);
            offer.OfferType = OfferType.AdditionalStepRequired;
            offer.AdditionalStepNote = "Send your portfolio first.";
            await db.SaveChangesAsync();
            return 0;
        });
        var extra = await As(maya, s => s.StartAsync(new StartClaimRequest(slugs[1]), default));
        var unknown = await As(maya, s => s.StartAsync(new StartClaimRequest("not-a-college"), default));

        closed.ErrorCode.Should().Be("CLAIM_WINDOW_CLOSED");
        extra.ErrorCode.Should().Be("OFFER_NOT_CLAIMABLE");
        extra.Message.Should().Be("Send your portfolio first.");
        unknown.ErrorCode.Should().Be("OFFER_NOT_FOUND");
    }

    [Fact]
    public async Task Each_step_saves_moves_the_wizard_on_and_the_agreements_keep_their_template_version()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        await MakeAdultAsync(maya);
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);

        await CompleteAllStepsAsync(maya, claim, await LegalNameAsync(maya));

        var review = (await As(maya, s => s.ReviewAsync(claim.ClaimNumber, default))).Data!;
        review.Steps.Should().OnlyContain(s => s.Valid);
        review.Blockers.Should().BeEmpty();
        review.Claim.CurrentStep.Should().BeGreaterThan(5);
        review.Claim.HousingInterest.Should().Be(HousingInterest.Commute);
        review.Claim.Contact.Email.Should().Be("maya@example.org");
        review.Claim.Acknowledgments.Should().OnlyContain(a => a.Accepted);
        var stored = await _host.Query(db => db.ClaimAcknowledgments.Where(a => a.ClaimId == db.Claims.Single(c => c.ClaimNumber == claim.ClaimNumber).Id).ToListAsync());
        stored.Should().NotBeEmpty().And.OnlyContain(a => a.TemplateVersion > 0);
        (await _host.Query(db => db.Students.Where(s => s.Id == maya).Select(s => s.Email).SingleAsync())).Should().Be("maya@example.org");
    }

    [Fact]
    public async Task A_draft_with_nothing_filled_in_is_blocked_with_the_incomplete_steps_code()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        await MakeAdultAsync(maya);
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);

        var review = (await As(maya, s => s.ReviewAsync(claim.ClaimNumber, default))).Data!;

        review.Steps.Should().OnlyContain(s => !s.Valid && s.Message != null);
        review.Blockers.Select(b => b.Code).Should().Equal("CLAIM_STEP_INCOMPLETE");
    }

    [Fact]
    public async Task Review_reports_every_blocker_at_once_and_a_closed_window_is_one_of_them()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        await MakeAdultAsync(maya);
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);

        var review = (await As(maya, s => s.ReviewAsync(claim.ClaimNumber, default), WindowClosed)).Data!;

        review.Blockers.Select(b => b.Code).Should().Equal("CLAIM_WINDOW_CLOSED", "CLAIM_STEP_INCOMPLETE");
    }

    [Fact]
    public async Task A_student_under_18_is_blocked_until_a_guardian_gives_consent()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        await _host.Query(async db =>
        {
            (await db.Students.SingleAsync(s => s.Id == maya)).DateOfBirth = new DateOnly(2011, 1, 1);
            await db.SaveChangesAsync();
            return 0;
        });
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);
        await CompleteAllStepsAsync(maya, claim, await LegalNameAsync(maya));

        var review = (await As(maya, s => s.ReviewAsync(claim.ClaimNumber, default))).Data!;

        review.Claim.RequiresGuardianConsent.Should().BeTrue();
        review.Blockers.Select(b => b.Code).Should().Contain(c => c == "CLAIM_NO_GUARDIAN" || c == "CLAIM_GUARDIAN_CONSENT_REQUIRED");
        review.Claim.GuardianConsent.Status.Should().NotBe(GuardianConsentStatus.NotNeeded);
    }

    [Fact]
    public async Task Step_rules_refuse_what_the_student_cannot_choose()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);
        var n = claim.ClaimNumber;

        var program = await As(maya, s => s.SaveProgramStepAsync(n, new SaveStep2Request("NOPE", false), default));
        var email = await As(maya, s => s.SaveContactStepAsync(n, new SaveStep4Request("not-an-email", null, false, "en"), default));
        var sms = await As(maya, s => s.SaveContactStepAsync(n, new SaveStep4Request("a@b.org", null, true, "en"), default));
        var name = await As(maya, s => s.SaveAgreementsStepAsync(n, new SaveStep5Request([], [], "Someone Else"), default));

        program.Errors.Should().ContainKey("programCode");
        email.Errors.Should().ContainKey("email");
        sms.ErrorCode.Should().Be("NOTIFY_SMS_NEEDS_MOBILE");
        name.Errors.Should().ContainKey("typedName");
    }

    private Task AllowMultipleProgramsAsync(string claimNumber, bool allow) =>
        _host.Query(async db =>
        {
            var institutionId = await db.Claims.Where(c => c.ClaimNumber == claimNumber).Select(c => c.InstitutionId).SingleAsync();
            (await db.Institutions.SingleAsync(i => i.Id == institutionId)).AllowMultiplePrograms = allow;
            return await db.SaveChangesAsync();
        });

    [Fact]
    public async Task Several_programs_are_kept_in_order_only_where_the_college_allows_them()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);
        var n = claim.ClaimNumber;
        var codes = claim.Programs.Select(p => p.Code).Take(2).ToList();
        codes.Should().HaveCount(2, "the test needs a college with two direct admission programs");
        claim.AllowMultiplePrograms.Should().BeFalse("one program is the default");

        var refused = await As(maya, s => s.SaveProgramStepAsync(n, new SaveStep2Request(null, false, codes), default));
        refused.ErrorCode.Should().Be(ErrorCodes.ClaimOneProgramOnly);

        await AllowMultipleProgramsAsync(n, true);
        var both = await As(maya, s => s.SaveProgramStepAsync(n, new SaveStep2Request(null, false, codes), default));
        both.Success.Should().BeTrue(both.Message);
        both.Data!.AllowMultiplePrograms.Should().BeTrue();
        both.Data.ProgramCodes.Should().Equal(codes);
        both.Data.ProgramCode.Should().Be(codes[0]);

        var second = await As(maya, s => s.SaveProgramStepAsync(n, new SaveStep2Request(null, false, [codes[1]]), default));
        second.Data!.ProgramCodes.Should().Equal(codes[1]);
        second.Data.ProgramCode.Should().Be(codes[1]);
        (await _host.Query(db => db.ClaimPrograms.CountAsync(p => p.Claim.ClaimNumber == n))).Should().Be(1);

        var undecided = await As(maya, s => s.SaveProgramStepAsync(n, new SaveStep2Request(null, true), default));
        undecided.Data!.ProgramCodes.Should().BeEmpty();
        undecided.Data.ProgramCode.Should().BeNull();
        (await _host.Query(db => db.ClaimPrograms.CountAsync(p => p.Claim.ClaimNumber == n))).Should().Be(0);
    }

    [Fact]
    public async Task Changing_the_one_program_and_changing_back_saves_each_time()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);
        var n = claim.ClaimNumber;
        var codes = claim.Programs.Select(p => p.Code).Take(2).ToList();
        codes.Should().HaveCount(2, "the test needs a college with two direct admission programs");

        foreach (var code in new[] { codes[0], codes[1], codes[0] })
        {
            var saved = await As(maya, s => s.SaveProgramStepAsync(n, new SaveStep2Request(code, false), default));
            saved.Success.Should().BeTrue(saved.Message);
            saved.Data!.ProgramCodes.Should().Equal(code);
        }

        (await _host.Query(db => db.ClaimPrograms.CountAsync(p => p.Claim.ClaimNumber == n))).Should().Be(1);
        (await _host.Query(db => db.ClaimPrograms.IgnoreQueryFilters().CountAsync(p => p.Claim.ClaimNumber == n && p.IsDeleted)))
            .Should().Be(2, "dropped choices are soft deleted, never hard deleted");
    }

    [Fact]
    public async Task A_draft_with_several_programs_must_choose_one_after_the_college_turns_the_setting_off()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);
        var n = claim.ClaimNumber;
        var codes = claim.Programs.Select(p => p.Code).Take(2).ToList();
        await AllowMultipleProgramsAsync(n, true);
        (await As(maya, s => s.SaveProgramStepAsync(n, new SaveStep2Request(null, false, codes), default))).Success.Should().BeTrue();

        await AllowMultipleProgramsAsync(n, false);
        var review = await As(maya, s => s.ReviewAsync(n, default));

        var step = review.Data!.Steps.Single(s => s.Key == "program");
        step.Valid.Should().BeFalse();
        step.Message.Should().Contain("accepts one program");
        review.Data.Blockers.Select(b => b.Code).Should().Contain(ClaimService.StepIncomplete);
    }

    [Fact]
    public async Task On_campus_housing_is_refused_at_a_college_without_housing()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slug = (await OfferSlugsAsync(maya))[0];
        await _host.Query(async db => { (await db.Institutions.SingleAsync(i => i.Slug == slug)).HousingAvailable = false; await db.SaveChangesAsync(); return 0; });
        var claim = await StartAsync(maya, slug);

        var housing = await As(maya, s => s.SaveHousingStepAsync(claim.ClaimNumber, new SaveStep3Request(HousingInterest.OnCampus, true, true), default));

        housing.ErrorCode.Should().Be("CLAIM_HOUSING_NOT_AVAILABLE");
    }

    [Fact]
    public async Task The_two_housing_extras_are_kept_only_for_on_campus_students()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slug = (await OfferSlugsAsync(maya))[0];
        await _host.Query(async db => { (await db.Institutions.SingleAsync(i => i.Slug == slug)).HousingAvailable = true; await db.SaveChangesAsync(); return 0; });
        var claim = await StartAsync(maya, slug);

        var onCampus = await As(maya, s => s.SaveHousingStepAsync(claim.ClaimNumber, new SaveStep3Request(HousingInterest.OnCampus, true, true), default));
        var commute = await As(maya, s => s.SaveHousingStepAsync(claim.ClaimNumber, new SaveStep3Request(HousingInterest.Commute, true, true), default));

        (onCampus.Data!.AccommodationFlag, onCampus.Data.LlcInterest).Should().Be((true, true));
        (commute.Data!.AccommodationFlag, commute.Data.LlcInterest).Should().Be((false, false));
    }

    [Fact]
    public async Task The_form_a_claim_started_with_is_frozen_when_the_college_publishes_later()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);
        var before = await _host.Query(db => db.Claims.Where(c => c.ClaimNumber == claim.ClaimNumber).Select(c => new { c.ClaimFormTemplateId, c.ClaimFormVersion }).SingleAsync());
        await _host.Query(async db =>
        {
            var template = await db.ProfileTemplates.SingleAsync(t => t.Id == before.ClaimFormTemplateId);
            template.Status = PublishStatus.Retired;
            await db.SaveChangesAsync();
            return 0;
        });

        await As(maya, s => s.SaveProfileStepAsync(claim.ClaimNumber, new SaveStep1Request(true), default));

        var after = await _host.Query(db => db.Claims.Where(c => c.ClaimNumber == claim.ClaimNumber).Select(c => new { c.ClaimFormTemplateId, c.ClaimFormVersion }).SingleAsync());
        after.Should().Be(before);
    }

    [Fact]
    public async Task Another_students_claim_is_not_found_by_anyone_else()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var jordan = await _host.Query(db => db.Students.Where(x => x.Id != maya).Select(x => x.Id).FirstAsync());
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);

        (await As(jordan, s => s.GetAsync(claim.ClaimNumber, default))).ErrorCode.Should().Be("NOT_FOUND");
        (await As(jordan, s => s.ReviewAsync(claim.ClaimNumber, default))).Success.Should().BeFalse();
        (await As(jordan, s => s.SaveProfileStepAsync(claim.ClaimNumber, new SaveStep1Request(true), default))).Success.Should().BeFalse();
        (await As(jordan, s => s.DiscardAsync(claim.ClaimNumber, default))).Success.Should().BeFalse();
        (await As(jordan, s => s.GetCurrentAsync(default))).Data.Should().BeNull();
    }

    [Fact]
    public async Task A_draft_can_be_discarded_but_a_submitted_claim_cannot_be_changed_or_discarded()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);

        (await As(maya, s => s.DiscardAsync(claim.ClaimNumber, default))).Success.Should().BeTrue();
        (await _host.Query(db => db.Claims.CountAsync(c => c.StudentId == maya))).Should().Be(0);
        (await _host.Query(db => db.ClaimEvents.CountAsync(e => e.StudentId == maya && e.EventType == ClaimEventType.ClaimStarted))).Should().Be(1);

        var second = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);
        await _host.Query(async db => { (await db.Claims.SingleAsync(c => c.ClaimNumber == second.ClaimNumber)).Status = ClaimStatus.Submitted; await db.SaveChangesAsync(); return 0; });

        var save = await As(maya, s => s.SaveProfileStepAsync(second.ClaimNumber, new SaveStep1Request(true), default));
        var discard = await As(maya, s => s.DiscardAsync(second.ClaimNumber, default));

        save.ErrorCode.Should().Be("CLAIM_NOT_DRAFT");
        discard.ErrorCode.Should().Be("CLAIM_NOT_DRAFT");
    }

    [Fact]
    public async Task Staff_preview_can_look_at_a_claim_but_not_change_it()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);

        var look = await As(maya, s => s.GetAsync(claim.ClaimNumber, default), preview: true);
        var save = await As(maya, s => s.SaveProfileStepAsync(claim.ClaimNumber, new SaveStep1Request(true), default), preview: true);

        look.Success.Should().BeTrue();
        save.ErrorCode.Should().Be("PREVIEW_READ_ONLY");
    }

    // ---------- submit, confirmation, withdraw, change selection (E18) ----------

    private async Task<ClaimDto> SubmittedClaimAsync(Guid studentId, string slug)
    {
        await MakeAdultAsync(studentId);
        var claim = await StartAsync(studentId, slug);
        await CompleteAllStepsAsync(studentId, claim, await LegalNameAsync(studentId));
        var submitted = await As(studentId, s => s.SubmitAsync(claim.ClaimNumber, default));
        submitted.Success.Should().BeTrue(submitted.Message);
        return submitted.Data!;
    }

    // C6 Deliveries: with an active channel, submit queues the record and sends it at once (no background worker).
    [Fact]
    public async Task Submitting_to_a_college_with_a_channel_delivers_the_claim_at_once()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var institutionId = await InstitutionIdAsync(slugs[0]);
        await _host.Query(async db =>
        {
            db.InstitutionChannels.Add(new InstitutionChannel
            {
                InstitutionId = institutionId, ChannelType = ChannelType.RestApi, EndpointUrl = "https://college.example.test/intents", SecretName = "college-key",
            });
            await db.SaveChangesAsync();
            return 0;
        });

        var claim = await SubmittedClaimAsync(maya, slugs[0]);

        claim.Status.Should().Be(ClaimStatus.Delivered);
        _sender.Sent.Should().ContainSingle().Which.AttemptNumber.Should().Be(1);
        var delivery = await _host.Query(db => db.Deliveries.Include(d => d.Attempts).SingleAsync(d => d.Claim.ClaimNumber == claim.ClaimNumber));
        delivery.Status.Should().Be(DeliveryStatus.Delivered);
        delivery.Action.Should().Be(DeliveryAction.Claim);
        delivery.Attempts.Should().ContainSingle(a => a.Succeeded && a.TriggeredBy == "system");
        using (var payload = System.Text.Json.JsonDocument.Parse(delivery.PayloadJson))
        {
            payload.RootElement.GetProperty("payloadVersion").GetString().Should().Be("1.0");
            payload.RootElement.GetProperty("claimNumber").GetString().Should().Be(claim.ClaimNumber);
            payload.RootElement.GetProperty("action").GetString().Should().Be("claim");
        }

        (await _host.Query(db => db.ClaimEvents.CountAsync(e => e.StudentId == maya && e.EventType == ClaimEventType.Delivered))).Should().Be(1);
        (await _host.Query(db => db.WorkQueueItems.CountAsync(w => w.Type == WorkItemType.DeliveryFailure))).Should().Be(0);
    }

    // The Institution portal channel: the record lands in the college's console, so nothing is sent and nothing can fail.
    [Fact]
    public async Task Submitting_to_a_college_on_the_portal_delivers_the_claim_without_sending_anything()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var institutionId = await InstitutionIdAsync(slugs[0]);
        _sender.Fail = true;
        await _host.Query(async db =>
        {
            db.InstitutionChannels.Add(new InstitutionChannel { InstitutionId = institutionId, ChannelType = ChannelType.Portal });
            await db.SaveChangesAsync();
            return 0;
        });

        var claim = await SubmittedClaimAsync(maya, slugs[0]);

        claim.Status.Should().Be(ClaimStatus.Delivered);
        _sender.Sent.Should().BeEmpty();
        var delivery = await _host.Query(db => db.Deliveries.Include(d => d.Attempts).SingleAsync(d => d.Claim.ClaimNumber == claim.ClaimNumber));
        delivery.Status.Should().Be(DeliveryStatus.Delivered);
        delivery.LastError.Should().BeNull();
        delivery.Attempts.Should().ContainSingle(a => a.Succeeded && a.HttpStatus == null && a.DurationMs == 0 && a.TriggeredBy == "system");
        (await _host.Query(db => db.ClaimEvents.CountAsync(e => e.StudentId == maya && e.EventType == ClaimEventType.Delivered))).Should().Be(1);
        (await _host.Query(db => db.WorkQueueItems.CountAsync(w => w.Type == WorkItemType.DeliveryFailure))).Should().Be(0);
    }

    [Fact]
    public async Task Submitting_to_a_college_without_a_channel_keeps_the_claim_submitted_and_opens_a_work_item()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);

        var claim = await SubmittedClaimAsync(maya, slugs[0]);

        claim.Status.Should().Be(ClaimStatus.Submitted);
        _sender.Sent.Should().BeEmpty();
        (await _host.Query(db => db.Deliveries.CountAsync())).Should().Be(0);
        (await _host.Query(db => db.WorkQueueItems.CountAsync(w => w.Type == WorkItemType.DeliveryFailure && w.Priority == Priority.High && w.StudentId == maya)))
            .Should().Be(1);
    }

    [Fact]
    public async Task A_complete_claim_from_an_adult_submits_and_becomes_final()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);

        var claim = await SubmittedClaimAsync(maya, slugs[0]);

        claim.Status.Should().Be(ClaimStatus.Submitted);
        claim.SubmittedAt.Should().Be(WindowOpen);
        (await _host.Query(db => db.Offers.Where(o => o.StudentId == maya && o.Institution.Slug == slugs[0]).Select(o => o.Status).SingleAsync())).Should().Be(OfferStatus.Claimed);
        var events = await _host.Query(db => db.ClaimEvents.Where(e => e.StudentId == maya).Select(e => e.EventType).ToListAsync());
        events.Should().Contain([ClaimEventType.ClaimStarted, ClaimEventType.ClaimSubmitted, ClaimEventType.DeliveryQueued]);
        (await _host.Query(db => db.Notifications.CountAsync(n => n.StudentId == maya && n.Type == NotificationType.Claim))).Should().Be(1);

        // Final: no step changes, no second submit, and no other college can be claimed.
        (await As(maya, s => s.SaveProfileStepAsync(claim.ClaimNumber, new SaveStep1Request(false), default))).ErrorCode.Should().Be("CLAIM_NOT_DRAFT");
        (await As(maya, s => s.SubmitAsync(claim.ClaimNumber, default))).ErrorCode.Should().Be("CLAIM_NOT_DRAFT");
        (await As(maya, s => s.StartAsync(new StartClaimRequest(slugs[1]), default))).ErrorCode.Should().Be("CLAIM_ACTIVE_EXISTS");
        (await As(maya, s => s.DiscardAsync(claim.ClaimNumber, default))).ErrorCode.Should().Be("CLAIM_NOT_DRAFT");
    }

    [Fact]
    public async Task Submit_lists_every_blocker_and_changes_nothing()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        await MakeAdultAsync(maya);
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);

        var result = await As(maya, s => s.SubmitAsync(claim.ClaimNumber, default), WindowClosed);

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be("CLAIM_WINDOW_CLOSED");
        ((IReadOnlyList<ClaimBlockerDto>)result.ErrorData!).Select(b => b.Code).Should().Equal("CLAIM_WINDOW_CLOSED", "CLAIM_STEP_INCOMPLETE");
        (await _host.Query(db => db.Claims.Where(c => c.ClaimNumber == claim.ClaimNumber).Select(c => c.Status).SingleAsync())).Should().Be(ClaimStatus.Draft);
    }

    [Fact]
    public async Task A_student_under_18_cannot_submit_until_a_guardian_consents()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        await _host.Query(async db => { (await db.Students.SingleAsync(s => s.Id == maya)).DateOfBirth = new DateOnly(2011, 1, 1); await db.SaveChangesAsync(); return 0; });
        var claim = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);
        await CompleteAllStepsAsync(maya, claim, await LegalNameAsync(maya));

        var result = await As(maya, s => s.SubmitAsync(claim.ClaimNumber, default));

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().BeOneOf("CLAIM_NO_GUARDIAN", "CLAIM_GUARDIAN_CONSENT_REQUIRED");
    }

    [Fact]
    public async Task The_confirmation_shows_the_tracker_the_next_steps_the_email_and_a_pdf_receipt()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var claim = await SubmittedClaimAsync(maya, (await OfferSlugsAsync(maya))[0]);

        var confirmation = (await As(maya, s => s.GetConfirmationAsync(claim.ClaimNumber, default))).Data!;
        var email = await As(maya, s => s.GetEmailAsync(claim.ClaimNumber, default));
        var receipt = await As(maya, s => s.GetReceiptAsync(claim.ClaimNumber, default));

        confirmation.Tracker.Steps.Select(t => (t.Key, t.State)).Should().Equal(("Submitted", "done"), ("SentToCollege", "current"), ("ReceivedByCollege", "upcoming"));
        confirmation.NextSteps.BodyMarkdown.Should().Contain(claim.Offer.Institution.ShortName).And.NotContain("{{");
        email.Data!.Html.Should().Contain(claim.ClaimNumber);
        email.Data.Subject.Should().NotBeNullOrWhiteSpace();
        System.Text.Encoding.Latin1.GetString(receipt.Data!.Content).Should().StartWith("%PDF-1.4").And.Contain(claim.ClaimNumber).And.EndWith("%%EOF\n");
        receipt.Data.ContentType.Should().Be("application/pdf");
    }

    [Fact]
    public async Task A_draft_has_no_confirmation_and_another_student_cannot_see_one()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var other = await _host.Query(db => db.Students.Where(x => x.Id != maya).Select(x => x.Id).FirstAsync());
        var draft = await StartAsync(maya, (await OfferSlugsAsync(maya))[0]);

        (await As(maya, s => s.GetConfirmationAsync(draft.ClaimNumber, default))).ErrorCode.Should().Be("CLAIM_NOT_SUBMITTED");
        (await As(other, s => s.GetConfirmationAsync(draft.ClaimNumber, default))).ErrorCode.Should().Be("NOT_FOUND");
        (await As(other, s => s.GetReceiptAsync(draft.ClaimNumber, default))).Success.Should().BeFalse();
    }

    [Fact]
    public async Task Withdrawing_needs_a_reason_frees_the_offer_and_lets_the_student_start_again()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var claim = await SubmittedClaimAsync(maya, slugs[0]);

        (await As(maya, s => s.WithdrawAsync(claim.ClaimNumber, new WithdrawRequest(" "), default))).Errors.Should().ContainKey("reasonCode");
        var withdrawn = await As(maya, s => s.WithdrawAsync(claim.ClaimNumber, new WithdrawRequest("CHANGED_MIND"), default));

        withdrawn.Data!.Status.Should().Be(ClaimStatus.Withdrawn);
        (await _host.Query(db => db.Offers.Where(o => o.StudentId == maya && o.Institution.Slug == slugs[0]).Select(o => o.Status).SingleAsync())).Should().Be(OfferStatus.Available);
        (await _host.Query(db => db.Claims.Where(c => c.ClaimNumber == claim.ClaimNumber).Select(c => c.WithdrawReasonCode).SingleAsync())).Should().Be("CHANGED_MIND");
        (await _host.Query(db => db.ClaimEvents.CountAsync(e => e.StudentId == maya && e.EventType == ClaimEventType.ClaimWithdrawn))).Should().Be(1);
        (await As(maya, s => s.WithdrawAsync(claim.ClaimNumber, new WithdrawRequest("AGAIN"), default))).ErrorCode.Should().Be("CLAIM_NOT_WITHDRAWABLE");
        (await As(maya, s => s.StartAsync(new StartClaimRequest(slugs[1]), default))).Success.Should().BeTrue();
    }

    [Fact]
    public async Task With_withdrawal_turned_off_a_student_cannot_withdraw_and_the_claim_stays()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var claim = await SubmittedClaimAsync(maya, slugs[0]);
        await _host.Query(async db =>
        {
            (await db.ProgramSettings.SingleAsync()).AllowWithdrawal = false;
            return await db.SaveChangesAsync();
        });

        // The portal is told first, so it hides the button; the call is refused anyway.
        var options = (await As(maya, s => s.GetAsync(claim.ClaimNumber, default))).Data!.ChangeOptions!;
        options.CanWithdraw.Should().BeFalse();
        options.CanChangeSelection.Should().BeTrue();
        options.UnavailableReason.Should().BeNull();

        var refused = await As(maya, s => s.WithdrawAsync(claim.ClaimNumber, new WithdrawRequest("CHANGED_MIND"), default));

        refused.ErrorCode.Should().Be(ErrorCodes.ClaimWithdrawNotAllowed);
        (await _host.Query(db => db.Claims.Where(c => c.ClaimNumber == claim.ClaimNumber).Select(c => c.Status).SingleAsync())).Should().Be(ClaimStatus.Submitted);
    }

    [Fact]
    public async Task With_claiming_again_turned_off_a_student_who_withdrew_cannot_start_a_new_claim()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var claim = await SubmittedClaimAsync(maya, slugs[0]);
        await _host.Query(async db =>
        {
            (await db.ProgramSettings.SingleAsync()).AllowClaimAfterWithdrawal = false;
            return await db.SaveChangesAsync();
        });
        (await As(maya, s => s.WithdrawAsync(claim.ClaimNumber, new WithdrawRequest("CHANGED_MIND"), default))).Success.Should().BeTrue();

        var refused = await As(maya, s => s.StartAsync(new StartClaimRequest(slugs[1]), default));

        refused.ErrorCode.Should().Be(ErrorCodes.ClaimAfterWithdrawalNotAllowed);
        ClaimRules.ClaimAgainBlocked(allowClaimAfterWithdrawal: false, hasOpenClaim: false, hasWithdrawnClaim: true).Should().BeTrue();
        ClaimRules.ClaimAgainBlocked(allowClaimAfterWithdrawal: false, hasOpenClaim: true, hasWithdrawnClaim: true).Should().BeFalse();
        ClaimRules.ClaimAgainBlocked(allowClaimAfterWithdrawal: true, hasOpenClaim: false, hasWithdrawnClaim: true).Should().BeFalse();
    }

    [Fact]
    public async Task A_claim_cannot_be_withdrawn_after_the_change_selection_deadline_or_while_it_is_a_draft()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var draft = await StartAsync(maya, slugs[0]);
        (await As(maya, s => s.WithdrawAsync(draft.ClaimNumber, new WithdrawRequest("X"), default))).ErrorCode.Should().Be("CLAIM_NOT_WITHDRAWABLE");
        await As(maya, s => s.DiscardAsync(draft.ClaimNumber, default));
        var claim = await SubmittedClaimAsync(maya, slugs[0]);

        var late = await As(maya, s => s.WithdrawAsync(claim.ClaimNumber, new WithdrawRequest("X"), default), WindowClosed);

        late.ErrorCode.Should().Be("CLAIM_CHANGE_DEADLINE_PASSED");
        var options = (await As(maya, s => s.GetAsync(claim.ClaimNumber, default), WindowClosed)).Data!.ChangeOptions!;
        options.CanWithdraw.Should().BeFalse();
        options.CanChangeSelection.Should().BeFalse();
        options.UnavailableReason.Should().Be(ErrorCodes.ClaimChangeDeadlinePassed);
    }

    [Fact]
    public async Task Changing_selection_withdraws_the_claim_and_starts_a_draft_at_the_new_college()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var claim = await SubmittedClaimAsync(maya, slugs[0]);

        (await As(maya, s => s.ChangeSelectionAsync(claim.ClaimNumber, new ChangeSelectionRequest("BETTER_FIT", slugs[0]), default))).ErrorCode.Should().Be("OFFER_NOT_CLAIMABLE");
        var changed = await As(maya, s => s.ChangeSelectionAsync(claim.ClaimNumber, new ChangeSelectionRequest("BETTER_FIT", slugs[1]), default));

        changed.Success.Should().BeTrue(changed.Message);
        changed.Data!.Status.Should().Be(ClaimStatus.Draft);
        changed.Data.Offer.Slug.Should().Be(slugs[1]);
        changed.Data.ClaimNumber.Should().NotBe(claim.ClaimNumber);
        (await _host.Query(db => db.Claims.Where(c => c.ClaimNumber == claim.ClaimNumber).Select(c => c.Status).SingleAsync())).Should().Be(ClaimStatus.Withdrawn);
        (await _host.Query(db => db.ClaimEvents.CountAsync(e => e.StudentId == maya && e.EventType == ClaimEventType.SelectionChanged))).Should().Be(1);
    }

    // ---------- Program Settings "Active claims per student": Only one (1), a custom number, or Many (null) ----------

    private static readonly ClaimStatus[] HeldStatuses = [ClaimStatus.Submitted, ClaimStatus.Delivered, ClaimStatus.Acknowledged];

    private Task SetClaimLimitAsync(int? limit) =>
        _host.Query(async db =>
        {
            (await db.ProgramSettings.SingleAsync()).MaxActiveClaims = limit;
            return await db.SaveChangesAsync();
        });

    private Task<int> HeldClaimsAsync(Guid studentId) =>
        _host.Query(db => db.Claims.CountAsync(c => c.StudentId == studentId && HeldStatuses.Contains(c.Status)));

    [Fact]
    public async Task With_a_custom_limit_a_student_holds_up_to_that_many_claims_and_no_more()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        await SetClaimLimitAsync(2);

        await SubmittedClaimAsync(maya, slugs[0]);
        await SubmittedClaimAsync(maya, slugs[1]);

        (await HeldClaimsAsync(maya)).Should().Be(2);
        var third = await As(maya, s => s.StartAsync(new StartClaimRequest(slugs[2]), default));
        third.ErrorCode.Should().Be("CLAIM_ACTIVE_EXISTS");
        third.Message.Should().Contain("2 claimed spots");
    }

    [Fact]
    public async Task With_no_limit_a_student_can_claim_more_colleges_but_never_the_same_college_twice()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        await SetClaimLimitAsync(null);

        foreach (var slug in slugs.Take(3)) await SubmittedClaimAsync(maya, slug);

        (await HeldClaimsAsync(maya)).Should().Be(3);
        (await As(maya, s => s.StartAsync(new StartClaimRequest(slugs[0]), default))).ErrorCode.Should().Be("CLAIM_ACTIVE_EXISTS");
    }

    [Fact]
    public async Task With_more_than_one_claim_allowed_there_is_still_one_claim_in_progress_and_a_change_never_lands_on_a_held_college()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        await SetClaimLimitAsync(3);
        var held = await SubmittedClaimAsync(maya, slugs[0]);
        var draft = await StartAsync(maya, slugs[1]);

        // A second draft needs the first one discarded, and a change would start a second draft, so it waits too.
        (await As(maya, s => s.StartAsync(new StartClaimRequest(slugs[2]), default))).ErrorCode.Should().Be(ErrorCodes.ClaimDraftExists);
        (await As(maya, s => s.ChangeSelectionAsync(held.ClaimNumber, new ChangeSelectionRequest("BETTER_FIT", slugs[2]), default)))
            .ErrorCode.Should().Be(ErrorCodes.ClaimDraftExists);
        (await _host.Query(db => db.Claims.Where(c => c.ClaimNumber == held.ClaimNumber).Select(c => c.Status).SingleAsync())).Should().BeOneOf(HeldStatuses);

        // Once the second college is claimed too, the first cannot be changed over to it.
        await CompleteAllStepsAsync(maya, draft, await LegalNameAsync(maya));
        (await As(maya, s => s.SubmitAsync(draft.ClaimNumber, default))).Success.Should().BeTrue();
        (await As(maya, s => s.ChangeSelectionAsync(held.ClaimNumber, new ChangeSelectionRequest("BETTER_FIT", slugs[1]), default)))
            .ErrorCode.Should().Be("OFFER_NOT_CLAIMABLE");
        (await HeldClaimsAsync(maya)).Should().Be(2);
    }

    [Fact]
    public async Task Lowering_the_limit_keeps_the_claims_a_student_holds_and_blocks_new_ones()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        await SetClaimLimitAsync(null);
        await SubmittedClaimAsync(maya, slugs[0]);
        var draft = await StartAsync(maya, slugs[1]);
        await CompleteAllStepsAsync(maya, draft, await LegalNameAsync(maya));

        await SetClaimLimitAsync(1);

        var submit = await As(maya, s => s.SubmitAsync(draft.ClaimNumber, default));
        submit.ErrorCode.Should().Be("CLAIM_ACTIVE_EXISTS");
        ((IReadOnlyList<ClaimBlockerDto>)submit.ErrorData!).Select(b => b.Code).Should().Equal("CLAIM_ACTIVE_EXISTS");
        (await HeldClaimsAsync(maya)).Should().Be(1);
    }

    // ---------- the console Claims pages: DHE sees all, a college sees its own (E19 delivery is deferred) ----------

    private async Task<T> Console<T>(FakeCurrentUser user, Func<IConsoleClaimService, Task<T>> act, DateTime? now = null)
    {
        _host.Db.CurrentUser = user;
        ((FakeClock)_host.Db.Clock).UtcNow = now ?? WindowOpen.AddHours(1);
        await using var context = _host.Db.NewContext();
        return await act(ClaimServices.ConsoleClaims(context, user, _host.Db.Clock, _host.Db.AuditContext, _sender));
    }

    private static FakeCurrentUser CollegeUser(Guid institutionId)
    {
        var user = FakeCurrentUser.Staff("college.user", RoleConstants.InstitutionUser);
        user.InstitutionId = institutionId;
        user.ActorType = ActorType.Institution;
        return user;
    }

    private Task<Guid> InstitutionIdAsync(string slug) => _host.Query(db => db.Institutions.Where(i => i.Slug == slug).Select(i => i.Id).SingleAsync());

    [Fact]
    public async Task Staff_see_every_submitted_claim_and_a_college_only_its_own()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var claim = await SubmittedClaimAsync(maya, slugs[0]);

        var staff = (await Console(FakeCurrentUser.Staff("luis"), s => s.GetPageAsync(new GridQuery(), default))).Data!;
        var own = (await Console(CollegeUser(await InstitutionIdAsync(slugs[0])), s => s.GetPageAsync(new GridQuery(), default))).Data!;
        var other = (await Console(CollegeUser(await InstitutionIdAsync(slugs[1])), s => s.GetPageAsync(new GridQuery(), default))).Data!;

        staff.Items.Select(r => r.ClaimNumber).Should().Equal(claim.ClaimNumber);
        staff.Items[0].StudentName.Should().Be("Santos, Maya");
        own.Items.Select(r => r.ClaimNumber).Should().Equal(claim.ClaimNumber);
        other.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task A_college_cannot_open_or_acknowledge_another_colleges_claim()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var claim = await SubmittedClaimAsync(maya, slugs[0]);
        var elsewhere = CollegeUser(await InstitutionIdAsync(slugs[1]));

        (await Console(elsewhere, s => s.GetAsync(claim.ClaimNumber, default))).ErrorCode.Should().Be("NOT_FOUND");
        (await Console(elsewhere, s => s.AcknowledgeAsync(claim.ClaimNumber, default))).ErrorCode.Should().Be("NOT_FOUND");
        (await _host.Query(db => db.Claims.Where(c => c.ClaimNumber == claim.ClaimNumber).Select(c => c.Status).SingleAsync())).Should().Be(ClaimStatus.Submitted);
    }

    [Fact]
    public async Task Staff_can_read_a_claim_but_only_its_college_acknowledges_it()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var claim = await SubmittedClaimAsync(maya, slugs[0]);
        var college = CollegeUser(await InstitutionIdAsync(slugs[0]));

        var asStaff = await Console(FakeCurrentUser.Staff("luis"), s => s.GetAsync(claim.ClaimNumber, default));
        var asCollege = await Console(college, s => s.GetAsync(claim.ClaimNumber, default));

        asStaff.Data!.Student.StudentId.Should().NotBeNull();
        asStaff.Data.CanAcknowledge.Should().BeFalse();
        asCollege.Data!.Student.StudentId.Should().BeNull();
        asCollege.Data.CanAcknowledge.Should().BeTrue();
        asCollege.Data.Acknowledgments.Should().NotBeEmpty();
        asCollege.Data.CollegeAnswers.Should().Contain(a => a.Answer == "No");
        (await Console(FakeCurrentUser.Staff("luis"), s => s.AcknowledgeAsync(claim.ClaimNumber, default))).ErrorCode.Should().Be("FORBIDDEN");
    }

    [Fact]
    public async Task Acknowledging_tells_the_student_and_moves_the_tracker_once()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var claim = await SubmittedClaimAsync(maya, slugs[0]);
        var college = CollegeUser(await InstitutionIdAsync(slugs[0]));

        var done = await Console(college, s => s.AcknowledgeAsync(claim.ClaimNumber, default));

        done.Success.Should().BeTrue(done.Message);
        done.Data!.Status.Should().Be(ClaimStatus.Acknowledged);
        done.Data.AcknowledgedAt.Should().NotBeNull();
        done.Data.CanAcknowledge.Should().BeFalse();
        (await _host.Query(db => db.ClaimEvents.CountAsync(e => e.StudentId == maya && e.EventType == ClaimEventType.Acknowledged))).Should().Be(1);
        (await _host.Query(db => db.Notifications.CountAsync(n => n.StudentId == maya && n.Title.Contains("has your claim")))).Should().Be(1);

        var tracker = (await As(maya, s => s.GetConfirmationAsync(claim.ClaimNumber, default))).Data!.Tracker!;
        tracker.Steps.Select(s => s.State).Should().Equal("done", "done", "done");

        (await Console(college, s => s.AcknowledgeAsync(claim.ClaimNumber, default))).ErrorCode.Should().Be("CLAIM_NOT_ACKNOWLEDGEABLE");
    }

    [Fact]
    public async Task A_withdrawn_claim_cannot_be_acknowledged_and_a_draft_is_not_visible()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var draft = await StartAsync(maya, slugs[0]);
        var college = CollegeUser(await InstitutionIdAsync(slugs[0]));
        (await Console(college, s => s.GetAsync(draft.ClaimNumber, default))).ErrorCode.Should().Be("NOT_FOUND");
        await As(maya, s => s.DiscardAsync(draft.ClaimNumber, default));
        var claim = await SubmittedClaimAsync(maya, slugs[0]);
        await As(maya, s => s.WithdrawAsync(claim.ClaimNumber, new WithdrawRequest("CHANGED_MIND"), default));

        var result = await Console(college, s => s.AcknowledgeAsync(claim.ClaimNumber, default));

        result.ErrorCode.Should().Be("CLAIM_NOT_ACKNOWLEDGEABLE");
    }

    // ---------- guardians: secure link, consent, and the submit gate (E21, E22) ----------

    private async Task<T> AsStudent<T>(Guid studentId, Func<GuardianAccessService, Task<T>> act, DateTime? now = null)
    {
        var user = FakeCurrentUser.Student(studentId);
        _host.Db.CurrentUser = user;
        ((FakeClock)_host.Db.Clock).UtcNow = now ?? WindowOpen;
        await using var context = _host.Db.NewContext();
        return await act(new GuardianAccessService(
            new GuardianRepository(context), new ClaimRepository(context), new UnitOfWork(context), user, _host.Db.Clock,
            Options.Create(new AppLinkSettings { PortalUrl = ClaimServices.PortalUrl, ConsoleUrl = "https://console.example.test" }),
            ClaimServices.Emails(context, _mail), new EmailComposer(new ContentRepository(context))));
    }

    /// <summary>A guardian with a family session (no account): the same service the controller calls.</summary>
    private async Task<T> AsFamily<T>(Guid accessId, Func<FamilyService, Task<T>> act, DateTime? now = null)
    {
        var (guardianId, studentId) = await _host.Query(async db =>
        {
            var access = await db.GuardianAccesses.SingleAsync(a => a.Id == accessId);
            return (access.GuardianId!.Value, access.StudentId);
        });
        var user = new FakeCurrentUser
        {
            IsAuthenticated = true, Roles = [RoleConstants.Guardian], App = AppNames.Family, ActorType = ActorType.Guardian,
            GuardianId = guardianId, GuardianAccessId = accessId, StudentId = studentId, ActorId = $"guardian:{guardianId}",
        };
        _host.Db.CurrentUser = user;
        ((FakeClock)_host.Db.Clock).UtcNow = now ?? WindowOpen;
        await using var context = _host.Db.NewContext();
        return await act(new FamilyService(new GuardianRepository(context), new ClaimRepository(context), new OfferRepository(context), new UnitOfWork(context), user, _host.Db.Clock));
    }

    /// <summary>The link opens before any session exists, so it runs as nobody.</summary>
    private async Task<T> Anonymously<T>(Func<FamilyService, Task<T>> act, DateTime? now = null)
    {
        var user = new FakeCurrentUser();
        _host.Db.CurrentUser = user;
        ((FakeClock)_host.Db.Clock).UtcNow = now ?? WindowOpen;
        await using var context = _host.Db.NewContext();
        return await act(new FamilyService(new GuardianRepository(context), new ClaimRepository(context), new OfferRepository(context), new UnitOfWork(context), user, _host.Db.Clock));
    }

    private readonly MyMassFuture.Application.Tests.Auth.RecordingEmailSender _mail = new();

    /// <summary>The secure link only travels by email, so the tests read its token from the last message sent.</summary>
    private string LastLink() =>
        System.Text.RegularExpressions.Regex.Match(_mail.Sent[^1].HtmlBody, "href=\"([^\"]*/family/open/[^\"]+)\"").Groups[1].Value;

    private string LastToken()
    {
        var link = LastLink();
        return link[(link.LastIndexOf('/') + 1)..];
    }

    private async Task<GuardianAccessDto> InviteAsync(Guid studentId, string email = "tia@example.org", bool offers = true, bool claim = true)
    {
        var result = await AsStudent(studentId, s => s.InviteAsync(new InviteGuardianRequest("Tia", "Santos", email, "Aunt", offers, claim, true), default));
        result.Success.Should().BeTrue(result.Message);
        return result.Data!;
    }

    /// <summary>An under-18 student's draft with every step done, ready to submit once a guardian consents.</summary>
    private async Task<ClaimDto> MinorDraftAsync(Guid studentId, string slug)
    {
        var claim = await StartAsync(studentId, slug);
        await CompleteAllStepsAsync(studentId, claim, await LegalNameAsync(studentId));
        return claim;
    }

    [Fact]
    public async Task An_invite_emails_its_link_to_the_guardian_and_the_server_keeps_only_a_hash()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");

        var invite = await InviteAsync(maya);

        var mail = _mail.Sent.Should().ContainSingle().Subject;
        mail.To.Should().Be("tia@example.org");
        LastLink().Should().StartWith($"{ClaimServices.PortalUrl}/family/open/");
        invite.Status.Should().Be(GuardianAccessStatus.Invited);
        var token = LastToken();
        var stored = await _host.Query(db => db.GuardianAccesses.Where(a => a.Id == invite.Id).Select(a => a.InviteTokenHash).SingleAsync());
        stored.Should().Be(MyMassFuture.Application.Common.SecureToken.Hash(token)).And.NotContain(token);
        typeof(GuardianAccessDto).GetProperty("Link").Should().BeNull("the link is only ever emailed");
        (await AsStudent(maya, s => s.InviteAsync(new InviteGuardianRequest("Tia", "Santos", "tia@example.org", "Aunt", true, true, true), default))).ErrorCode.Should().Be("GUARDIAN_INVITE_EXISTS");
    }

    [Fact]
    public async Task A_link_opens_a_session_and_a_new_link_kills_the_old_one()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var invite = await InviteAsync(maya);
        var first = LastToken();

        var opened = await Anonymously(s => s.OpenAsync(first, default));
        var again = await Anonymously(s => s.OpenAsync(first, default));

        opened.Success.Should().BeTrue(opened.Message);
        opened.Data!.Session.StudentFirstName.Should().Be("Maya");
        again.Success.Should().BeTrue("the link is reusable until it expires");
        var row = await _host.Query(db => db.GuardianAccesses.SingleAsync(a => a.Id == invite.Id));
        row.Status.Should().Be(GuardianAccessStatus.Active);
        row.LastOpenedAt.Should().Be(WindowOpen);

        (await AsStudent(maya, s => s.ResendAsync(invite.Id, default))).Success.Should().BeTrue();
        var renewed = LastToken();
        renewed.Should().NotBe(first);
        (await Anonymously(s => s.OpenAsync(first, default))).ErrorCode.Should().Be("FAMILY_LINK_INVALID");
        (await Anonymously(s => s.OpenAsync(renewed, default))).Success.Should().BeTrue();

        // Unknown, empty, expired and revoked all read the same.
        (await Anonymously(s => s.OpenAsync("not-a-token", default))).ErrorCode.Should().Be("FAMILY_LINK_INVALID");
        (await Anonymously(s => s.OpenAsync("", default))).ErrorCode.Should().Be("FAMILY_LINK_INVALID");
        (await Anonymously(s => s.OpenAsync(renewed, default), WindowOpen.AddDays(60))).ErrorCode.Should().Be("FAMILY_LINK_INVALID");
        await AsStudent(maya, s => s.RevokeAsync(invite.Id, default));
        (await Anonymously(s => s.OpenAsync(renewed, default))).ErrorCode.Should().Be("FAMILY_LINK_INVALID");
    }

    [Fact]
    public async Task A_revoked_or_expired_invitation_stops_the_session_on_the_next_request()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var invite = await InviteAsync(maya);

        (await AsFamily(invite.Id, s => s.MeAsync(default))).Success.Should().BeTrue();
        (await AsFamily(invite.Id, s => s.MeAsync(default), WindowOpen.AddDays(60))).ErrorCode.Should().Be("FAMILY_ACCESS_ENDED");
        await AsStudent(maya, s => s.RevokeAsync(invite.Id, default));

        (await AsFamily(invite.Id, s => s.MeAsync(default))).ErrorCode.Should().Be("FAMILY_ACCESS_ENDED");
    }

    [Fact]
    public async Task The_plan_shows_only_what_the_student_shared()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var all = await InviteAsync(maya, "all@example.org");
        var none = await InviteAsync(maya, "none@example.org", offers: false, claim: false);
        await MinorDraftAsync(maya, slugs[0]);

        var shared = (await AsFamily(all.Id, s => s.PlanAsync(maya, default))).Data!;
        var hidden = (await AsFamily(none.Id, s => s.PlanAsync(maya, default))).Data!;

        shared.Offers.Should().NotBeNullOrEmpty();
        hidden.Offers.Should().BeNull();
        hidden.Claim.Should().BeNull();
        hidden.Tracker.Should().BeNull();
        (await AsFamily(all.Id, s => s.PlanAsync(Guid.NewGuid(), default))).ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task An_under_18_student_submits_only_after_a_guardian_consents()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var invite = await InviteAsync(maya);
        var claim = await MinorDraftAsync(maya, slugs[0]);

        (await As(maya, s => s.SubmitAsync(claim.ClaimNumber, default))).ErrorCode.Should().Be("CLAIM_GUARDIAN_CONSENT_REQUIRED");
        var ask = await AsStudent(maya, s => s.AskConsentAsync(claim.ClaimNumber, new AskConsentRequest(invite.Id), default));
        ask.Success.Should().BeTrue(ask.Message);
        (await As(maya, s => s.GetAsync(claim.ClaimNumber, default))).Data!.GuardianConsent.Status.Should().Be(GuardianConsentStatus.Requested);
        (await As(maya, s => s.SubmitAsync(claim.ClaimNumber, default))).ErrorCode.Should().Be("CLAIM_GUARDIAN_CONSENT_REQUIRED");

        var consent = (await AsFamily(invite.Id, s => s.GetConsentAsync(claim.ClaimNumber, default))).Data!;
        consent.Status.Should().Be("Requested");
        (await AsFamily(invite.Id, s => s.GrantAsync(claim.ClaimNumber, new GiveConsentRequest(consent.Consent.Code, consent.Consent.Version, false, "Tia Santos"), null, default))).Success.Should().BeFalse();
        (await AsFamily(invite.Id, s => s.GrantAsync(claim.ClaimNumber, new GiveConsentRequest(consent.Consent.Code, consent.Consent.Version, true, " "), null, default))).Success.Should().BeFalse();
        var granted = await AsFamily(invite.Id, s => s.GrantAsync(claim.ClaimNumber, new GiveConsentRequest(consent.Consent.Code, consent.Consent.Version, true, "Tia Santos"), "test-browser", default));

        granted.Success.Should().BeTrue(granted.Message);
        granted.Data!.Status.Should().Be("Given");
        var request = await _host.Query(db => db.ConsentRequests.SingleAsync());
        request.Status.Should().Be(ConsentRequestStatus.Granted);
        request.TypedName.Should().Be("Tia Santos");
        request.UserAgent.Should().Be("test-browser");
        (await _host.Query(db => db.ClaimConsents.CountAsync(c => c.GrantedBy == ConsentParty.Guardian && c.GuardianId != null))).Should().Be(1);
        (await _host.Query(db => db.Notifications.CountAsync(n => n.StudentId == maya && n.Title.Contains("gave consent")))).Should().Be(1);

        var submitted = await As(maya, s => s.SubmitAsync(claim.ClaimNumber, default));
        submitted.Success.Should().BeTrue(submitted.Message);
        (await AsFamily(invite.Id, s => s.GrantAsync(claim.ClaimNumber, new GiveConsentRequest(consent.Consent.Code, consent.Consent.Version, true, "Tia Santos"), null, default))).ErrorCode.Should().Be("CONSENT_CLOSED");
    }

    [Fact]
    public async Task A_declined_request_does_not_unblock_and_asking_again_replaces_the_old_link()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var invite = await InviteAsync(maya);
        var claim = await MinorDraftAsync(maya, slugs[0]);
        var ask = (await AsStudent(maya, s => s.AskConsentAsync(claim.ClaimNumber, new AskConsentRequest(invite.Id), default))).Data!;
        var askedToken = LastToken();
        var renewed = (await AsStudent(maya, s => s.AskConsentAsync(claim.ClaimNumber, new AskConsentRequest(invite.Id), default))).Data!;
        var renewedToken = LastToken();

        renewed.Id.Should().Be(ask.Id, "there is one open request per claim and guardian");
        (await Anonymously(s => s.OpenAsync(askedToken, default))).ErrorCode.Should().Be("FAMILY_LINK_INVALID");
        (await Anonymously(s => s.OpenAsync(renewedToken, default))).Data!.Session.ConsentClaimNumber.Should().Be(claim.ClaimNumber);

        (await AsFamily(invite.Id, s => s.DeclineAsync(claim.ClaimNumber, new DeclineConsentRequest(null), null, default))).Success.Should().BeTrue();
        (await As(maya, s => s.GetAsync(claim.ClaimNumber, default))).Data!.GuardianConsent.Status.Should().Be(GuardianConsentStatus.Declined);
        (await As(maya, s => s.SubmitAsync(claim.ClaimNumber, default))).ErrorCode.Should().Be("CLAIM_GUARDIAN_CONSENT_REQUIRED");
        (await AsFamily(invite.Id, s => s.DeclineAsync(claim.ClaimNumber, new DeclineConsentRequest(null), null, default))).ErrorCode.Should().Be("CONSENT_CLOSED");

        var again = await AsStudent(maya, s => s.AskConsentAsync(claim.ClaimNumber, new AskConsentRequest(invite.Id), default));
        again.Success.Should().BeTrue();
        again.Data!.Id.Should().NotBe(ask.Id, "a closed request is never reopened");
        (await _host.Query(db => db.ConsentRequests.CountAsync(r => r.Status == ConsentRequestStatus.Requested))).Should().Be(1);
    }

    [Fact]
    public async Task Consent_covers_one_claim_only_and_an_adult_or_submitted_claim_cannot_ask()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var invite = await InviteAsync(maya);
        var first = await MinorDraftAsync(maya, slugs[0]);
        await AsStudent(maya, s => s.AskConsentAsync(first.ClaimNumber, new AskConsentRequest(invite.Id), default));
        var consent = (await AsFamily(invite.Id, s => s.GetConsentAsync(first.ClaimNumber, default))).Data!;
        await AsFamily(invite.Id, s => s.GrantAsync(first.ClaimNumber, new GiveConsentRequest(consent.Consent.Code, consent.Consent.Version, true, "Tia Santos"), null, default));
        (await As(maya, s => s.SubmitAsync(first.ClaimNumber, default))).Success.Should().BeTrue();
        (await AsStudent(maya, s => s.AskConsentAsync(first.ClaimNumber, new AskConsentRequest(invite.Id), default))).ErrorCode.Should().Be("CLAIM_NOT_DRAFT");

        await As(maya, s => s.ChangeSelectionAsync(first.ClaimNumber, new ChangeSelectionRequest("BETTER_FIT", slugs[1]), default));
        var second = (await As(maya, s => s.GetCurrentAsync(default))).Data!;
        await CompleteAllStepsAsync(maya, second, await LegalNameAsync(maya));

        (await As(maya, s => s.SubmitAsync(second.ClaimNumber, default))).ErrorCode.Should().Be("CLAIM_GUARDIAN_CONSENT_REQUIRED");
        (await AsFamily(invite.Id, s => s.GetConsentAsync(second.ClaimNumber, default))).ErrorCode.Should().Be("NOT_FOUND");

        await MakeAdultAsync(maya);
        (await AsStudent(maya, s => s.AskConsentAsync(second.ClaimNumber, new AskConsentRequest(invite.Id), default))).ErrorCode.Should().Be("CONSENT_NOT_REQUIRED");
    }

    [Fact]
    public async Task Revoking_a_guardian_closes_the_request_waiting_on_them()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var invite = await InviteAsync(maya);
        var claim = await MinorDraftAsync(maya, slugs[0]);
        await AsStudent(maya, s => s.AskConsentAsync(claim.ClaimNumber, new AskConsentRequest(invite.Id), default));
        var askedToken = LastToken();

        await AsStudent(maya, s => s.RevokeAsync(invite.Id, default));

        (await _host.Query(db => db.ConsentRequests.Select(r => r.Status).SingleAsync())).Should().Be(ConsentRequestStatus.Cancelled);
        (await Anonymously(s => s.OpenAsync(askedToken, default))).ErrorCode.Should().Be("FAMILY_LINK_INVALID");
        (await AsStudent(maya, s => s.AskConsentAsync(claim.ClaimNumber, new AskConsentRequest(invite.Id), default))).ErrorCode.Should().Be("GUARDIAN_NOT_AVAILABLE");
    }

    [Fact]
    public async Task A_student_with_no_guardian_adds_one_and_asks_for_consent_with_a_single_combined_email()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var claim = await MinorDraftAsync(maya, slugs[0]);
        (await As(maya, s => s.GetAsync(claim.ClaimNumber, default))).Data!.GuardianConsent.Status.Should().Be(GuardianConsentStatus.NeedGuardian);

        var ask = await AsStudent(maya, s => s.InviteAndAskConsentAsync(claim.ClaimNumber, new InviteAndAskConsentRequest("Tia", "Santos", "tia@example.org", "Aunt"), default));

        ask.Success.Should().BeTrue(ask.Message);
        ask.Data!.Status.Should().Be(ConsentRequestStatus.Requested);
        var mail = _mail.Sent.Should().ContainSingle("the invite and the consent request travel in one email").Subject;
        mail.To.Should().Be("tia@example.org");
        mail.HtmlBody.Should().Contain("Register");
        (await As(maya, s => s.GetAsync(claim.ClaimNumber, default))).Data!.GuardianConsent.Status.Should().Be(GuardianConsentStatus.Requested);

        // The link registers the guardian and lands on the consent page for this claim.
        var opened = await Anonymously(s => s.OpenAsync(LastToken(), default));
        opened.Success.Should().BeTrue(opened.Message);
        opened.Data!.Session.ConsentClaimNumber.Should().Be(claim.ClaimNumber);
        opened.Data.Session.JustRegistered.Should().BeTrue("the first open of the combined link registers them");
        (await _host.Query(db => db.GuardianAccesses.Select(a => a.Status).SingleAsync())).Should().Be(GuardianAccessStatus.Active);

        // The guardian sees which college the student is claiming, even though the claim is still a draft.
        var accessId = ask.Data.GuardianAccessId;
        var plan = (await AsFamily(accessId, s => s.PlanAsync(maya, default))).Data!;
        plan.Claim.Should().NotBeNull();
        plan.Claim!.Status.Should().Be(ClaimStatus.Draft);
        plan.Claim.InstitutionShortName.Should().NotBeNullOrWhiteSpace();
        plan.ConsentRequests.Should().ContainSingle().Which.Status.Should().Be("Requested");
    }

    [Fact]
    public async Task Adding_a_guardian_from_the_claim_checks_the_fields_and_saves_nothing_when_they_are_wrong()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var claim = await MinorDraftAsync(maya, slugs[0]);

        var bad = await AsStudent(maya, s => s.InviteAndAskConsentAsync(claim.ClaimNumber, new InviteAndAskConsentRequest("", "Santos", "not-an-email", ""), default));

        bad.Success.Should().BeFalse();
        bad.Errors!.Keys.Should().Contain(["firstName", "inviteEmail", "relationshipCode"]);
        _mail.Sent.Should().BeEmpty();
        (await _host.Query(db => db.GuardianAccesses.CountAsync())).Should().Be(0);
        (await AsStudent(maya, s => s.InviteAndAskConsentAsync("NO-SUCH-CLAIM", new InviteAndAskConsentRequest("Tia", "Santos", "tia@example.org", "Aunt"), default))).ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task Adding_the_same_guardian_again_reuses_the_invitation_and_an_adult_is_never_asked()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var claim = await MinorDraftAsync(maya, slugs[0]);
        var request = new InviteAndAskConsentRequest("Tia", "Santos", "tia@example.org", "Aunt");

        (await AsStudent(maya, s => s.InviteAndAskConsentAsync(claim.ClaimNumber, request, default))).Success.Should().BeTrue();
        var firstToken = LastToken();
        (await AsStudent(maya, s => s.InviteAndAskConsentAsync(claim.ClaimNumber, request, default))).Success.Should().BeTrue();

        (await _host.Query(db => db.GuardianAccesses.CountAsync())).Should().Be(1);
        (await _host.Query(db => db.ConsentRequests.CountAsync())).Should().Be(1);
        (await Anonymously(s => s.OpenAsync(firstToken, default))).ErrorCode.Should().Be("FAMILY_LINK_INVALID", "asking again renews the link");

        await MakeAdultAsync(maya);
        var adult = await AsStudent(maya, s => s.InviteAndAskConsentAsync(claim.ClaimNumber, new InviteAndAskConsentRequest("Sam", "Lee", "sam@example.org", "Parent"), default));
        adult.ErrorCode.Should().Be("CONSENT_NOT_REQUIRED");
        (await _host.Query(db => db.GuardianAccesses.CountAsync())).Should().Be(1);
    }

    // ---------- withdraw on behalf (Student 360, Program Administrator only) ----------

    private const string StaffReason = "The student asked DHE by phone to withdraw the claim.";

    private Task<string> WithdrawReasonCodeAsync() =>
        _host.Query(db => db.LookupValues
            .Where(v => v.IsActive && v.LookupCategory.Code == "WithdrawReason")
            .OrderBy(v => v.SortOrder).Select(v => v.Code).FirstAsync());

    private async Task<Guid> AddChannelAsync(string slug)
    {
        var institutionId = await InstitutionIdAsync(slug);
        await _host.Query(async db =>
        {
            db.InstitutionChannels.Add(new InstitutionChannel
            {
                InstitutionId = institutionId, ChannelType = ChannelType.RestApi, EndpointUrl = "https://college.example.test/intents", SecretName = "college-key",
            });
            await db.SaveChangesAsync();
            return 0;
        });
        return institutionId;
    }

    [Fact]
    public async Task A_program_administrator_withdraws_a_claim_for_the_student_and_the_college_is_told()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        await AddChannelAsync(slugs[0]);
        var claim = await SubmittedClaimAsync(maya, slugs[0]);
        var code = await WithdrawReasonCodeAsync();

        var result = await Console(await _host.ErinAsync(), s => s.WithdrawAsync(claim.ClaimNumber, new WithdrawOnBehalfRequest(code, StaffReason), default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Status.Should().Be(ClaimStatus.Withdrawn);
        result.Data.WithdrawReason.Should().Be(code);
        result.Data.Events.Should().Contain(e => e.Actor == ActorType.Staff && e.Summary == "DHE withdrew the claim for the student.");
        (await _host.Query(db => db.Claims.Where(c => c.ClaimNumber == claim.ClaimNumber).Select(c => c.Offer.Status).SingleAsync())).Should().Be(OfferStatus.Available);
        (await _host.Query(db => db.Notifications.AnyAsync(n => n.StudentId == maya && n.Title == $"Claim {claim.ClaimNumber} withdrawn"))).Should().BeTrue();
        (await _host.Query(db => db.Deliveries.CountAsync(d => d.Claim.ClaimNumber == claim.ClaimNumber && d.Action == DeliveryAction.Withdraw))).Should().Be(1);
        _sender.Sent.Should().HaveCount(2);
        var audit = await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == ConsoleClaimService.AuditWithdraw));
        audit.Reason.Should().Be(StaffReason);

        // The student can claim again, and the same claim cannot be withdrawn twice.
        (await As(maya, s => s.StartAsync(new StartClaimRequest(slugs[1]), default))).Success.Should().BeTrue();
        (await Console(await _host.ErinAsync(), s => s.WithdrawAsync(claim.ClaimNumber, new WithdrawOnBehalfRequest(code, StaffReason), default)))
            .ErrorCode.Should().Be(ErrorCodes.ClaimNotWithdrawable);
    }

    [Fact]
    public async Task Withdraw_on_behalf_refuses_other_roles_a_bad_reason_and_a_passed_deadline()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        var slugs = await OfferSlugsAsync(maya);
        var claim = await SubmittedClaimAsync(maya, slugs[0]);
        var code = await WithdrawReasonCodeAsync();
        var erin = await _host.ErinAsync();
        var request = new WithdrawOnBehalfRequest(code, StaffReason);

        (await Console(await _host.LuisAsync(), s => s.WithdrawAsync(claim.ClaimNumber, request, default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await Console(CollegeUser(await InstitutionIdAsync(slugs[0])), s => s.WithdrawAsync(claim.ClaimNumber, request, default)))
            .Kind.Should().Be(ServiceResultKind.NotFound);
        (await Console(erin, s => s.WithdrawAsync("DA-0000-000000", request, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await Console(erin, s => s.WithdrawAsync(claim.ClaimNumber, request with { ReasonCode = "NOT_A_REASON" }, default))).Errors.Should().ContainKey("reasonCode");
        (await Console(erin, s => s.WithdrawAsync(claim.ClaimNumber, request with { Reason = "short" }, default))).ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        (await Console(erin, s => s.WithdrawAsync(claim.ClaimNumber, request, default), WindowClosed)).ErrorCode.Should().Be(ErrorCodes.ClaimChangeDeadlinePassed);
        (await _host.Query(db => db.Claims.Where(c => c.ClaimNumber == claim.ClaimNumber).Select(c => c.Status).SingleAsync())).Should().NotBe(ClaimStatus.Withdrawn);
    }
}
