using Microsoft.EntityFrameworkCore;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Data;

/// <summary>
/// Database rules from 02-data-model.md, on SQLite. The SQL Server versions (and the AuditLog trigger) are in
/// <c>SqlServer/SqlServerDatabaseTests</c>.
/// </summary>
public class ConstraintTests
{
    [Fact]
    public async Task A_student_has_only_one_active_claim_but_withdrawn_claims_are_kept()
    {
        using var db = new SqliteTestDb();
        await using var context = db.NewContext();
        var graph = await TestGraph.CreateAsync(context);
        var offer = graph.NewOffer();
        context.Offers.Add(offer);
        context.Claims.Add(graph.NewClaim(offer, "DA-2027-000001", ClaimStatus.Withdrawn));
        context.Claims.Add(graph.NewClaim(offer, "DA-2027-000002", ClaimStatus.Submitted));
        await context.SaveChangesAsync();

        context.Claims.Add(graph.NewClaim(offer, "DA-2027-000003"));
        var save = () => context.SaveChangesAsync();

        await save.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task A_student_has_one_live_offer_per_college_and_term_but_superseded_offers_are_kept()
    {
        using var db = new SqliteTestDb();
        await using var context = db.NewContext();
        var graph = await TestGraph.CreateAsync(context);
        context.Offers.Add(graph.NewOffer(OfferStatus.Superseded));
        context.Offers.Add(graph.NewOffer());
        await context.SaveChangesAsync();

        context.Offers.Add(graph.NewOffer());
        var save = () => context.SaveChangesAsync();

        await save.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Json_columns_reject_text_that_is_not_json()
    {
        using var db = new SqliteTestDb();
        await using var context = db.NewContext();
        context.ProfileQuestions.Add(new ProfileQuestion
        {
            QuestionKey = "first_generation",
            Label = "First in your family to go to college",
            FieldType = ProfileFieldType.YesNo,
            ConfigJson = "{ not json",
        });

        var save = () => context.SaveChangesAsync();

        await save.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task A_profile_answer_belongs_to_exactly_one_of_a_student_or_a_guardian()
    {
        using var db = new SqliteTestDb();
        await using var context = db.NewContext();
        var graph = await TestGraph.CreateAsync(context);
        var guardian = new Guardian { FirstName = "Ana", LastName = "Santos", Email = "ana.santos@example.org" };
        var question = new ProfileQuestion { QuestionKey = "first_generation", Label = "First in your family", FieldType = ProfileFieldType.YesNo };
        context.AddRange(guardian, question);
        await context.SaveChangesAsync();

        context.ProfileAnswers.Add(new ProfileAnswer
        {
            QuestionId = question.Id, StudentId = graph.Student.Id, GuardianId = guardian.Id, ValueBool = true, AnsweredAt = db.Clock.UtcNow,
        });
        var both = () => context.SaveChangesAsync();
        await both.Should().ThrowAsync<DbUpdateException>();

        context.ChangeTracker.Clear();
        context.ProfileAnswers.Add(new ProfileAnswer { QuestionId = question.Id, ValueBool = true, AnsweredAt = db.Clock.UtcNow });
        var neither = () => context.SaveChangesAsync();
        await neither.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Only_one_term_is_current()
    {
        using var db = new SqliteTestDb();
        await using var context = db.NewContext();
        await TestGraph.CreateAsync(context);
        context.Terms.Add(new Term
        {
            Code = "FA2028",
            Name = "Fall 2028",
            StartDate = new DateOnly(2028, 9, 1),
            ClaimWindowOpensAt = new DateTime(2028, 1, 15, 5, 0, 0, DateTimeKind.Utc),
            ClaimDeadlineAt = new DateTime(2028, 5, 2, 3, 59, 0, DateTimeKind.Utc),
            IsCurrent = true,
        });

        var save = () => context.SaveChangesAsync();

        await save.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Removing_a_repeatable_entry_removes_its_answers()
    {
        using var db = new SqliteTestDb();
        Guid entryId;
        await using (var create = db.NewContext())
        {
            var graph = await TestGraph.CreateAsync(create);
            var section = new ProfileSection { SectionKey = "siblings_in_college", Title = "Brothers or sisters in college", IsRepeatable = true };
            var question = new ProfileQuestion { QuestionKey = "sibling_college", Label = "College", FieldType = ProfileFieldType.ShortText };
            var entry = new ProfileSectionEntry { Section = section, StudentId = graph.Student.Id };
            entry.Answers.Add(new ProfileAnswer { Question = question, StudentId = graph.Student.Id, ValueText = "Bridgewater State", AnsweredAt = db.Clock.UtcNow });
            create.ProfileSectionEntries.Add(entry);
            await create.SaveChangesAsync();
            entryId = entry.Id;
        }

        await using (var delete = db.NewContext())
        {
            delete.ProfileSectionEntries.Remove(await delete.ProfileSectionEntries.SingleAsync(e => e.Id == entryId));
            await delete.SaveChangesAsync();
        }

        await using var read = db.NewContext();
        (await read.ProfileAnswers.CountAsync()).Should().Be(0);
    }
}
