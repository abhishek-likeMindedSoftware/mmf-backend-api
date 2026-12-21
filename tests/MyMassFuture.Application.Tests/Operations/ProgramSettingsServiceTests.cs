using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Reference;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Reference;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// Program Settings (DHE_CONSOLE_PLAN.md section 8.3, /console/settings): Program and Super Administrators read and change the
/// single settings row; every value is checked by type and range and the change is audited with the reason.
/// </summary>
public sealed class ProgramSettingsServiceTests : IDisposable
{
    private const string Reason = "Confirmed the program rules with DHE leadership.";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Administrators_read_the_seeded_settings_and_other_staff_get_403()
    {
        await _host.SeedAsync();

        var read = await Settings(await _host.ErinAsync(), s => s.GetAsync(default));

        read.Success.Should().BeTrue(read.Message);
        var settings = read.Data!;
        settings.MaxActiveClaims.Should().Be(1);
        settings.ReminderDaysBeforeDeadline.Should().Equal(30, 14, 3, 0);
        settings.AllowedUploadTypes.Should().Equal("pdf", "jpg", "jpeg", "png");
        settings.SupportPhone.Should().Be("(617) 555-0100");
        settings.SupportEmail.Should().Be("directadmissions@example.org");
        settings.AssumptionFields.Should().HaveCount(16).And.Contain(new[] { "maxActiveClaims", "supportEmail", "identityQuestionsPerSet" });
        settings.UpdatedBy.Should().Be("System");
        settings.UpdatedAt.Should().NotBeNull();

        (await Settings(await _host.StaffAsync("superadmin", RoleConstants.SuperAdministrator), s => s.GetAsync(default))).Success.Should().BeTrue();
        (await Settings(await _host.LuisAsync(), s => s.GetAsync(default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await Settings(await _host.ReadOnlyAsync(), s => s.GetAsync(default))).Kind.Should().Be(ServiceResultKind.Forbidden);
    }

    [Fact]
    public async Task A_save_cleans_the_lists_stamps_the_editor_and_audits_the_reason()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var values = (await Settings(erin, s => s.GetAsync(default))).Data!;

        values.ReminderDaysBeforeDeadline = [0, 14, 30, 7, 14];
        values.AllowedUploadTypes = ["PNG", ".pdf", " heic "];
        values.InviteExpiryDays = 21;
        values.AllowChangeSelection = false;
        values.AllowWithdrawal = false;
        values.AllowClaimAfterWithdrawal = false;
        values.RemindersEnabled = false;
        values.SupportPhone = "  617-555-0199 ";
        values.SupportEmail = " help@example.org ";
        values.AssumptionFields = ["inviteExpiryDays", "maxActiveClaims"];

        var saved = await Settings(erin, s => s.UpdateAsync(new UpdateSettingsRequest { Settings = values, Reason = $"  {Reason} " }, default));

        saved.Success.Should().BeTrue(saved.Message);
        saved.Data!.ReminderDaysBeforeDeadline.Should().Equal(30, 14, 7, 0);
        saved.Data.AllowedUploadTypes.Should().Equal("pdf", "png", "heic");
        saved.Data.InviteExpiryDays.Should().Be(21);
        saved.Data.AllowChangeSelection.Should().BeFalse();
        saved.Data.AllowWithdrawal.Should().BeFalse();
        saved.Data.AllowClaimAfterWithdrawal.Should().BeFalse();
        saved.Data.RemindersEnabled.Should().BeFalse();
        saved.Data.SupportPhone.Should().Be("617-555-0199");
        saved.Data.SupportEmail.Should().Be("help@example.org");
        saved.Data.AssumptionFields.Should().Equal("maxActiveClaims", "inviteExpiryDays");
        var erinName = await _host.Query(db => db.AppUsers.Where(u => u.Id == erin.UserId).Select(u => u.DisplayName).SingleAsync());
        saved.Data.UpdatedBy.Should().Be(erinName);

        var row = await _host.Query(db => db.ProgramSettings.SingleAsync());
        row.ReminderDaysBeforeDeadline.Should().Be("30,14,7,0");
        row.AllowedUploadTypes.Should().Be("pdf,png,heic");
        row.AssumptionFields.Should().Be("MaxActiveClaims,InviteExpiryDays");
        row.UpdatedById.Should().Be(erin.UserId);

        var audit = await _host.Query(db => db.AuditLogs.Where(a => a.EntityId == row.Id && a.FieldName != null).ToListAsync());
        audit.Should().Contain(a => a.FieldName == nameof(ProgramSetting.InviteExpiryDays) && a.NewValue == "21");
        audit.Where(a => a.ActorUserId == erin.UserId).Should().NotBeEmpty().And.OnlyContain(a => a.Reason == Reason);
    }

    [Fact]
    public async Task Every_setting_is_checked_by_type_and_range()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var values = (await Settings(erin, s => s.GetAsync(default))).Data!;

        values.MaxActiveClaims = ProgramSettingLimits.MaxActiveClaimsMax + 1;
        values.FindRecordMaxAttempts = 0;
        values.IdentityQuestionsPerSet = 1;
        values.IdentityMaxFailedSets = 11;
        values.InviteExpiryDays = 0;
        values.DeliveryMaxAttempts = 50;
        values.UploadMaxMegabytes = 100;
        values.ReminderDaysBeforeDeadline = [400, 3];
        values.AllowedUploadTypes = ["pdf", "exe"];
        values.SupportPhone = "call us";
        values.SupportEmail = "not-an-email";
        values.AssumptionFields = ["maxActiveClaims", "colour"];

        var result = await Settings(erin, s => s.UpdateAsync(new UpdateSettingsRequest { Settings = values, Reason = Reason }, default));

        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Errors.Should().ContainKeys(
            "maxActiveClaims", "findRecordMaxAttempts", "identityQuestionsPerSet", "identityMaxFailedSets", "inviteExpiryDays",
            "deliveryMaxAttempts", "uploadMaxMegabytes", "reminderDaysBeforeDeadline", "allowedUploadTypes", "supportPhone", "supportEmail",
            "assumptionFields");

        values = (await Settings(erin, s => s.GetAsync(default))).Data!;
        values.ReminderDaysBeforeDeadline = [];
        values.AllowedUploadTypes = [];
        values.SupportPhone = " ";
        values.SupportEmail = string.Empty;
        (await Settings(erin, s => s.UpdateAsync(new UpdateSettingsRequest { Settings = values, Reason = Reason }, default))).Errors.Should()
            .ContainKeys("reminderDaysBeforeDeadline", "allowedUploadTypes", "supportPhone", "supportEmail");

        values = (await Settings(erin, s => s.GetAsync(default))).Data!;
        values.ReminderDaysBeforeDeadline = [90, 60, 45, 30, 21, 14, 7, 3, 0];
        (await Settings(erin, s => s.UpdateAsync(new UpdateSettingsRequest { Settings = values, Reason = Reason }, default))).Errors.Should()
            .ContainKey("reminderDaysBeforeDeadline");

        // Nothing was saved.
        (await _host.Query(db => db.ProgramSettings.SingleAsync())).UpdatedAt.Should().BeNull();
    }

