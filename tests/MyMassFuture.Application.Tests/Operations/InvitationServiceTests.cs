using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Services;
using MyMassFuture.Application.Services.Auth;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Application.Tests.Auth;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Linking;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// Import, send and accept. Accepting creates a signed-in account only: the record stays unlinked until the student finds
/// it and answers the identity questions (LinkingServiceTests covers those).
/// </summary>
public sealed class InvitationServiceTests : IDisposable
{
    private const string InviteeEmail = "invitee@example.org";
    private const string StrongPassword = "Harbor-Lights-2026";

    private readonly OperationsTestHost _host = new();
    private readonly RecordingEmailSender _email = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Import_sets_contacts_by_sasid_and_reports_the_rows_it_left_out()
    {
        await _host.SeedAsync();
        var sasid = await _host.Query(db => db.Students.Where(s => s.UserId == null && s.LinkStatus == LinkStatus.NotLinked).Select(s => s.Sasid).FirstAsync());
        var csv = $"SASID,Email,Phone\n{sasid},New.Person@Example.org,+19785550100\n0000000000,x@example.org,\n";

        var result = await ActAsync(await _host.ErinAsync(), s => ImportAsync(s, csv));

        result.Data!.Updated.Should().Be(1);
        result.Data.Skipped.Should().ContainSingle(r => r.Name == "Row 3");
        (await _host.Query(db => db.Students.Where(s => s.Sasid == sasid).Select(s => s.Email).SingleAsync())).Should().Be("new.person@example.org");
    }

    [Fact]
    public async Task Import_and_send_are_refused_to_read_only_staff()
    {
        await _host.SeedAsync();
        var readOnly = await _host.ReadOnlyAsync();

        (await ActAsync(readOnly, s => ImportAsync(s, "SASID,Email\n"))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await ActAsync(readOnly, s => s.SendAsync(new SendInvitationsRequest([Guid.NewGuid()]), default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task Send_emails_a_link_to_a_student_with_an_address_and_skips_a_linked_one()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var open = await _host.Query(db => db.Students.Where(s => s.UserId == null && s.LinkStatus == LinkStatus.NotLinked).Select(s => new { s.Id, s.Sasid }).FirstAsync());
        var linked = await _host.Query(db => db.Students.Where(s => s.UserId != null).Select(s => s.Id).FirstAsync());
        await ActAsync(erin, s => ImportAsync(s, $"SASID,Email\n{open.Sasid},invitee@example.org\n"));

        var result = await ActAsync(erin, s => s.SendAsync(new SendInvitationsRequest([open.Id, linked]), default));

        result.Data!.Sent.Should().Be(1);
        result.Data.Skipped.Should().ContainSingle();
        _email.Sent.Should().ContainSingle(m => m.To == "invitee@example.org" && m.HtmlBody.Contains("/invite?token="));
        (await _host.Query(db => db.StudentInvitations.CountAsync(i => i.StudentId == open.Id))).Should().Be(1);
    }

    [Fact]
    public async Task Accept_creates_a_signed_in_account_and_leaves_the_record_unlinked()
    {
        var (studentId, token) = await InviteAsync();

        var result = await ActAsync(new FakeCurrentUser(), s => s.AcceptAsync(new AcceptInvitationRequest(token, StrongPassword), default));

        result.Success.Should().BeTrue(result.Message);
        var session = result.Data!;
        session.User.Email.Should().Be(InviteeEmail);
        session.User.Student!.StudentId.Should().BeNull();
        session.User.Student.LinkStatus.Should().Be(LinkStatus.NotLinked);
        FakeCurrentUser.FromAccessToken(session.AccessToken).StudentId.Should().BeNull("the token carries student_id only once the record is linked");

        var student = await _host.Query(db => db.Students.Where(s => s.Id == studentId).Select(s => new { s.UserId, s.LinkStatus, s.LinkedAt }).SingleAsync());
        student.UserId.Should().BeNull();
        student.LinkStatus.Should().Be(LinkStatus.NotLinked);
        student.LinkedAt.Should().BeNull();

        var account = await _host.Query(db => db.AppUsers.Where(u => u.Email == InviteeEmail).Select(u => new { u.Id, u.EmailVerifiedAt }).SingleAsync());
        account.Id.Should().Be(session.User.UserId);
        account.EmailVerifiedAt.Should().NotBeNull("the invitation reached this address");
        (await _host.Query(db => db.StudentInvitations.Where(i => i.StudentId == studentId).Select(i => i.AcceptedAt).SingleAsync())).Should().NotBeNull();
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.Action == InvitationService.AuditAccepted && a.EntityId == studentId))).Should().Be(1);
    }

    [Fact]
    public async Task The_invited_account_finds_its_record_and_is_still_not_linked_before_the_questions()
    {
        var (studentId, token) = await InviteAsync();
        var session = (await ActAsync(new FakeCurrentUser(), s => s.AcceptAsync(new AcceptInvitationRequest(token, StrongPassword), default))).Data!;
        var caller = FakeCurrentUser.FromAccessToken(session.AccessToken);
        var record = await _host.Query(db => db.Students.Where(s => s.Id == studentId).Select(s => new { s.FirstName, s.LastName, s.DateOfBirth }).SingleAsync());

        var found = await _host.Linking(caller, s => s.FindRecordAsync(new FindRecordRequest(record.FirstName, record.LastName, record.DateOfBirth, InviteeEmail), default));

        found.Data!.Result.Should().Be(FindRecordResponse.Matched);
        (await _host.Query(db => db.Students.Where(s => s.Id == studentId).Select(s => s.UserId).SingleAsync())).Should().BeNull("only the identity questions link the record");
    }

