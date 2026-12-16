using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Deliveries;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Infrastructure.Seeding;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Deliveries;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// C6 Deliveries (03-business-rules.md section 6, DHE_CONSOLE_PLAN.md section 11): the demo deliveries, a college sees only
/// its own, staff operators resend with a reason, and the college acknowledges, which moves the claim and tells the student.
/// </summary>
public sealed class DeliveryServiceTests : IDisposable
{
    private const string GoodReason = "The college fixed its endpoint, send it again.";

    private readonly OperationsTestHost _host = new();
    private readonly FakeDeliverySender _sender = new();

    public void Dispose() => _host.Dispose();

    private Task<Guid> DeliveryIdAsync(string institutionCode, DeliveryStatus status, DeliveryAction action = DeliveryAction.Claim) =>
        _host.Query(db => db.Deliveries
            .Where(d => d.Institution.Code == institutionCode && d.Status == status && d.Action == action)
            .OrderBy(d => d.Claim.ClaimNumber)
            .Select(d => d.Id)
            .FirstAsync());

    [Fact]
    public async Task The_seed_adds_a_channel_per_college_and_the_demo_claims_and_deliveries()
    {
        await _host.SeedAsync(demoDeliveries: true);

        var participating = await _host.Query(db => db.Institutions.CountAsync(i => i.IsParticipating));
        (await _host.Query(db => db.InstitutionChannels.CountAsync(c => c.IsActive))).Should().Be(participating);
        (await _host.Query(db => db.InstitutionChannels.Where(c => c.Institution.Code == DeliverySeed.SftpCode).Select(c => c.ChannelType).SingleAsync()))
            .Should().Be(ChannelType.Sftp);
        (await _host.Query(db => db.InstitutionChannels.Where(c => c.Institution.Code == DeliverySeed.CrmCode).Select(c => c.ChannelType).SingleAsync()))
            .Should().Be(ChannelType.Crm);

        var failed = await _host.Query(db => db.Deliveries.Where(d => d.Status == DeliveryStatus.Failed).Select(d => new { d.Id, d.AttemptCount, Code = d.Institution.Code }).ToListAsync());
        failed.Should().HaveCount(4);
        failed.Select(f => f.Code).Should().BeEquivalentTo([DeliverySeed.SalemStateCode, DeliverySeed.SalemStateCode, DeliverySeed.SftpCode, DeliverySeed.CrmCode]);
        failed.Should().OnlyContain(f => f.AttemptCount == 5);
        var failedIds = failed.Select(f => (Guid?)f.Id).ToList();
        (await _host.Query(db => db.WorkQueueItems.CountAsync(w => w.Type == WorkItemType.DeliveryFailure && w.Priority == Priority.High && failedIds.Contains(w.RelatedEntityId))))
            .Should().Be(4);

        var acknowledgedAtSalem = await _host.Query(db => db.Deliveries.CountAsync(d => d.Institution.Code == DeliverySeed.SalemStateCode && d.Status == DeliveryStatus.Acknowledged));
        acknowledgedAtSalem.Should().Be(DeliverySeed.SalemStateAcknowledged);
        (await _host.Query(db => db.Claims.CountAsync(c => c.Status == ClaimStatus.Withdrawn))).Should().Be(DeliverySeed.OtherWithdrawn);
        (await _host.Query(db => db.Deliveries.CountAsync(d => d.Action == DeliveryAction.Withdraw))).Should().Be(DeliverySeed.OtherWithdrawn);
    }

    [Fact]
    public async Task A_college_user_sees_only_its_own_deliveries_and_another_colleges_is_not_found()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var dana = await _host.InstitutionUserAsync();
        var elsewhere = await DeliveryIdAsync("UMA", DeliveryStatus.Delivered);

        var page = await _host.Deliveries(dana, _sender, s => s.GetPageAsync(new GridQuery { PageSize = 200 }, default));
        var staff = await _host.Deliveries(await _host.LuisAsync(), _sender, s => s.GetPageAsync(new GridQuery { PageSize = 200 }, default));
        var other = await _host.Deliveries(dana, _sender, s => s.GetAsync(elsewhere, default));

