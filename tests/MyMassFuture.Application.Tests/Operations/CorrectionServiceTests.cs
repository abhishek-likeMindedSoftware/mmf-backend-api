using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Seeding;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.DTOs.WorkItems;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>Profile corrections in the console (DHE_CONSOLE_PLAN.md section 8.3, 03-business-rules.md section 2) over the seeded requests.</summary>
public sealed class CorrectionServiceTests : IDisposable
{
    private const string Note = "Checked against the birth certificate the student sent.";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task The_grid_opens_on_the_seeded_requests_oldest_first_each_with_its_work_item()
    {
        await _host.SeedAsync();

        var page = await _host.Corrections(await _host.LuisAsync(), s => s.GetPageAsync(new GridQuery { Filter = ["status:in:Submitted|InReview"] }, default));

        page.Success.Should().BeTrue(page.Message);
        page.Data!.TotalCount.Should().Be(CorrectionSeed.Requests);
        page.Data.Items.Should().BeInAscendingOrder(c => c.SubmittedAt);
        page.Data.Items.Should().OnlyContain(c => c.WorkItemNumber != null && c.Actions.All(a => a.Allowed));
        page.Data.Items.Select(c => c.FieldName).Should().BeEquivalentTo(
            [StudentCorrections.LastName, StudentCorrections.MiddleName, StudentCorrections.DateOfBirth, StudentCorrections.GraduationYear, StudentCorrections.HighSchool]);
        page.Data.Items.Single(c => c.FieldName == StudentCorrections.LastName).FieldLabel.Should().Be("Legal last name");
    }

    [Fact]
    public async Task Approve_writes_the_value_resolves_the_work_item_tells_the_student_and_audits_the_note()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var correction = await SeededAsync(StudentCorrections.LastName);

        var result = await _host.Corrections(luis, s => s.ApproveAsync(correction.Id, new ResolveCorrectionRequest(Note), default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Status.Should().Be(ChangeRequestStatus.Approved);
        result.Data.ReviewedBy.Should().Be("Luis Ortega");
        result.Data.ReviewedAt.Should().Be(_host.Db.Clock.UtcNow);
        result.Data.ResolutionNote.Should().Be(Note);
        result.Data.Actions.Should().OnlyContain(a => !a.Allowed);

        (await _host.Query(db => db.Students.Where(s => s.Id == correction.StudentId).Select(s => s.LastName).SingleAsync()))
            .Should().Be(correction.RequestedValue);
        var account = await _host.Query(db => db.Students.Where(s => s.Id == correction.StudentId)
            .Select(s => new { s.User!.LastName, s.User.DisplayName, Shown = s.PreferredName ?? s.FirstName }).SingleAsync());
        account.LastName.Should().Be(correction.RequestedValue);
        account.DisplayName.Should().Be($"{account.Shown} {correction.RequestedValue}");
        var item = await _host.Query(db => db.WorkQueueItems.SingleAsync(w => w.Id == correction.WorkQueueItemId));
        item.Status.Should().Be(WorkItemStatus.Resolved);
        item.ResolutionNote.Should().Contain(Note);
        (await _host.Query(db => db.Notifications.CountAsync(n => n.StudentId == correction.StudentId && n.LinkUrl == CorrectionService.PortalProfileRoute)))
            .Should().Be(1);
        (await _host.Query(db => db.ClaimEvents.CountAsync(e => e.StudentId == correction.StudentId && e.EventType == ClaimEventType.ProfileUpdated)))
            .Should().BeGreaterThan(0);

        var audit = await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == CorrectionService.AuditApprove && a.EntityId == correction.Id));
        audit.Reason.Should().Be(Note);
        (await _host.Query(db => db.AuditLogs.AnyAsync(a => a.EntityId == correction.StudentId && a.FieldName == nameof(Student.LastName) && a.Reason == Note)))
            .Should().BeTrue();

