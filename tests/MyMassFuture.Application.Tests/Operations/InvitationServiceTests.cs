using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Services;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Application.Tests.Auth;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>Import and send; accepting is covered by the endpoint's session pieces in AccountServiceTests and by hand.</summary>
public sealed class InvitationServiceTests : IDisposable
{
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
        // Sessions are only used by Accept, which these tests do not call.
        var service = new InvitationService(
            new InvitationRepository(context), new ClaimRepository(context), new AccountRepository(context), null!,
            new PasswordHasher<AppUser>(), new EmailComposer(new ContentRepository(context)), _email, new UnitOfWork(context),
            user, _host.Db.AuditContext, _host.Db.Clock,
            Options.Create(new AppLinkSettings { PortalUrl = ClaimServices.PortalUrl, ConsoleUrl = "https://console.example.test" }),
            NullLogger<InvitationService>.Instance);
        return await act(service);
    }
}
