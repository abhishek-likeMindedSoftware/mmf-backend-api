using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Application.Tests.Auth;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>The Student 360 header actions that reach the student: Resend confirmation and View as student (DHE_CONSOLE_PLAN.md section 8.3).</summary>
public sealed class StudentActionServiceTests : IDisposable
{
    private const string Reason = "The student says the confirmation email never arrived.";
    private const string MayaSasid = "1012345678";
    private const string JordanSasid = "1023456789";

    private readonly OperationsTestHost _host = new();
    private readonly RecordingEmailSender _email = new();

    public void Dispose() => _host.Dispose();

    private sealed record SubmittedClaim(Guid Id, Guid StudentId, string ClaimNumber, string? ContactEmail);

    private Task<SubmittedClaim> SubmittedClaimAsync() =>
        _host.Query(db => db.Claims
            .Where(c => (c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.Delivered || c.Status == ClaimStatus.Acknowledged) && c.ContactEmail != null)
            .OrderBy(c => c.ClaimNumber)
            .Select(c => new SubmittedClaim(c.Id, c.StudentId, c.ClaimNumber, c.ContactEmail))
            .FirstAsync());

    private Task<Guid> StudentWithoutClaimAsync() =>
        _host.Query(db => db.Students
            .Where(s => !db.Claims.Any(c => c.StudentId == s.Id && c.Status != ClaimStatus.Draft && c.Status != ClaimStatus.Withdrawn))
            .OrderBy(s => s.Sasid)
            .Select(s => s.Id)
            .FirstAsync());

    [Fact]
    public async Task Resend_sends_the_claim_confirmation_to_the_claim_contact_email_and_is_audited()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var claim = await SubmittedClaimAsync();

        var result = await _host.Actions(await _host.LuisAsync(), _email, s => s.ResendConfirmationAsync(claim.StudentId, new ReasonRequest(Reason), default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.SentAt.Should().Be(_host.Db.Clock.UtcNow);
        var sent = _email.Sent.Should().ContainSingle().Which;
        sent.To.Should().Be(claim.ContactEmail);
        sent.HtmlBody.Should().Contain(claim.ClaimNumber);
        var audit = await _host.Query(db => db.AuditLogs.SingleAsync(a => a.Action == StudentActionService.AuditResendConfirmation));
        audit.EntityId.Should().Be(claim.Id);
        audit.Reason.Should().Be(Reason);
    }

    [Fact]
    public async Task Resend_refuses_read_only_users_a_short_reason_no_submitted_claim_and_an_unknown_student()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var claim = await SubmittedClaimAsync();
        var luis = await _host.LuisAsync();
        var noClaim = await StudentWithoutClaimAsync();

        (await _host.Actions(await _host.ReadOnlyAsync(), _email, s => s.ResendConfirmationAsync(claim.StudentId, new ReasonRequest(Reason), default)))
            .Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Actions(luis, _email, s => s.ResendConfirmationAsync(claim.StudentId, new ReasonRequest("short"), default)))
            .ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        (await _host.Actions(luis, _email, s => s.ResendConfirmationAsync(noClaim, new ReasonRequest(Reason), default)))
            .ErrorCode.Should().Be(ErrorCodes.NoSubmittedClaim);
        (await _host.Actions(luis, _email, s => s.ResendConfirmationAsync(Guid.NewGuid(), new ReasonRequest(Reason), default)))
            .Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Actions(await _host.InstitutionUserAsync(), _email, s => s.ResendConfirmationAsync(claim.StudentId, new ReasonRequest(Reason), default)))
            .Kind.Should().Be(ServiceResultKind.NotFound);
        _email.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task View_as_student_issues_a_five_minute_read_only_token_naming_the_staff_user()
    {
        await _host.SeedAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);
        var readOnly = await _host.ReadOnlyAsync();

        var result = await _host.Actions(readOnly, _email, s => s.CreatePreviewTokenAsync(maya, default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.ExpiresAt.Should().Be(_host.Db.Clock.UtcNow.AddMinutes(ITokenService.PreviewTokenMinutes));
        var token = new JsonWebTokenHandler().ReadJsonWebToken(result.Data.Token);
        token.GetClaim(MmfClaimTypes.Scope).Value.Should().Be(TokenScopes.Preview);
        token.GetClaim(MmfClaimTypes.StudentId).Value.Should().Be(maya.ToString());
        token.GetClaim(MmfClaimTypes.App).Value.Should().Be(AppNames.Portal);
        token.GetClaim(MmfClaimTypes.Role).Value.Should().Be(RoleConstants.Student);
        token.GetClaim(MmfClaimTypes.Subject).Value.Should().Be(readOnly.UserId!.Value.ToString());
        token.GetClaim(MmfClaimTypes.Actor).Value.Should().Be(readOnly.UserName);
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.Action == StudentActionService.AuditViewAsStudent && a.EntityId == maya))).Should().Be(1);
    }

    [Fact]
    public async Task View_as_student_needs_a_linked_record_and_a_staff_caller()
    {
        await _host.SeedAsync();
        var jordan = await _host.StudentIdAsync(JordanSasid);
        var maya = await _host.StudentIdAsync(MayaSasid);

        (await _host.Actions(await _host.LuisAsync(), _email, s => s.CreatePreviewTokenAsync(jordan, default))).ErrorCode.Should().Be(LinkErrorCodes.StudentNotLinked);
        (await _host.Actions(await _host.InstitutionUserAsync(), _email, s => s.CreatePreviewTokenAsync(maya, default))).Kind.Should().Be(ServiceResultKind.NotFound);
        (await _host.Actions(await _host.LuisAsync(), _email, s => s.CreatePreviewTokenAsync(Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task The_360_header_offers_the_claim_actions_by_role()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var claim = await SubmittedClaimAsync();
        var noClaim = await StudentWithoutClaimAsync();

        var analyst = (await _host.Records(await _host.LuisAsync(), s => s.GetAsync(claim.StudentId, default))).Data!;
        var readOnly = (await _host.Records(await _host.ReadOnlyAsync(), s => s.GetAsync(claim.StudentId, default))).Data!;
        var without = (await _host.Records(await _host.ErinAsync(), s => s.GetAsync(noClaim, default))).Data!;

        analyst.SubmittedClaimNumber.Should().Be(claim.ClaimNumber);
        analyst.Actions.Should().Contain(a => a.Action == StudentRecordService.ActionResendConfirmation && a.Allowed);
        analyst.Actions.Should().Contain(a => a.Action == StudentRecordService.ActionWithdrawClaim && !a.Allowed
            && a.Reason == "Only a Program Administrator can withdraw a claim.");
        readOnly.Actions.Should().Contain(a => a.Action == StudentRecordService.ActionResendConfirmation && !a.Allowed);
        without.SubmittedClaimNumber.Should().BeNull();
        without.Actions.Should().Contain(a => a.Action == StudentRecordService.ActionWithdrawClaim && !a.Allowed && a.Reason == "The student has no submitted claim.");
        without.Actions.Should().Contain(a => a.Action == StudentRecordService.ActionResendConfirmation && !a.Allowed);
    }
}
