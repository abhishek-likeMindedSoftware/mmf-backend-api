using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Services.Content;
using MyMassFuture.Application.Tests.Data;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Auditing;
using MyMassFuture.Infrastructure.Seeding;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Content;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Content;

/// <summary>
/// Seed missing system content on SQLite: Super Administrators only; adds only the rows that are missing; never changes or brings
/// back a row that is there or was deleted; every run is audited, even one that adds nothing.
/// </summary>
public sealed class SystemContentServiceTests : IDisposable
{
    private const string EditedSubject = "Edited by DHE";

    private readonly SqliteTestDb _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_super_administrator_fills_an_empty_database_and_a_second_run_adds_nothing()
    {
        var first = await SeedAsync(RoleConstants.SuperAdministrator);

        first.Success.Should().BeTrue(first.Message);
        first.Data!.Added.Should().BeGreaterThan(0);
        first.Data.Changes.Should().HaveCount(7, "every kind is missing from an empty database");
        await using (var db = _db.NewContext())
        {
            (await db.EmailTemplates.SingleAsync(e => e.Code == EmailTemplateCodes.GuardianInviteConsent)).Status.Should().Be(PublishStatus.Published);
            (await db.ContentBlocks.SingleAsync(b => b.Key == ContentBlockKeys.ClaimNextSteps)).Status.Should().Be(PublishStatus.Published);
            (await db.IdentityQuestions.AnyAsync(q => q.Code == IdentityQuestionCodes.PhoneLast4)).Should().BeTrue();
            (await db.TaskTemplates.AnyAsync(t => t.Code == ContentSeed.DocumentRequestTaskCode)).Should().BeTrue();
            (await db.Students.AnyAsync()).Should().BeFalse("no demo data is ever added");
            (await db.AppUsers.AnyAsync()).Should().BeFalse("no demo accounts are ever added");
        }

        var second = await SeedAsync(RoleConstants.SuperAdministrator);

        second.Success.Should().BeTrue(second.Message);
        second.Data!.Added.Should().Be(0);
        second.Data.Changes.Should().BeEmpty();
    }

    [Fact]
    public async Task A_row_that_is_there_is_never_changed_and_the_missing_ones_are_added()
    {
        await using (var db = _db.NewContext())
        {
            db.EmailTemplates.Add(new EmailTemplate
            {
                Code = EmailTemplateCodes.GuardianInviteConsent, Language = "en", Subject = EditedSubject, BodyHtml = "<p>Edited</p>",
                Status = PublishStatus.Published, PublishedAt = _db.Clock.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        var result = await SeedAsync(RoleConstants.SuperAdministrator);

        result.Success.Should().BeTrue(result.Message);
        await using var check = _db.NewContext();
        (await check.EmailTemplates.Where(e => e.Code == EmailTemplateCodes.GuardianInviteConsent).ToListAsync())
            .Should().ContainSingle().Which.Subject.Should().Be(EditedSubject);
        (await check.EmailTemplates.AnyAsync(e => e.Code == EmailTemplateCodes.ClaimConfirmation)).Should().BeTrue();
    }

    [Fact]
    public async Task A_deleted_row_is_not_brought_back()
    {
        await SeedAsync(RoleConstants.SuperAdministrator);
        await using (var db = _db.NewContext())
        {
            db.IdentityQuestions.Remove(await db.IdentityQuestions.SingleAsync(q => q.Code == IdentityQuestionCodes.PhoneLast4));
            await db.SaveChangesAsync();
        }

        var result = await SeedAsync(RoleConstants.SuperAdministrator);

        result.Data!.Added.Should().Be(0);
        await using var check = _db.NewContext();
        (await check.IdentityQuestions.AnyAsync(q => q.Code == IdentityQuestionCodes.PhoneLast4)).Should().BeFalse();
    }

    [Theory]
    [InlineData(RoleConstants.ProgramAdministrator)]
    [InlineData(RoleConstants.OperationsAnalyst)]
    [InlineData(RoleConstants.ReadOnly)]
    [InlineData(RoleConstants.InstitutionUser)]
    public async Task Anyone_but_a_super_administrator_is_refused_and_nothing_is_added(string role)
    {
        var result = await SeedAsync(role);

        result.Kind.Should().Be(ServiceResultKind.Forbidden);
        await using var db = _db.NewContext();
        (await db.EmailTemplates.AnyAsync()).Should().BeFalse();
        (await db.AuditLogs.AnyAsync(a => a.Action == SystemContentService.AuditSeed)).Should().BeFalse();
    }

    [Fact]
    public async Task Every_run_is_audited_with_its_reason_even_when_nothing_was_missing()
    {
        await SeedAsync(RoleConstants.SuperAdministrator);
        await SeedAsync(RoleConstants.SuperAdministrator);

        await using var db = _db.NewContext();
        (await db.AuditLogs.Where(a => a.Action == SystemContentService.AuditSeed).ToListAsync())
            .Should().HaveCount(2).And.OnlyContain(a => a.Reason == SystemContentService.SeedReason);
        (await db.AuditLogs.AnyAsync(a => a.EntityName == nameof(EmailTemplate) && a.Reason == SystemContentService.SeedReason))
            .Should().BeTrue("the added rows carry the reason too");
    }

    private async Task<ServiceResult<SeedSystemContentResultDto>> SeedAsync(string role)
    {
        var user = FakeCurrentUser.Staff("seed.tester", role);
        _db.CurrentUser = user;
        _db.AuditContext = new AuditContext();
        await using var db = _db.NewContext();
        var seeder = new SystemContentSeeder(db, _db.Clock, NullLogger<SystemContentSeeder>.Instance);
        return await new SystemContentService(seeder, user, _db.AuditContext, _db.Clock).SeedMissingAsync(default);
    }
}