    [Fact]
    public async Task Student_360_shows_the_invitation_as_sent_then_accepted_until_the_record_is_linked()
    {
        var (studentId, token) = await InviteAsync();
        var erin = await _host.ErinAsync();

        var sent = (await _host.Records(erin, s => s.GetAsync(studentId, default))).Data!.Invitation;
        sent!.Status.Should().Be(StudentInvitationSummaryDto.Sent);
        sent.Email.Should().Be(InviteeEmail);

        await ActAsync(new FakeCurrentUser(), s => s.AcceptAsync(new AcceptInvitationRequest(token, StrongPassword), default));

        var accepted = (await _host.Records(erin, s => s.GetAsync(studentId, default))).Data!;
        accepted.LinkStatus.Should().Be(LinkStatus.NotLinked);
        accepted.Invitation!.Status.Should().Be(StudentInvitationSummaryDto.Accepted);
        accepted.Invitation.AcceptedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task An_invitation_works_once()
    {
        var (_, token) = await InviteAsync();
        (await ActAsync(new FakeCurrentUser(), s => s.AcceptAsync(new AcceptInvitationRequest(token, StrongPassword), default))).Success.Should().BeTrue();

        var again = await ActAsync(new FakeCurrentUser(), s => s.AcceptAsync(new AcceptInvitationRequest(token, StrongPassword), default));

        again.ErrorCode.Should().Be(AuthErrorCodes.TokenInvalid);
        (await _host.Query(db => db.AppUsers.CountAsync(u => u.Email == InviteeEmail))).Should().Be(1);
    }

    [Fact]
    public async Task A_weak_password_or_unknown_token_creates_no_account()
    {
        var (studentId, token) = await InviteAsync();

        (await ActAsync(new FakeCurrentUser(), s => s.AcceptAsync(new AcceptInvitationRequest(token, "short1"), default)))
            .ErrorCode.Should().Be(AuthErrorCodes.WeakPassword);
        (await ActAsync(new FakeCurrentUser(), s => s.AcceptAsync(new AcceptInvitationRequest("not-a-real-token", StrongPassword), default)))
            .ErrorCode.Should().Be(AuthErrorCodes.TokenInvalid);

        (await _host.Query(db => db.AppUsers.CountAsync(u => u.Email == InviteeEmail))).Should().Be(0);
        (await _host.Query(db => db.StudentInvitations.Where(i => i.StudentId == studentId).Select(i => i.AcceptedAt).SingleAsync())).Should().BeNull();
    }

    [Fact]
    public async Task Accept_is_refused_when_the_record_was_linked_after_the_invitation_was_sent()
    {
        var (studentId, token) = await InviteAsync();
        var other = await _host.Query(db => db.AppUsers
            .Where(u => u.Email != InviteeEmail && !db.Students.Any(s => s.UserId == u.Id) && !db.Guardians.Any(g => g.UserId == u.Id))
            .Select(u => u.Id)
            .FirstAsync());
        await _host.Query(async db =>
        {
            var student = await db.Students.SingleAsync(s => s.Id == studentId);
            student.UserId = other;
            student.LinkStatus = LinkStatus.LinkedByDhe;
            return await db.SaveChangesAsync();
        });

        var result = await ActAsync(new FakeCurrentUser(), s => s.AcceptAsync(new AcceptInvitationRequest(token, StrongPassword), default));

        result.ErrorCode.Should().Be(LinkErrorCodes.NoCandidate);
        (await _host.Query(db => db.AppUsers.CountAsync(u => u.Email == InviteeEmail))).Should().Be(0);
    }

    /// <summary>Erin imports an address for an unlinked student and sends the invitation: the student and the emailed token.</summary>
    private async Task<(Guid StudentId, string Token)> InviteAsync()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var open = await _host.Query(db => db.Students
            .Where(s => s.UserId == null && s.LinkStatus == LinkStatus.NotLinked && s.IsActive)
            .OrderBy(s => s.Sasid)
            .Select(s => new { s.Id, s.Sasid })
            .FirstAsync());
        await ActAsync(erin, s => ImportAsync(s, $"SASID,Email\n{open.Sasid},{InviteeEmail}\n"));
        (await ActAsync(erin, s => s.SendAsync(new SendInvitationsRequest([open.Id]), default))).Data!.Sent.Should().Be(1);
        return (open.Id, _email.LastToken());
    }

    private static async Task<Core.Models.ServiceResult<ImportContactsResultDto>> ImportAsync(InvitationService service, string csv)
    {
        var bytes = Encoding.UTF8.GetBytes(csv);
        using var stream = new MemoryStream(bytes);
        return await service.ImportContactsAsync("contacts.csv", bytes.Length, stream, default);
    }

    private async Task<T> ActAsync<T>(FakeCurrentUser user, Func<InvitationService, Task<T>> act)
    {
        _host.Db.CurrentUser = user;
        await using var context = _host.Db.NewContext();
        var accounts = new AccountRepository(context);
        var sessions = new AccountSessionFactory(
            accounts, new TokenService(Options.Create(OperationsTestHost.Jwt), _host.Db.Clock), _host.Db.Clock, user, _host.Db.AuditContext, new FakeAppEnvironment());
        var service = new InvitationService(
            new InvitationRepository(context), new ClaimRepository(context), accounts, sessions,
            new PasswordHasher<AppUser>(), new EmailComposer(new ContentRepository(context)), _email, new UnitOfWork(context),
            user, _host.Db.AuditContext, _host.Db.Clock,
            Options.Create(new AppLinkSettings { PortalUrl = ClaimServices.PortalUrl, ConsoleUrl = "https://console.example.test" }),
            NullLogger<InvitationService>.Instance);
        return await act(service);
    }
}
