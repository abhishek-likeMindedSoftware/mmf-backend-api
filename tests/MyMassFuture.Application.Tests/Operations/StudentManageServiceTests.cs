using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>Add student and Delete student in the console, over the seeded students.</summary>
public sealed class StudentManageServiceTests : IDisposable
{
    private const string MayaSasid = "1012345678";
    private const string NewSasid = "9900000001";
    private const string Reason = "Added from the paper roster the district sent.";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Add_student_creates_an_unlinked_record_and_audits_the_reason()
    {
        await _host.SeedAsync();
        var request = await NewRequestAsync();

        var result = await _host.StudentManage(await _host.ErinAsync(), s => s.CreateAsync(request, default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.LinkStatus.Should().Be(LinkStatus.NotLinked);
        result.Data.SasidLast4.Should().Be("0001");
        var student = await _host.Query(db => db.Students.SingleAsync(s => s.Sasid == NewSasid));
        student.FirstName.Should().Be("Sam");
        student.PreferredLanguage.Should().Be("en");
        student.Email.Should().Be("sam.rivera@example.org");
        (await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == StudentManageService.AuditCreate && a.EntityId == student.Id))).Reason.Should().Be(Reason);
    }

    [Fact]
    public async Task Add_student_refuses_a_taken_SASID_or_email_a_bad_value_analysts_colleges_and_a_short_reason()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var request = await NewRequestAsync();

        (await _host.StudentManage(await _host.LuisAsync(), s => s.CreateAsync(request, default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.StudentManage(await _host.InstitutionUserAsync(), s => s.CreateAsync(request, default))).Kind.Should().Be(ServiceResultKind.NotFound);

        request.Reason = "short";
        (await _host.StudentManage(erin, s => s.CreateAsync(request, default))).ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        request.Reason = Reason;

        request.Sasid = MayaSasid;
        (await _host.StudentManage(erin, s => s.CreateAsync(request, default))).ErrorCode.Should().Be(LinkErrorCodes.StudentExists);
        request.Sasid = NewSasid;

        request.Email = await _host.Query(db => db.Students.Where(s => s.Email != null).Select(s => s.Email!).FirstAsync());
        (await _host.StudentManage(erin, s => s.CreateAsync(request, default))).ErrorCode.Should().Be(LinkErrorCodes.StudentExists);
        request.Email = null;

        request.HighSchoolCode = "NOPE";
        (await _host.StudentManage(erin, s => s.CreateAsync(request, default))).Errors.Should().ContainKey("highSchoolCode");
        request.HighSchoolCode = await _host.Query(db => db.HighSchools.Where(h => h.IsActive).Select(h => h.DeseOrgCode).FirstAsync());

        request.Sasid = "12";
        request.DateOfBirth = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1);
        var invalid = await _host.StudentManage(erin, s => s.CreateAsync(request, default));
        invalid.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        invalid.Errors.Should().ContainKeys("sasid", "dateOfBirth");
        (await _host.Query(db => db.Students.CountAsync(s => s.Sasid == NewSasid || s.Sasid == "12"))).Should().Be(0);
    }

    [Fact]
    public async Task Delete_student_soft_deletes_the_record_and_its_offers_and_audits_the_reason()
    {
        await _host.SeedAsync();
        var studentId = await UnlinkedStudentWithOffersAsync();

        var result = await _host.StudentManage(await _host.ErinAsync(), s => s.DeleteAsync(studentId, new ReasonRequest(Reason), default));

        result.Success.Should().BeTrue(result.Message);
        (await _host.Query(db => db.Students.AnyAsync(s => s.Id == studentId))).Should().BeFalse();
        (await _host.Query(db => db.Students.IgnoreQueryFilters().SingleAsync(s => s.Id == studentId))).IsDeleted.Should().BeTrue();
        (await _host.Query(db => db.Offers.IgnoreQueryFilters().Where(o => o.StudentId == studentId).AllAsync(o => o.IsDeleted))).Should().BeTrue();
        (await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == StudentManageService.AuditDelete && a.EntityId == studentId))).Reason.Should().Be(Reason);
        (await _host.StudentManage(await _host.ErinAsync(), s => s.DeleteAsync(studentId, new ReasonRequest(Reason), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task Delete_student_refuses_a_linked_record_a_claim_analysts_colleges_and_a_short_reason()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var erin = await _host.ErinAsync();
        var linked = await _host.Query(db => db.Students.Where(s => s.UserId != null).Select(s => s.Id).FirstAsync());
        var withClaim = await _host.Query(db => db.Claims.Where(c => c.Status != ClaimStatus.Withdrawn && c.Student.UserId == null).Select(c => c.StudentId).FirstOrDefaultAsync());
        var plain = await UnlinkedStudentWithOffersAsync();

        (await _host.StudentManage(erin, s => s.DeleteAsync(linked, new ReasonRequest(Reason), default))).ErrorCode.Should().Be(LinkErrorCodes.StudentLinked);
        if (withClaim != Guid.Empty)
        {
            (await _host.StudentManage(erin, s => s.DeleteAsync(withClaim, new ReasonRequest(Reason), default))).ErrorCode.Should().Be(LinkErrorCodes.StudentHasClaim);
        }

        (await _host.StudentManage(await _host.LuisAsync(), s => s.DeleteAsync(plain, new ReasonRequest(Reason), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.StudentManage(erin, s => s.DeleteAsync(plain, new ReasonRequest("short"), default))).ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        (await _host.StudentManage(await _host.InstitutionUserAsync(), s => s.DeleteAsync(plain, new ReasonRequest(Reason), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.StudentManage(erin, s => s.DeleteAsync(Guid.NewGuid(), new ReasonRequest(Reason), default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Query(db => db.Students.CountAsync(s => s.Id == linked || s.Id == plain))).Should().Be(2);
    }

    private async Task<CreateStudentRequest> NewRequestAsync() => new()
    {
        Sasid = NewSasid,
        FirstName = "Sam",
        LastName = "Rivera",
        DateOfBirth = new DateOnly(2009, 5, 14),
        HighSchoolCode = await _host.Query(db => db.HighSchools.Where(h => h.IsActive).Select(h => h.DeseOrgCode).FirstAsync()),
        GraduationYear = 2027,
        AddressLine1 = "12 Main Street",
        City = "Boston",
        State = "MA",
        PostalCode = "02108",
        Email = "Sam.Rivera@Example.org",
        Reason = Reason,
    };

    /// <summary>A student with no account and no claim who has offers, so the delete has offers to remove.</summary>
    private Task<Guid> UnlinkedStudentWithOffersAsync() =>
        _host.Query(db => db.Students
            .Where(s => s.UserId == null && db.Offers.Any(o => o.StudentId == s.Id) && !db.Claims.Any(c => c.StudentId == s.Id && c.Status != ClaimStatus.Withdrawn))
            .Select(s => s.Id)
            .FirstAsync());
}
