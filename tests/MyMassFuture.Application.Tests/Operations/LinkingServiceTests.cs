using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Models.Linking;
using MyMassFuture.Application.Services.Linking;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Linking;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>Find your record and identity questions (03-business-rules.md sections 1.2 and 1.3) with the seeded personas.</summary>
public sealed class LinkingServiceTests : IDisposable
{
    private static readonly DateOnly JordanBirthDate = new(2008, 11, 14);

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Jordan_finds_the_record_with_accents_and_case_ignored()
    {
        await _host.SeedAsync();
        var jordan = await _host.StudentAccountAsync("jordan");

        var result = await _host.Linking(jordan, s => s.FindRecordAsync(new FindRecordRequest("JÓRDAN", " pierre ", JordanBirthDate, jordan.Email!), default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Result.Should().Be(FindRecordResponse.Matched);
        result.Data.Match!.MaskedName.Should().Be("Jordan P.");
        result.Data.Match.SasidLast4.Should().Be("6789");
        result.Data.Match.ClassYear.Should().Be(2027);
    }

    [Fact]
    public async Task Two_failed_searches_show_the_help_path_and_open_one_unmatched_item()
    {
        await _host.SeedAsync();
        var jordan = await _host.StudentAccountAsync("jordan");
        var wrong = new FindRecordRequest("Jordan", "Peirre", JordanBirthDate, jordan.Email!);
        var before = await UnmatchedItemsAsync();

        var first = await _host.Linking(jordan, s => s.FindRecordAsync(wrong, default));
        var second = await _host.Linking(jordan, s => s.FindRecordAsync(wrong, default));
        var third = await _host.Linking(jordan, s => s.FindRecordAsync(wrong, default));

        first.Data.Should().Be(new FindRecordResponse(FindRecordResponse.NoMatch, null, 1));
        second.Data.Should().Be(new FindRecordResponse(FindRecordResponse.HelpRequired, null, 0));
        third.Data!.Result.Should().Be(FindRecordResponse.HelpRequired);
        (await UnmatchedItemsAsync()).Should().Be(before + 1);
    }

    [Fact]
    public async Task A_linked_account_and_a_locked_record_are_refused()
    {
        await _host.SeedAsync();
        var maya = await _host.StudentAccountAsync("maya");
        var lin = await _host.StudentAccountAsync("lin");

        (await _host.Linking(maya, s => s.FindRecordAsync(new FindRecordRequest("Maya", "Santos", new DateOnly(2009, 6, 2), maya.Email!), default)))
            .ErrorCode.Should().Be(LinkErrorCodes.AlreadyLinked);
        (await _host.Linking(lin, s => s.FindRecordAsync(new FindRecordRequest("Lin", "Chen", new DateOnly(2009, 2, 20), lin.Email!), default)))
            .ErrorCode.Should().Be(LinkErrorCodes.Locked);
        (await _host.Linking(lin, s => s.GetQuestionsAsync(default))).ErrorCode.Should().Be(LinkErrorCodes.Locked);
    }

    [Fact]
    public async Task Questions_need_a_match_first()
    {
        await _host.SeedAsync();
        var jordan = await _host.StudentAccountAsync("jordan");

        (await _host.Linking(jordan, s => s.GetQuestionsAsync(default))).ErrorCode.Should().Be(LinkErrorCodes.NoCandidate);
    }

    [Fact]
    public async Task A_question_set_has_a_school_history_question_and_four_choices_plus_none_of_these()
    {
        await _host.SeedAsync();
        var jordan = await _host.StudentAccountAsync("jordan");
        await FindJordanAsync(jordan);

        var set = await _host.Linking(jordan, s => s.GetQuestionsAsync(default));

        set.Success.Should().BeTrue(set.Message);
        var facts = await FactsAsync();
        set.Data!.Questions.Should().HaveCount(3);
        set.Data.Questions.Should().Contain(q => q.Code == "HIGH_SCHOOL" || q.Code == "GRAD_YEAR" || q.Code == "MIDDLE_SCHOOL");

        // Jordan has no middle school and no mobile phone, so those questions are never asked.
        set.Data.Questions.Should().NotContain(q => q.Code == "MIDDLE_SCHOOL" || q.Code == "PHONE_LAST4");
        foreach (var question in set.Data.Questions)
        {
            question.Choices.Should().HaveCount(5).And.OnlyHaveUniqueItems();
            question.Choices[^1].Should().Be(IdentityQuestionBuilder.NoneOfThese);
            question.Choices.Should().Contain(RightAnswer(question.Code, facts));
        }

        var attempt = await _host.Query(db => db.LinkAttempts.SingleAsync(a => a.Id == set.Data.AttemptId));
        attempt.Result.Should().Be(LinkResult.Issued);
        attempt.QuestionCodesAsked.Should().Be(string.Join(",", set.Data.Questions.Select(q => q.Code)));
    }

    [Fact]
    public async Task The_right_answers_link_the_record_and_no_answer_is_stored()
    {
        await _host.SeedAsync();
        var jordan = await _host.StudentAccountAsync("jordan");
        await FindJordanAsync(jordan);
        var set = (await _host.Linking(jordan, s => s.GetQuestionsAsync(default))).Data!;
        var facts = await FactsAsync();
        var answers = set.Questions.Select(q => new IdentityAnswerDto(q.Code, RightAnswer(q.Code, facts))).ToList();
        var auditBefore = (await _host.Query(db => db.AuditLogs.Select(a => a.Id).ToListAsync())).ToHashSet();

        var result = await _host.Linking(jordan, s => s.VerifyAsync(new VerifyIdentityRequest(set.AttemptId, answers), default));

        result.Data!.Result.Should().Be(VerifyIdentityResponse.Passed);
        var student = await _host.Query(db => db.Students.SingleAsync(s => s.Sasid == "1023456789"));
        student.LinkStatus.Should().Be(LinkStatus.LinkedByVerification);
        student.UserId.Should().Be(jordan.UserId);
        student.LinkedAt.Should().Be(_host.Db.Clock.UtcNow);

        // The seed's own audit rows hold the record's values (the student was created with them); only rows the check wrote count.
        var stored = await _host.Query(async db => string.Join("|",
            (await db.LinkAttempts.Select(a => a.QuestionCodesAsked + a.EnteredFirstName + a.EnteredLastName + a.ClientIpHash).ToListAsync())
            .Concat((await db.AuditLogs.Select(a => new { a.Id, Text = a.OldValue + a.NewValue + a.Reason }).ToListAsync())
                .Where(a => !auditBefore.Contains(a.Id)).Select(a => a.Text))));
        foreach (var answer in answers.Where(a => a.Choice.Length > 4))
        {
            stored.Should().NotContain(answer.Choice);
        }

        (await _host.Linking(jordan, s => s.VerifyAsync(new VerifyIdentityRequest(set.AttemptId, answers), default)))
            .ErrorCode.Should().Be(LinkErrorCodes.AttemptInvalid);
    }

    [Fact]
    public async Task Three_failed_sets_lock_the_record_and_open_a_high_priority_item()
    {
        await _host.SeedAsync();
        var jordan = await _host.StudentAccountAsync("jordan");
        await FindJordanAsync(jordan);
        var studentId = await _host.StudentIdAsync("1023456789");

        var results = new List<VerifyIdentityResponse>();
        for (var i = 0; i < 3; i++)
        {
            var set = (await _host.Linking(jordan, s => s.GetQuestionsAsync(default))).Data!;
            var wrong = set.Questions.Select(q => new IdentityAnswerDto(q.Code, IdentityQuestionBuilder.NoneOfThese)).ToList();
            results.Add((await _host.Linking(jordan, s => s.VerifyAsync(new VerifyIdentityRequest(set.AttemptId, wrong), default))).Data!);
        }

        results.Should().Equal(
            new VerifyIdentityResponse(VerifyIdentityResponse.Failed, 2),
            new VerifyIdentityResponse(VerifyIdentityResponse.Failed, 1),
            new VerifyIdentityResponse(VerifyIdentityResponse.Locked, 0));
        (await _host.Query(db => db.Students.SingleAsync(s => s.Id == studentId))).LinkStatus.Should().Be(LinkStatus.Locked);
        var item = await _host.Query(db => db.WorkQueueItems.SingleAsync(w => w.Type == WorkItemType.LockedAccount && w.StudentId == studentId));
        item.Priority.Should().Be(Priority.High);
        item.Summary.Should().Be("Record locked after 3 failed identity question sets");
        (await _host.Linking(jordan, s => s.GetQuestionsAsync(default))).ErrorCode.Should().Be(LinkErrorCodes.Locked);
    }

    [Fact]
    public async Task An_expired_question_set_cannot_be_answered()
    {
        await _host.SeedAsync();
        var jordan = await _host.StudentAccountAsync("jordan");
        await FindJordanAsync(jordan);
        var set = (await _host.Linking(jordan, s => s.GetQuestionsAsync(default))).Data!;

        _host.Db.Clock.Advance(LinkingService.QuestionSetLifetime + TimeSpan.FromMinutes(1));
        var result = await _host.Linking(jordan, s => s.VerifyAsync(new VerifyIdentityRequest(set.AttemptId, []), default));

        result.ErrorCode.Should().Be(LinkErrorCodes.AttemptInvalid);
    }

    [Fact]
    public void A_question_without_enough_real_distractors_is_skipped_and_a_set_needs_school_history()
    {
        var facts = new IdentityFacts { HighSchool = "Brockton High School", GraduationYear = 2027, City = "Brockton", AddressLine1 = "45 Sample Ave" };
        var pool = new List<IdentityQuestionView>
        {
            new("CITY", "Which city?", "City", false, "NearbyCities", 4),
            new("GRAD_YEAR", "Which year?", "GraduationYear", true, "AdjacentYears", 4),
        };

        var set = IdentityQuestionBuilder.Build(pool, facts, new DistractorPool { Cities = ["Quincy"] }, 3, new Random(1));
        set.Should().ContainSingle().Which.Code.Should().Be("GRAD_YEAR");

        IdentityQuestionBuilder.Build(pool.Take(1).ToList(), facts, new DistractorPool { Cities = ["Quincy", "Salem", "Lowell"] }, 3, new Random(1))
            .Should().BeNull();
        IdentityQuestionBuilder.StreetName("45 Sample Ave").Should().Be("Sample Ave");
    }

    private Task FindJordanAsync(FakeCurrentUser jordan) =>
        _host.Linking(jordan, s => s.FindRecordAsync(new FindRecordRequest("Jordan", "Pierre", JordanBirthDate, jordan.Email!), default));

    private async Task<IdentityFacts> FactsAsync()
    {
        var id = await _host.StudentIdAsync("1023456789");
        return (await _host.Query(db => new LinkingRepository(db).GetIdentityFactsAsync(id, default)))!;
    }

    private static string RightAnswer(string code, IdentityFacts facts)
    {
        var sourceField = code switch
        {
            "HIGH_SCHOOL" => "HighSchool",
            "MIDDLE_SCHOOL" => "MiddleSchoolName",
            "GRAD_YEAR" => "GraduationYear",
            "STREET" => "AddressLine1",
            "CITY" => "City",
            _ => "MobilePhone",
        };
        return IdentityQuestionBuilder.RightAnswer(sourceField, facts)!;
    }

    private Task<int> UnmatchedItemsAsync() => _host.Query(db => db.WorkQueueItems.CountAsync(w => w.Type == WorkItemType.UnmatchedStudent));
}
