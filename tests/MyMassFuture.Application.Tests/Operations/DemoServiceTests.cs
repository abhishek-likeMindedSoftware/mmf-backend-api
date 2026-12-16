using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Services.Demo;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Services;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Demo;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>The Demo menu: the captured outbox and Reset demo, which puts the personas back with soft deletes only.</summary>
public sealed class DemoServiceTests : IDisposable
{
    private const string MayaSasid = "1012345678";
    private const string JordanSasid = "1023456789";
    private const string LinSasid = "1034567890";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static ResetDemoRequest Maya(string state) => new() { MayaState = state };

    [Fact]
    public async Task Reset_gives_maya_one_delivered_salem_state_claim_or_none_and_never_hard_deletes()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);

        var claimed = await _host.Demo(erin, d => d.ResetAsync(Maya(ResetDemoRequest.Claimed), default));
        claimed.Success.Should().BeTrue(claimed.Message);
        claimed.Data!.MayaState.Should().Be(ResetDemoRequest.Claimed);
        var claim = await _host.Query(db => db.Claims.Include(c => c.Institution).Include(c => c.Consents).SingleAsync(c => c.StudentId == maya));
        claim.Status.Should().Be(ClaimStatus.Delivered);
        claim.Institution.Code.Should().Be("SSU");
        claim.Consents.Should().Contain(c => c.GrantedBy == ConsentParty.Guardian);
        (await _host.Query(db => db.Deliveries.CountAsync(d => d.ClaimId == claim.Id && d.Status == DeliveryStatus.Delivered))).Should().Be(1);

        // Claimed again: the old claim goes and a new one takes its place.
        (await _host.Demo(erin, d => d.ResetAsync(Maya(ResetDemoRequest.Claimed), default))).Success.Should().BeTrue();
        (await _host.Query(db => db.Claims.CountAsync(c => c.StudentId == maya))).Should().Be(1);

        var fresh = await _host.Demo(erin, d => d.ResetAsync(Maya(ResetDemoRequest.Fresh), default));
        fresh.Success.Should().BeTrue(fresh.Message);
        (await _host.Query(db => db.Claims.AnyAsync(c => c.StudentId == maya))).Should().BeFalse();
        (await _host.Query(db => db.Offers.AnyAsync(o => o.StudentId == maya && o.Status == OfferStatus.Claimed))).Should().BeFalse();

        // Soft delete only: the removed claims and deliveries are still there, marked deleted.
        (await _host.Query(db => db.Claims.IgnoreQueryFilters().CountAsync(c => c.StudentId == maya && c.IsDeleted))).Should().Be(2);
        (await _host.Query(db => db.Deliveries.IgnoreQueryFilters().CountAsync(d => d.Claim.StudentId == maya && d.IsDeleted))).Should().Be(2);
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.Action == DemoService.AuditReset))).Should().Be(3);
    }

    [Fact]
    public async Task Reset_unlinks_jordan_locks_lin_again_and_reopens_her_work_item()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        await _host.Query(async db =>
        {
            var jordanEmail = DemoPersonas.Find("jordan")!.Email;
            var jordanUser = await db.AppUsers.Where(u => u.Email == jordanEmail).Select(u => u.Id).SingleAsync();
            var jordan = await db.Students.SingleAsync(s => s.Sasid == JordanSasid);
            jordan.UserId = jordanUser;
            jordan.LinkStatus = LinkStatus.LinkedByVerification;
            jordan.LinkedAt = DateTime.UtcNow;
            var lin = await db.Students.SingleAsync(s => s.Sasid == LinSasid);
            lin.LinkStatus = LinkStatus.NotLinked;
            var item = await db.WorkQueueItems.SingleAsync(w => w.Number == "WQ-1042");
            item.Status = WorkItemStatus.Resolved;
            item.ResolutionNote = "Unlocked after a call.";
            return await db.SaveChangesAsync();
        });

        var result = await _host.Demo(erin, d => d.ResetAsync(Maya(ResetDemoRequest.Fresh), default));

        result.Success.Should().BeTrue(result.Message);
        var students = await _host.Query(db => db.Students.Where(s => s.Sasid == JordanSasid || s.Sasid == LinSasid).ToListAsync());
        students.Single(s => s.Sasid == JordanSasid).Should().Match<Student>(s => s.UserId == null && s.LinkStatus == LinkStatus.NotLinked);
        students.Single(s => s.Sasid == LinSasid).LinkStatus.Should().Be(LinkStatus.Locked);
        var reopened = await _host.Query(db => db.WorkQueueItems.SingleAsync(w => w.Number == "WQ-1042"));
        reopened.Status.Should().Be(WorkItemStatus.New);
        reopened.ResolutionNote.Should().BeNull();
        reopened.AssignedToId.Should().NotBeNull();
    }

    [Fact]
    public async Task Reset_is_for_program_administrators_with_demo_features_on_and_needs_a_maya_state()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var luis = await _host.LuisAsync();

        (await _host.Demo(luis, d => d.ResetAsync(Maya(ResetDemoRequest.Fresh), default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await _host.Demo(erin, d => d.ResetAsync(Maya(ResetDemoRequest.Fresh), default), demoEnabled: false)).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await _host.Demo(erin, d => d.ResetAsync(Maya("halfway"), default))).ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        (await _host.Demo(erin, d => d.ResetAsync(new ResetDemoRequest(), default))).ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task The_outbox_lists_captured_emails_for_operators_only_and_only_with_demo_features_on()
    {
        await _host.SeedAsync();
        var maya = await _host.StudentIdAsync(MayaSasid);
        var id = await _host.Query(async db =>
        {
            var message = new OutboxMessage
            {
                Channel = NotificationChannel.Email, To = "maya@example.org", Subject = "Your spot at Salem State is claimed",
                Body = "<p>Hi Maya,</p><p>You claimed your spot &amp; more.</p>", TemplateCode = "claim_confirmation", StudentId = maya, SentAt = DateTime.UtcNow,
            };
            db.OutboxMessages.Add(message);
            await db.SaveChangesAsync();
            return message.Id;
        });
        var luis = await _host.LuisAsync();

        var page = await _host.Demo(luis, d => d.GetOutboxPageAsync(new GridQuery(), default));
        var row = page.Data!.Items.Single(m => m.Id == id);
        row.BodyPreview.Should().Be("Hi Maya, You claimed your spot & more.");
        row.Html.Should().BeNull();
        row.Student!.StudentId.Should().Be(maya);

        var item = await _host.Demo(luis, d => d.GetOutboxItemAsync(id, default));
        item.Data!.Html.Should().Contain("<p>Hi Maya,</p>");
        (await _host.Demo(luis, d => d.GetOutboxItemAsync(Guid.NewGuid(), default))).ErrorCode.Should().Be(ErrorCodes.NotFound);

        var readOnly = await _host.ReadOnlyAsync();
        (await _host.Demo(readOnly, d => d.GetOutboxPageAsync(new GridQuery(), default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await _host.Demo(luis, d => d.GetOutboxPageAsync(new GridQuery(), default), demoEnabled: false)).ErrorCode.Should().Be(ErrorCodes.NotFound);
    }

    [Theory]
    [InlineData("<a href=\"https://portal.test/verify?token=abc123\">Verify</a>", "<a href=\"https://portal.test/verify?token=hidden\">Verify</a>")]
    [InlineData("https://console.test/reset?lang=en&amp;token=x%2By&amp;next=1", "https://console.test/reset?lang=en&amp;token=hidden&amp;next=1")]
    [InlineData("https://portal.test/family/open/Ab1_-x", "https://portal.test/family/open/hidden")]
    [InlineData("No links here.", "No links here.")]
    public void The_outbox_copy_hides_single_use_tokens(string body, string expected) =>
        OutboxCapturingSender.HideTokens(body).Should().Be(expected);
}
