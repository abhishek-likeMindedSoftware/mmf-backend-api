using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Linking;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>Student 360 and the staff linking actions (03-business-rules.md section 1.4).</summary>
public sealed class StudentRecordServiceTests : IDisposable
{
    private const string Reason = "Student called and confirmed identity with the school counselor.";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Student_360_shows_the_header_counts_and_actions()
    {
        await _host.SeedAsync();
        var maya = await _host.StudentIdAsync("1012345678");

        var analyst = (await _host.Records(await _host.LuisAsync(), s => s.GetAsync(maya, default))).Data!;
        var readOnly = (await _host.Records(await _host.ReadOnlyAsync(), s => s.GetAsync(maya, default))).Data!;

        analyst.SasidLast4.Should().Be("5678");
        analyst.LinkStatus.Should().BeOneOf(LinkStatus.LinkedByVerification, LinkStatus.LinkedByDhe);
        analyst.Counts.Offers.Should().Be(5);
        analyst.Actions.Should().Contain(a => a.Action == StudentRecordService.ActionUnlink && !a.Allowed);
        readOnly.Actions.Where(a => a.Action != StudentRecordService.ActionViewAsStudent).Should().OnlyContain(a => !a.Allowed);
        readOnly.Actions.Should().Contain(a => a.Action == StudentRecordService.ActionViewAsStudent && a.Allowed);
        (await _host.Records(await _host.LuisAsync(), s => s.GetAsync(Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task Unlock_resets_Lin_notifies_her_and_lets_her_answer_questions_again()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var linId = await _host.StudentIdAsync("1034567890");

        var result = await _host.Records(luis, s => s.UnlockAsync(linId, new ReasonRequest(Reason), default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.LinkStatus.Should().Be(LinkStatus.NotLinked);
        (await _host.Query(db => db.LinkAttempts.CountAsync(a => a.CandidateStudentId == linId && a.Result == LinkResult.Unlocked))).Should().Be(1);
        (await _host.Query(db => db.Notifications.AnyAsync(n => n.StudentId == linId && n.Title == "Your record is unlocked"))).Should().BeTrue();
        var audit = await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == StudentRecordService.AuditUnlock && a.EntityId == linId));
        audit.Reason.Should().Be(Reason);
        (await _host.Records(luis, s => s.GetLinkingAsync(linId, default))).Data!.FailedSetCount.Should().Be(0);

        var lin = await _host.StudentAccountAsync("lin");
        var found = await _host.Linking(lin, s => s.FindRecordAsync(new FindRecordRequest("Lin", "Chen", new DateOnly(2009, 2, 20), lin.Email!), default));
        found.Data!.Result.Should().Be(FindRecordResponse.Matched);
        (await _host.Linking(lin, s => s.GetQuestionsAsync(default))).Success.Should().BeTrue();
    }

    [Fact]
    public async Task Linking_tab_shows_the_right_answer_to_every_active_identity_question()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var maya = await _host.StudentIdAsync("1012345678");
        var jordan = await _host.StudentIdAsync("1023456789");
        var record = await _host.Query(db => db.Students.Where(s => s.Id == maya)
            .Select(s => new { HighSchool = s.HighSchool.Name, s.MiddleSchoolName, s.City, s.GraduationYear })
            .SingleAsync());
        var activeCount = await _host.Query(db => db.IdentityQuestions.CountAsync(q => q.IsActive));

        var answers = (await _host.Records(luis, s => s.GetLinkingAsync(maya, default))).Data!.IdentityAnswers;
        var jordanAnswers = (await _host.Records(luis, s => s.GetLinkingAsync(jordan, default))).Data!.IdentityAnswers;

        answers.Should().HaveCount(activeCount);
        record.MiddleSchoolName.Should().NotBeNullOrWhiteSpace();
        answers.Should().Contain(a => a.Code == IdentityQuestionCodes.MiddleSchool && a.Answer == record.MiddleSchoolName && a.IsSchoolHistory);
        answers.Should().Contain(a => a.Code == IdentityQuestionCodes.Street && a.Answer == "Example St");
        answers.Should().Contain(a => a.Code == IdentityQuestionCodes.HighSchool && a.Answer == record.HighSchool);
        answers.Should().Contain(a => a.Code == IdentityQuestionCodes.City && a.Answer == record.City);
        answers.Should().Contain(a => a.Code == IdentityQuestionCodes.GraduationYear
                                      && a.Answer == record.GraduationYear.ToString(System.Globalization.CultureInfo.InvariantCulture));
        jordanAnswers.Should().Contain(a => a.Code == IdentityQuestionCodes.MiddleSchool && a.Answer == null);
    }

    [Fact]
    public async Task Unlock_refuses_a_record_that_is_not_locked_a_missing_reason_and_read_only_users()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var jordan = await _host.StudentIdAsync("1023456789");
        var lin = await _host.StudentIdAsync("1034567890");

        (await _host.Records(luis, s => s.UnlockAsync(jordan, new ReasonRequest(Reason), default))).ErrorCode.Should().Be(LinkErrorCodes.StudentNotLocked);
        (await _host.Records(luis, s => s.UnlockAsync(lin, new ReasonRequest("short"), default))).ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        (await _host.Records(await _host.ReadOnlyAsync(), s => s.UnlockAsync(lin, new ReasonRequest(Reason), default)))
            .Kind.Should().Be(ServiceResultKind.Forbidden);
    }

    [Fact]
    public async Task Link_connects_the_attempt_account_and_refuses_an_account_already_linked()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var jordanId = await _host.StudentIdAsync("1023456789");
        var jordan = await _host.StudentAccountAsync("jordan");
        await _host.Linking(jordan, s => s.FindRecordAsync(new FindRecordRequest("Jordan", "Pierre", new DateOnly(2008, 11, 14), jordan.Email!), default));
        var jordanAttempt = await _host.Query(db => db.LinkAttempts.Where(a => a.UserId == jordan.UserId).Select(a => a.Id).FirstAsync());
        var maya = await _host.StudentAccountAsync("maya");
        var mayaAttempt = await _host.Query(db => db.LinkAttempts.Where(a => a.UserId == maya.UserId).Select(a => a.Id).FirstAsync());
        var otherStudent = await _host.Query(db => db.Students.Where(s => s.LinkStatus == LinkStatus.NotLinked && s.Sasid != "1023456789").Select(s => s.Id).FirstAsync());

        (await _host.Records(luis, s => s.LinkAsync(otherStudent, new LinkStudentRequest(mayaAttempt, Reason), default)))
            .ErrorCode.Should().Be(LinkErrorCodes.AccountAlreadyLinked);
        (await _host.Records(luis, s => s.LinkAsync(jordanId, new LinkStudentRequest(Guid.NewGuid(), Reason), default)))
            .ErrorCode.Should().Be(LinkErrorCodes.AttemptInvalid);

        var linked = await _host.Records(luis, s => s.LinkAsync(jordanId, new LinkStudentRequest(jordanAttempt, Reason), default));

        linked.Data!.LinkStatus.Should().Be(LinkStatus.LinkedByDhe);
        linked.Data.LinkedAccountEmail.Should().Be("jordan.pierre@example.org");
        (await _host.Records(luis, s => s.LinkAsync(jordanId, new LinkStudentRequest(jordanAttempt, Reason), default)))
            .ErrorCode.Should().Be(LinkErrorCodes.StudentAlreadyLinked);
    }