        page.Success.Should().BeTrue(page.Message);
        page.Data!.Items.Should().NotBeEmpty().And.OnlyContain(r => r.Institution.Code == DeliverySeed.SalemStateCode);
        staff.Data!.Items.Should().Contain(r => r.Institution.Code != DeliverySeed.SalemStateCode);
        other.ErrorCode.Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task The_college_acknowledges_a_delivered_record_and_the_claim_moves_with_it()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var dana = await _host.InstitutionUserAsync();
        var delivered = await DeliveryIdAsync(DeliverySeed.SalemStateCode, DeliveryStatus.Delivered);
        var already = await DeliveryIdAsync(DeliverySeed.SalemStateCode, DeliveryStatus.Acknowledged);
        var failed = await DeliveryIdAsync(DeliverySeed.SalemStateCode, DeliveryStatus.Failed);
        var elsewhere = await DeliveryIdAsync("UMA", DeliveryStatus.Delivered);
        var claim = await _host.Query(db => db.Deliveries.Where(d => d.Id == delivered).Select(d => new { d.Claim.ClaimNumber, d.Claim.StudentId }).SingleAsync());

        var result = await _host.Deliveries(dana, _sender, s => s.AcknowledgeAsync(new AcknowledgeDeliveriesRequest([delivered, already, failed, elsewhere]), default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Acknowledged.Should().Be(1);
        result.Data.Skipped.Select(s => s.Id).Should().BeEquivalentTo([already, failed, elsewhere]);
        result.Data.Skipped.Single(s => s.Id == elsewhere).ClaimNumber.Should().BeEmpty();

        var saved = await _host.Query(db => db.Deliveries.Where(d => d.Id == delivered)
            .Select(d => new { d.Status, d.AcknowledgedAt, d.AcknowledgedByUserName, ClaimStatus = d.Claim.Status }).SingleAsync());
        saved.Status.Should().Be(DeliveryStatus.Acknowledged);
        saved.AcknowledgedAt.Should().NotBeNull();
        saved.AcknowledgedByUserName.Should().Be(dana.UserName);
        saved.ClaimStatus.Should().Be(ClaimStatus.Acknowledged);
        (await _host.Query(db => db.ClaimEvents.CountAsync(e => e.Claim!.ClaimNumber == claim.ClaimNumber && e.EventType == ClaimEventType.Acknowledged))).Should().Be(1);
        (await _host.Query(db => db.Notifications.CountAsync(n => n.StudentId == claim.StudentId && n.Title.Contains("has your claim")))).Should().Be(1);
        (await _host.Query(db => db.Deliveries.Where(d => d.Id == elsewhere).Select(d => d.Status).SingleAsync())).Should().Be(DeliveryStatus.Delivered);
    }

    [Fact]
    public async Task Only_a_college_user_acknowledges_and_the_list_must_have_ids()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var delivered = await DeliveryIdAsync(DeliverySeed.SalemStateCode, DeliveryStatus.Delivered);

        var staff = await _host.Deliveries(await _host.ErinAsync(), _sender, s => s.AcknowledgeAsync(new AcknowledgeDeliveriesRequest([delivered]), default));
        var empty = await _host.Deliveries(await _host.InstitutionUserAsync(), _sender, s => s.AcknowledgeAsync(new AcknowledgeDeliveriesRequest([]), default));

        staff.ErrorCode.Should().Be(ErrorCodes.Forbidden);
        empty.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task Resend_needs_a_staff_operator_a_reason_and_a_resendable_record()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var failed = await DeliveryIdAsync(DeliverySeed.SalemStateCode, DeliveryStatus.Failed);
        var acknowledged = await DeliveryIdAsync(DeliverySeed.SalemStateCode, DeliveryStatus.Acknowledged);
        var luis = await _host.LuisAsync();

        var readOnly = await _host.Deliveries(await _host.ReadOnlyAsync(), _sender, s => s.ResendAsync(failed, new ReasonRequest(GoodReason), default));
        var college = await _host.Deliveries(await _host.InstitutionUserAsync(), _sender, s => s.ResendAsync(failed, new ReasonRequest(GoodReason), default));
        var shortReason = await _host.Deliveries(luis, _sender, s => s.ResendAsync(failed, new ReasonRequest("again"), default));
        var done = await _host.Deliveries(luis, _sender, s => s.ResendAsync(acknowledged, new ReasonRequest(GoodReason), default));
        var unknown = await _host.Deliveries(luis, _sender, s => s.ResendAsync(Guid.NewGuid(), new ReasonRequest(GoodReason), default));

        readOnly.ErrorCode.Should().Be(ErrorCodes.Forbidden);
        college.ErrorCode.Should().Be(ErrorCodes.Forbidden);
        shortReason.ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        done.ErrorCode.Should().Be(DeliveryErrorCodes.NotResendable);
        unknown.ErrorCode.Should().Be(ErrorCodes.NotFound);
        _sender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_successful_resend_delivers_the_record_and_the_claim()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var failed = await DeliveryIdAsync(DeliverySeed.SalemStateCode, DeliveryStatus.Failed);
        var luis = await _host.LuisAsync();

        var result = await _host.Deliveries(luis, _sender, s => s.ResendAsync(failed, new ReasonRequest(GoodReason), default));

        result.Success.Should().BeTrue(result.Message);
        result.Message.Should().Be("The record was sent again.");
        result.Data!.Status.Should().Be(DeliveryStatus.Delivered);
        result.Data.AttemptCount.Should().Be(6);
        result.Data.Attempts[^1].Succeeded.Should().BeTrue();
        result.Data.Attempts[^1].TriggeredBy.Should().Be(luis.ActorId);
        result.Data.Attempts[^1].ResendReason.Should().Be(GoodReason);
        _sender.Sent.Should().ContainSingle().Which.AttemptNumber.Should().Be(6);
        (await _host.Query(db => db.Deliveries.Where(d => d.Id == failed).Select(d => d.Claim.Status).SingleAsync())).Should().Be(ClaimStatus.Delivered);
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.EntityId == failed && a.Action == DeliveryDispatcher.ResentAction))).Should().Be(1);
    }

    [Fact]
    public async Task A_failed_resend_stays_failed_and_does_not_open_a_second_work_item()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var failed = await DeliveryIdAsync(DeliverySeed.SalemStateCode, DeliveryStatus.Failed);
        _sender.Fail = true;

        var result = await _host.Deliveries(await _host.ErinAsync(), _sender, s => s.ResendAsync(failed, new ReasonRequest(GoodReason), default));

        result.Success.Should().BeTrue(result.Message);
        result.Message.Should().StartWith("The college did not accept the record.");
        result.Data!.Status.Should().Be(DeliveryStatus.Failed);
        result.Data.LastError.Should().Be(FakeDeliverySender.RefusedError);
        result.Data.Attempts[^1].HttpStatus.Should().Be(FakeDeliverySender.RefusedStatus);
        (await _host.Query(db => db.WorkQueueItems.CountAsync(w => w.Type == WorkItemType.DeliveryFailure && w.RelatedEntityId == failed))).Should().Be(1);
    }

    [Fact]
    public async Task A_queued_record_that_fails_up_to_the_limit_opens_a_high_work_item()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var queued = await _host.Query(db => db.Deliveries.Where(d => d.Status == DeliveryStatus.Queued).Select(d => d.Id).FirstAsync());
        var max = await _host.Query(db => db.ProgramSettings.Select(s => s.DeliveryMaxAttempts).SingleAsync());
        var luis = await _host.LuisAsync();
        _sender.Fail = true;

        for (var attempt = 1; attempt <= max; attempt++)
        {
            (await _host.Deliveries(luis, _sender, s => s.ResendAsync(queued, new ReasonRequest(GoodReason), default))).Success.Should().BeTrue();
            var open = await _host.Query(db => db.WorkQueueItems.CountAsync(w => w.Type == WorkItemType.DeliveryFailure && w.RelatedEntityId == queued));
            open.Should().Be(attempt < max ? 0 : 1);
        }

        var saved = await _host.Query(db => db.Deliveries.Where(d => d.Id == queued).Select(d => new { d.Status, d.AttemptCount, d.NextAttemptAt }).SingleAsync());
        saved.Status.Should().Be(DeliveryStatus.Failed);
        saved.AttemptCount.Should().Be(max);
        saved.NextAttemptAt.Should().BeNull();
        (await _host.Query(db => db.WorkQueueItems.Where(w => w.RelatedEntityId == queued).Select(w => w.Priority).SingleAsync())).Should().Be(Priority.High);
    }

    [Fact]
    public async Task The_detail_shows_the_payload_attempts_and_the_actions_for_the_caller()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var delivered = await DeliveryIdAsync(DeliverySeed.SalemStateCode, DeliveryStatus.Delivered);

        var asCollege = (await _host.Deliveries(await _host.InstitutionUserAsync(), _sender, s => s.GetAsync(delivered, default))).Data!;
        var asReadOnly = (await _host.Deliveries(await _host.ReadOnlyAsync(), _sender, s => s.GetAsync(delivered, default))).Data!;

        asCollege.Payload.GetProperty("payloadVersion").GetString().Should().Be("1.0");
        asCollege.Payload.GetProperty("claimNumber").GetString().Should().Be(asCollege.ClaimNumber);
        asCollege.Attempts.Should().ContainSingle(a => a.Succeeded);
        asCollege.Actions.Should().ContainSingle(a => a.Action == DeliveryService.ActionAcknowledge && a.Allowed);
        asReadOnly.Actions.Should().ContainSingle(a => a.Action == DeliveryService.ActionResend && !a.Allowed);
    }
}