    [Fact]
    public async Task Active_claims_per_student_saves_only_one_a_custom_number_or_many()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        async Task<ServiceResult<ProgramSettingsDto>> SaveLimitAsync(int? limit)
        {
            var values = (await Settings(erin, s => s.GetAsync(default))).Data!;
            values.MaxActiveClaims = limit;
            return await Settings(erin, s => s.UpdateAsync(new UpdateSettingsRequest { Settings = values, Reason = Reason }, default));
        }

        // Many: no limit, saved as an empty value.
        var many = await SaveLimitAsync(null);
        many.Success.Should().BeTrue(many.Message);
        many.Data!.MaxActiveClaims.Should().BeNull();
        (await _host.Query(db => db.ProgramSettings.SingleAsync())).MaxActiveClaims.Should().BeNull();

        // A custom number, then back to only one.
        (await SaveLimitAsync(3)).Data!.MaxActiveClaims.Should().Be(3);
        (await SaveLimitAsync(1)).Data!.MaxActiveClaims.Should().Be(1);

        (await SaveLimitAsync(0)).Errors.Should().ContainKey("maxActiveClaims");
        (await SaveLimitAsync(ProgramSettingLimits.MaxActiveClaimsMax + 1)).Errors.Should().ContainKey("maxActiveClaims");
        (await _host.Query(db => db.ProgramSettings.SingleAsync())).MaxActiveClaims.Should().Be(1);
    }

    [Fact]
    public async Task More_questions_per_set_need_enough_active_identity_questions()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        await _host.Query(async db =>
        {
            foreach (var question in await db.IdentityQuestions.Where(q => q.IsActive).OrderBy(q => q.Code).Take(2).ToListAsync())
            {
                question.IsActive = false;
            }

            return await db.SaveChangesAsync();
        });
        var active = await _host.Query(db => db.IdentityQuestions.CountAsync(q => q.IsActive));

        var values = (await Settings(erin, s => s.GetAsync(default))).Data!;
        values.IdentityQuestionsPerSet = active + 1;
        var tooMany = await Settings(erin, s => s.UpdateAsync(new UpdateSettingsRequest { Settings = values, Reason = Reason }, default));
        tooMany.Errors.Should().ContainKey("identityQuestionsPerSet");

        values.IdentityQuestionsPerSet = active;
        (await Settings(erin, s => s.UpdateAsync(new UpdateSettingsRequest { Settings = values, Reason = Reason }, default))).Success.Should().BeTrue();
    }

    [Fact]
    public async Task A_save_needs_an_administrator_a_reason_and_the_settings()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var values = (await Settings(erin, s => s.GetAsync(default))).Data!;

        (await Settings(await _host.LuisAsync(), s => s.UpdateAsync(new UpdateSettingsRequest { Settings = values, Reason = Reason }, default)))
            .Kind.Should().Be(ServiceResultKind.Forbidden);
        (await Settings(erin, s => s.UpdateAsync(new UpdateSettingsRequest { Settings = values, Reason = "short" }, default)))
            .ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        (await Settings(erin, s => s.UpdateAsync(new UpdateSettingsRequest { Settings = null, Reason = Reason }, default)))
            .Errors.Should().ContainKey("settings");
    }

    [Fact]
    public async Task Without_a_settings_row_the_defaults_are_shown_and_the_first_save_creates_it()
    {
        await _host.SeedAsync();
        await _host.Query(async db =>
        {
            db.ProgramSettings.Remove(await db.ProgramSettings.SingleAsync());
            return await db.SaveChangesAsync();
        });
        var erin = await _host.ErinAsync();

        var defaults = (await Settings(erin, s => s.GetAsync(default))).Data!;
        defaults.FindRecordMaxAttempts.Should().Be(new ProgramSetting().FindRecordMaxAttempts);
        defaults.UpdatedAt.Should().BeNull();
        defaults.UpdatedBy.Should().BeNull();

        defaults.SupportPhone = "(617) 555-0100";
        defaults.SupportEmail = "directadmissions@example.org";
        var saved = await Settings(erin, s => s.UpdateAsync(new UpdateSettingsRequest { Settings = defaults, Reason = Reason }, default));

        saved.Success.Should().BeTrue(saved.Message);
        saved.Data!.UpdatedAt.Should().NotBeNull();
        (await _host.Query(db => db.ProgramSettings.CountAsync())).Should().Be(1);
    }

    private async Task<T> Settings<T>(FakeCurrentUser user, Func<IProgramSettingsService, Task<T>> act)
    {
        _host.Db.CurrentUser = user;
        await using var context = _host.Db.NewContext();
        var service = new ProgramSettingsService(
            new ReferenceDataRepository(context), new EfGridQueryExecutor(), new UnitOfWork(context), user, _host.Db.AuditContext);
        return await act(service);
    }
}