    [Fact]
    public async Task Only_a_Program_Administrator_unlinks_and_the_account_is_signed_out()
    {
        await _host.SeedAsync();
        var mayaId = await _host.StudentIdAsync("1012345678");
        var maya = await _host.StudentAccountAsync("maya");
        await _host.Query(async db =>
        {
            db.RefreshTokens.Add(new RefreshToken
            {
                UserId = maya.UserId!.Value, SessionId = Guid.NewGuid(), TokenHash = "hash-for-test", App = AppNames.Portal,
                ExpiresAt = _host.Db.Clock.UtcNow.AddDays(7),
            });
            return await db.SaveChangesAsync();
        });

        (await _host.Records(await _host.LuisAsync(), s => s.UnlinkAsync(mayaId, new ReasonRequest(Reason), default)))
            .Kind.Should().Be(ServiceResultKind.Forbidden);

        var result = await _host.Records(await _host.ErinAsync(), s => s.UnlinkAsync(mayaId, new ReasonRequest(Reason), default));

        result.Data!.LinkStatus.Should().Be(LinkStatus.NotLinked);
        result.Data.LinkedAccountEmail.Should().BeNull();
        (await _host.Query(db => db.RefreshTokens.Where(t => t.UserId == maya.UserId).AllAsync(t => t.RevokedAt != null))).Should().BeTrue();
        (await _host.Records(await _host.ErinAsync(), s => s.UnlinkAsync(mayaId, new ReasonRequest(Reason), default)))
            .ErrorCode.Should().Be(LinkErrorCodes.StudentNotLinked);
    }
}
