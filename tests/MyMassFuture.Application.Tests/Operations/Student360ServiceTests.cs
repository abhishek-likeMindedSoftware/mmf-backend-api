using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>The Student 360 tabs and Edit contact (DHE_CONSOLE_PLAN.md section 8.3, 03-business-rules.md section 2).</summary>
public sealed class Student360ServiceTests : IDisposable
{
    private const string MayaSasid = "1012345678";
    private const string Reason = "Student called to update her contact details.";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static NotificationLog Log(Guid studentId, string subject, DateTime sentAt, NotificationLogStatus status, string? error = null) => new()
    {
        Channel = NotificationChannel.Email, To = "student@example.org", StudentId = studentId, Subject = subject, Body = "<p>Private body</p>",
        Provider = "Pickup", Status = status, ErrorMessage = error, SentAt = sentAt,
    };

    [Fact]
    public async Task Profile_tab_shows_the_full_SASID_the_resolved_form_and_the_contact_fields()
    {
        await _host.SeedAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);

        var tab = (await _host.Tabs(await _host.ReadOnlyAsync(), s => s.GetProfileAsync(maya, default))).Data!;

        tab.Sasid.Should().Be(MayaSasid);
        tab.Form.Should().NotBeNull();
        tab.Form!.ReadOnly.Should().BeTrue();
        tab.Form.Sections.Should().NotBeEmpty();
        tab.Contact.PreferredName.Should().Be("Maya");
        tab.Dese.AddressLine1.Should().Be("12 Example St");
        tab.Dese.MiddleSchoolName.Should().NotBeNullOrWhiteSpace();
        tab.StaffEditableFields.Should().BeEquivalentTo(Student360Service.StaffEditableFields);
    }

    [Fact]
    public async Task Offers_claims_guardians_and_history_belong_to_the_student()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);

        var offers = (await _host.Tabs(luis, s => s.GetOffersAsync(maya, new GridQuery(), default))).Data!;
        offers.TotalCount.Should().Be(5);
        offers.Items.Should().OnlyContain(o => o.Student.StudentId == maya);

        (await _host.Tabs(luis, s => s.GetClaimsAsync(maya, default))).Success.Should().BeTrue();

        var guardian = (await _host.Tabs(luis, s => s.GetGuardiansAsync(maya, default))).Data!.Should().ContainSingle().Subject;
        guardian.GuardianName.Should().Be("Ana Santos");
        guardian.Relationship.Should().Be("Mother");
        guardian.Status.Should().Be(GuardianAccessStatus.Active);

        var history = (await _host.Tabs(luis, s => s.GetHistoryAsync(maya, 1, default))).Data!;
        history.Page.Should().Be(1);
        history.PageSize.Should().Be(Student360Service.HistoryPageSize);
        history.Items.Should().BeInDescendingOrder(a => a.OccurredAt);
    }

    [Fact]
    public async Task Notification_log_tab_lists_only_the_students_emails_newest_first_without_the_body()
    {
        await _host.SeedAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);
        var other = await _host.Query(db => db.Students.Where(s => s.Id != maya).Select(s => s.Id).FirstAsync());
        var now = new DateTime(2026, 12, 16, 15, 0, 0, DateTimeKind.Utc);
        await _host.Query(async db =>
        {
            db.NotificationLogs.AddRange(
                Log(maya, "Older", now.AddHours(-2), NotificationLogStatus.Sent),
                Log(maya, "Newer", now, NotificationLogStatus.Failed, "Refused."),
                Log(other, "Someone else", now, NotificationLogStatus.Sent));
            await db.SaveChangesAsync();
            return 0;
        });

        var page = (await _host.Tabs(await _host.ReadOnlyAsync(), s => s.GetNotificationLogAsync(maya, 1, default))).Data!;

        page.TotalCount.Should().Be(2);
        page.PageSize.Should().Be(Student360Service.NotificationLogPageSize);
        page.Items.Select(i => i.Subject).Should().Equal("Newer", "Older");
        page.Items[0].Status.Should().Be(NotificationLogStatus.Failed);
        page.Items[0].ErrorMessage.Should().Be("Refused.");
    }

    [Fact]
    public async Task Notification_log_detail_shows_the_body_and_is_404_for_another_students_email()
    {
        await _host.SeedAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);
        var other = await _host.Query(db => db.Students.Where(s => s.Id != maya).Select(s => s.Id).FirstAsync());
        var now = new DateTime(2026, 12, 16, 15, 0, 0, DateTimeKind.Utc);
        var mine = Log(maya, "Mine", now, NotificationLogStatus.Sent);
        var theirs = Log(other, "Theirs", now, NotificationLogStatus.Sent);
        await _host.Query(async db =>
        {
            db.NotificationLogs.AddRange(mine, theirs);
            await db.SaveChangesAsync();
            return 0;
        });
        var readOnly = await _host.ReadOnlyAsync();

        var detail = (await _host.Tabs(readOnly, s => s.GetNotificationLogEntryAsync(maya, mine.Id, default))).Data!;

        detail.Subject.Should().Be("Mine");
        detail.BodyHtml.Should().Be("<p>Private body</p>");
        (await _host.Tabs(readOnly, s => s.GetNotificationLogEntryAsync(maya, theirs.Id, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Tabs(readOnly, s => s.GetNotificationLogEntryAsync(maya, Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task Tasks_documents_and_messages_tabs_show_only_the_students_own_records()
    {
        await _host.SeedAsync();
        var readOnly = await _host.ReadOnlyAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);
        var requests = await _host.Query(db => db.DocumentRequests.CountAsync(r => r.StudentId == maya));
        var threads = await _host.Query(db => db.MessageThreads.CountAsync(t => t.StudentId == maya));
        var readBefore = await _host.Query(db => db.Messages.CountAsync(m => m.Thread.StudentId == maya && m.ReadByStaffAt != null));

        var tab = (await _host.Tabs(readOnly, s => s.GetTasksDocumentsAsync(maya, default))).Data!;
        var messages = (await _host.Tabs(readOnly, s => s.GetMessagesAsync(maya, default))).Data!;

        tab.Requests.Should().HaveCount(requests).And.OnlyContain(r => r.StudentId == maya);
        tab.Requests.Should().BeInDescendingOrder(r => r.RequestedAt);
        messages.Should().HaveCount(threads).And.OnlyContain(t => t.StudentId == maya && t.Messages.Count > 0);
        messages.Should().BeInDescendingOrder(t => t.LastMessageAt);
        (await _host.Query(db => db.Messages.CountAsync(m => m.Thread.StudentId == maya && m.ReadByStaffAt != null)))
            .Should().Be(readBefore, "opening the tab marks nothing read");
    }

    [Fact]
    public async Task Tabs_return_404_for_an_unknown_student_and_for_callers_who_are_not_DHE_staff()
    {
        await _host.SeedAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);
        var college = FakeCurrentUser.Staff("dana", RoleConstants.InstitutionUser);
        college.InstitutionId = Guid.NewGuid();

        (await _host.Tabs(await _host.LuisAsync(), s => s.GetProfileAsync(Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Tabs(college, s => s.GetProfileAsync(maya, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Tabs(college, s => s.GetOffersAsync(maya, new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Tabs(college, s => s.GetGuardiansAsync(maya, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Tabs(college, s => s.GetHistoryAsync(maya, 1, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Tabs(college, s => s.GetNotificationLogAsync(maya, 1, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Tabs(college, s => s.GetNotificationLogEntryAsync(maya, Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Tabs(await _host.LuisAsync(), s => s.GetNotificationLogAsync(Guid.NewGuid(), 1, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Tabs(college, s => s.GetTasksDocumentsAsync(maya, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Tabs(college, s => s.GetMessagesAsync(maya, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Tabs(await _host.LuisAsync(), s => s.GetMessagesAsync(Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task Edit_contact_saves_the_fields_audits_them_with_the_reason_and_shows_in_history()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);
        var request = Contact("maya.new@example.org", "978-555-0199", smsOptIn: true);

        var result = await _host.Tabs(luis, s => s.UpdateContactAsync(maya, request, default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Contact.Should().Be(new StudentContactDto("Mia", "maya.new@example.org", "978-555-0199", true, "es"));
        var student = await _host.Query(db => db.Students.SingleAsync(s => s.Id == maya));
        student.Email.Should().Be("maya.new@example.org");
        student.PreferredLanguage.Should().Be("es");
        student.ProfileCompletenessPercent.Should().Be(result.Data.Form!.CompletenessPercent);

        var audit = await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == Student360Service.AuditEditContact && a.EntityId == maya));
        audit.Reason.Should().Be(Reason);
        var history = (await _host.Tabs(luis, s => s.GetHistoryAsync(maya, 1, default))).Data!;
        history.Items.Should().Contain(a => a.Action == Student360Service.AuditEditContact);
    }

    [Fact]
    public async Task Edit_contact_turns_SMS_off_when_the_mobile_phone_is_cleared()
    {
        await _host.SeedAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);

        var result = await _host.Tabs(await _host.ErinAsync(), s => s.UpdateContactAsync(maya, Contact("maya@example.org", " ", smsOptIn: true), default));

        result.Data!.Contact.MobilePhone.Should().BeNull();
        result.Data.Contact.SmsOptIn.Should().BeFalse();
    }

    [Fact]
    public async Task Edit_contact_refuses_read_only_users_a_short_reason_and_an_unknown_language()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);

        (await _host.Tabs(await _host.ReadOnlyAsync(), s => s.UpdateContactAsync(maya, Contact("a@example.org", null, false), default)))
            .Kind.Should().Be(ServiceResultKind.Forbidden);

        var shortReason = Contact("a@example.org", null, false);
        shortReason.Reason = "short";
        (await _host.Tabs(luis, s => s.UpdateContactAsync(maya, shortReason, default))).ErrorCode.Should().Be(ErrorCodes.ReasonRequired);

        var badLanguage = Contact("a@example.org", null, false);
        badLanguage.PreferredLanguage = "xx";
        var invalid = await _host.Tabs(luis, s => s.UpdateContactAsync(maya, badLanguage, default));
        invalid.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        invalid.Errors.Should().ContainKey("preferredLanguage");

        (await _host.Tabs(luis, s => s.UpdateContactAsync(Guid.NewGuid(), Contact("a@example.org", null, false), default)))
            .Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Query(db => db.Students.Where(s => s.Id == maya).Select(s => s.PreferredLanguage).SingleAsync())).Should().Be("en");
    }

    private static UpdateStudentContactRequest Contact(string? email, string? mobilePhone, bool smsOptIn) => new()
    {
        PreferredName = " Mia ",
        Email = email,
        MobilePhone = mobilePhone,
        SmsOptIn = smsOptIn,
        PreferredLanguage = "ES",
        Reason = Reason,
    };
}