        var again = await _host.Corrections(luis, s => s.ApproveAsync(correction.Id, new ResolveCorrectionRequest(Note), default));
        again.ErrorCode.Should().Be(CorrectionErrorCodes.AlreadyResolved);
    }

    [Fact]
    public async Task Approve_moves_the_student_to_the_requested_high_school_and_corrects_the_date_of_birth()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var school = await SeededAsync(StudentCorrections.HighSchool);
        var birth = await SeededAsync(StudentCorrections.DateOfBirth);

        (await _host.Corrections(erin, s => s.ApproveAsync(school.Id, new ResolveCorrectionRequest(Note), default))).Success.Should().BeTrue();
        (await _host.Corrections(erin, s => s.ApproveAsync(birth.Id, new ResolveCorrectionRequest(Note), default))).Success.Should().BeTrue();

        (await _host.Query(db => db.Students.Where(s => s.Id == school.StudentId).Select(s => s.HighSchool.Name).SingleAsync())).Should().Be(school.RequestedValue);
        (await _host.Query(db => db.Students.Where(s => s.Id == birth.StudentId).Select(s => s.DateOfBirth).SingleAsync()))
            .Should().Be(DateOnly.ParseExact(birth.RequestedValue, "yyyy-MM-dd"));
    }

    [Fact]
    public async Task Reject_keeps_the_record_and_tells_the_student_with_the_note()
    {
        await _host.SeedAsync();
        var correction = await SeededAsync(StudentCorrections.MiddleName);
        var before = await _host.Query(db => db.Students.Where(s => s.Id == correction.StudentId).Select(s => s.MiddleName).SingleAsync());

        var result = await _host.Corrections(await _host.LuisAsync(), s => s.RejectAsync(correction.Id, new ResolveCorrectionRequest(Note), default));

        result.Data!.Status.Should().Be(ChangeRequestStatus.Rejected);
        (await _host.Query(db => db.Students.Where(s => s.Id == correction.StudentId).Select(s => s.MiddleName).SingleAsync())).Should().Be(before);
        (await _host.Query(db => db.WorkQueueItems.Where(w => w.Id == correction.WorkQueueItemId).Select(w => w.Status).SingleAsync()))
            .Should().Be(WorkItemStatus.Resolved);
        var notice = await _host.Query(db => db.Notifications.SingleAsync(n => n.StudentId == correction.StudentId && n.LinkUrl == CorrectionService.PortalProfileRoute));
        notice.Body.Should().Contain(Note);
    }

    [Fact]
    public async Task A_value_that_cannot_be_written_is_refused_and_nothing_changes()
    {
        await _host.SeedAsync();
        var correction = await SeededAsync(StudentCorrections.HighSchool);
        await _host.Query(db => db.ProfileChangeRequests.Where(r => r.Id == correction.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.RequestedValue, "A school that does not exist")));

        var result = await _host.Corrections(await _host.LuisAsync(), s => s.ApproveAsync(correction.Id, new ResolveCorrectionRequest(Note), default));

        result.ErrorCode.Should().Be(CorrectionErrorCodes.ValueInvalid);
        (await _host.Query(db => db.ProfileChangeRequests.Where(r => r.Id == correction.Id).Select(r => r.Status).SingleAsync()))
            .Should().Be(ChangeRequestStatus.Submitted);
        (await _host.Query(db => db.WorkQueueItems.Where(w => w.Id == correction.WorkQueueItemId).Select(w => w.Status).SingleAsync()))
            .Should().NotBe(WorkItemStatus.Resolved);
    }

    [Fact]
    public async Task Approve_and_reject_refuse_a_short_note_read_only_users_colleges_and_unknown_requests()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var correction = await SeededAsync(StudentCorrections.GraduationYear);
        var college = await _host.InstitutionUserAsync();

        (await _host.Corrections(luis, s => s.ApproveAsync(correction.Id, new ResolveCorrectionRequest("short"), default)))
            .ErrorCode.Should().Be(ErrorCodes.NoteRequired);
        (await _host.Corrections(await _host.ReadOnlyAsync(), s => s.RejectAsync(correction.Id, new ResolveCorrectionRequest(Note), default)))
            .Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Corrections(college, s => s.ApproveAsync(correction.Id, new ResolveCorrectionRequest(Note), default)))
            .Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Corrections(college, s => s.GetPageAsync(new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Corrections(luis, s => s.RejectAsync(Guid.NewGuid(), new ResolveCorrectionRequest(Note), default)))
            .Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Query(db => db.ProfileChangeRequests.Where(r => r.Id == correction.Id).Select(r => r.Status).SingleAsync()))
            .Should().Be(ChangeRequestStatus.Submitted);
    }

    [Fact]
    public async Task The_Student_360_tab_lists_the_students_requests_and_read_only_users_see_why_they_cannot_act()
    {
        await _host.SeedAsync();
        var correction = await SeededAsync(StudentCorrections.LastName);

        var rows = (await _host.Corrections(await _host.ReadOnlyAsync(), s => s.GetForStudentAsync(correction.StudentId, default))).Data!;

        var row = rows.Should().ContainSingle().Subject;
        row.Id.Should().Be(correction.Id);
        row.Actions.Should().OnlyContain(a => !a.Allowed && a.Reason != null);
        (await _host.Corrections(await _host.InstitutionUserAsync(), s => s.GetForStudentAsync(correction.StudentId, default)))
            .Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Corrections(await _host.LuisAsync(), s => s.GetForStudentAsync(Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task The_work_item_shows_the_request_with_approve_and_reject()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var correction = await SeededAsync(StudentCorrections.LastName);

        var detail = (await _host.WorkItems(luis, s => s.GetAsync(correction.WorkQueueItemId!.Value, default))).Data!;

        detail.Related.Should().BeOfType<CorrectionRelatedDto>().Which.Correction.Id.Should().Be(correction.Id);
        detail.Actions.Should().Contain(a => a.Action == WorkItemService.ActionApproveCorrection && a.Allowed);
        detail.Actions.Should().Contain(a => a.Action == WorkItemService.ActionRejectCorrection && a.Allowed);
    }

    [Theory]
    [InlineData("12 Elm St, Salem, MA 01970", "12 Elm St", null, "Salem", "MA", "01970")]
    [InlineData("12 Elm St, Apt 2, Salem, ma 01970-1234", "12 Elm St", "Apt 2", "Salem", "MA", "01970-1234")]
    public void An_address_is_read_back_from_the_form_the_portal_sends(string requested, string line1, string? line2, string city, string state, string zip)
    {
        var student = new Student();

        StudentCorrections.Apply(student, StudentCorrections.Address, requested, null, new DateOnly(2026, 12, 15)).Should().BeNull();

        student.AddressLine1.Should().Be(line1);
        student.AddressLine2.Should().Be(line2);
        student.City.Should().Be(city);
        student.State.Should().Be(state);
        student.PostalCode.Should().Be(zip);
        StudentCorrections.CurrentValue(student, StudentCorrections.Address).Should().Be(StudentCorrections.FormatAddress(line1, line2, city, state, zip));
    }

    [Theory]
    [InlineData(StudentCorrections.Address, "12 Elm St, Salem")]
    [InlineData(StudentCorrections.Address, "12 Elm St, Salem, XX 01970")]
    [InlineData(StudentCorrections.DateOfBirth, "2030-01-01")]
    [InlineData(StudentCorrections.DateOfBirth, "not a date")]
    [InlineData(StudentCorrections.GraduationYear, "1990")]
    [InlineData(StudentCorrections.HighSchool, "Any school")]
    public void Values_that_do_not_fit_the_field_are_refused(string field, string requested)
    {
        StudentCorrections.Apply(new Student(), field, requested, highSchoolId: null, new DateOnly(2026, 12, 15)).Should().NotBeNull();
    }

    private Task<ProfileChangeRequest> SeededAsync(string field) =>
        _host.Query(db => db.ProfileChangeRequests.AsNoTracking().SingleAsync(r => r.FieldName == field));
}
