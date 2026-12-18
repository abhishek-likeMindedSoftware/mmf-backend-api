using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Models.DataSources;
using MyMassFuture.Application.Services.DataSources;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Seeding;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.DataSources;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// C7 Data sources (DHE_CONSOLE_PLAN.md sections 8.3 and 11, "Data"): the seeded sources, Run now on the delivery source
/// sends the records that are due, the other sources refuse with their reason, and only Program Administrators change the
/// field mappings, with a reason, as one audited save.
/// </summary>
public sealed class DataSourceServiceTests : IDisposable
{
    private const string GoodReason = "DESE renamed the phone column this year.";

    private readonly OperationsTestHost _host = new();
    private readonly FakeDeliverySender _sender = new();

    public void Dispose() => _host.Dispose();

    private Task<Guid> SourceIdAsync(string name) =>
        _host.Query(db => db.DataSources.Where(s => s.Name == name).Select(s => s.Id).SingleAsync());

    [Fact]
    public async Task The_seed_adds_three_sources_with_mappings_and_run_history()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();

        var list = await _host.DataSources(luis, _sender, s => s.ListAsync(default));
        var dese = await _host.DataSources(luis, _sender, s => s.GetAsync(list.Data!.Single(r => r.Name == DataSourceSeed.DeseName).Id, default));
        var offerFile = await _host.DataSources(luis, _sender, s => s.GetAsync(list.Data!.Single(r => r.Name == DataSourceSeed.OfferFileName).Id, default));

        list.Success.Should().BeTrue(list.Message);
        list.Data!.Select(r => r.Name).Should().BeEquivalentTo([DataSourceSeed.DeseName, DataSourceSeed.OfferFileName, DataSourceSeed.DeliveryName]);
        dese.Data!.Mappings.Should().HaveCount(18);
        dese.Data.Mappings.Select(m => m.SortOrder).Should().BeInAscendingOrder();
        dese.Data.Runs.Should().HaveCount(DataSourceSeed.HistoryDays).And.OnlyContain(r => r.Status == nameof(RunStatus.Succeeded));
        dese.Data.Runs.Select(r => r.StartedAt).Should().BeInDescendingOrder();
        offerFile.Data!.Mappings.Should().HaveCount(18);
        offerFile.Data.LastRunStatus.Should().Be(RunStatus.Partial, "offer file v2 has rows with errors");
        offerFile.Data.Runs.Should().HaveCount(await _host.Query(db => db.OfferFiles.CountAsync()));
    }

    [Fact]
    public async Task Run_now_on_the_delivery_source_sends_every_record_that_is_due()
    {
        await _host.SeedAsync(demoDeliveries: true);
        // The seed's portal records are delivered at once; two REST records wait to be sent.
        await _host.RestDeliveryAsync(DeliverySeed.SalemStateCode);
        await _host.RestDeliveryAsync(DeliverySeed.SalemStateCode);
        var id = await SourceIdAsync(DataSourceSeed.DeliveryName);
        var queued = await _host.Query(db => db.Deliveries.CountAsync(d => d.Status == DeliveryStatus.Queued));
        var luis = await _host.LuisAsync();

        var result = await _host.DataSources(luis, _sender, s => s.RunAsync(id, default));

        result.Success.Should().BeTrue(result.Message);
        queued.Should().Be(2);
        result.Data!.Status.Should().Be(nameof(RunStatus.Succeeded));
        result.Data.RecordsRead.Should().Be(queued);
        result.Data.RecordsLoaded.Should().Be(queued);
        result.Data.EndedAt.Should().NotBeNull();
        result.Data.TriggeredBy.Should().NotBeNullOrEmpty();
        _sender.Sent.Should().HaveCount(queued);
        (await _host.Query(db => db.Deliveries.CountAsync(d => d.Status == DeliveryStatus.Queued))).Should().Be(0);

        var source = await _host.Query(db => db.DataSources.SingleAsync(s => s.Id == id));
        source.LastRunAt.Should().Be(_host.Db.Clock.UtcNow);
        source.LastRunStatus.Should().Be(RunStatus.Succeeded);
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.Action == DataSourceService.RunAction && a.EntityId == id))).Should().Be(1);

        // Nothing is due any more: the next run reads nothing and still succeeds.
        var again = await _host.DataSources(luis, _sender, s => s.RunAsync(id, default));
        again.Data!.RecordsRead.Should().Be(0);
        again.Message.Should().Be("No records were waiting to be sent.");
    }

    [Fact]
    public async Task A_run_where_the_college_refuses_every_record_is_failed()
    {
        await _host.SeedAsync(demoDeliveries: true);
        await _host.RestDeliveryAsync(DeliverySeed.SalemStateCode);
        var id = await SourceIdAsync(DataSourceSeed.DeliveryName);
        _sender.Fail = true;

        var result = await _host.DataSources(await _host.LuisAsync(), _sender, s => s.RunAsync(id, default));

        result.Data!.Status.Should().Be(nameof(RunStatus.Failed));
        result.Data.RecordsRead.Should().Be(1);
        result.Data.RecordsFailed.Should().Be(result.Data.RecordsRead);
        (await _host.Query(db => db.Deliveries.CountAsync(d => d.Status == DeliveryStatus.Queued))).Should().Be(0);
    }

    [Fact]
    public async Task Run_now_is_refused_for_upload_only_unconnected_inactive_and_running_sources()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var offerFile = await SourceIdAsync(DataSourceSeed.OfferFileName);
        var dese = await SourceIdAsync(DataSourceSeed.DeseName);
        var delivery = await SourceIdAsync(DataSourceSeed.DeliveryName);

        var upload = await _host.DataSources(luis, _sender, s => s.RunAsync(offerFile, default));
        var unconnected = await _host.DataSources(luis, _sender, s => s.RunAsync(dese, default));

        await _host.Query(async db =>
        {
            db.DataSourceRuns.Add(new DataSourceRun { DataSourceId = delivery, StartedAt = _host.Db.Clock.UtcNow.AddMinutes(-1), Status = RunStatus.Failed });
            return await db.SaveChangesAsync();
        });
        var running = await _host.DataSources(luis, _sender, s => s.RunAsync(delivery, default));
        var detail = await _host.DataSources(luis, _sender, s => s.GetAsync(delivery, default));

        await _host.Query(async db =>
        {
            var source = await db.DataSources.SingleAsync(s => s.Id == delivery);
            source.IsActive = false;
            return await db.SaveChangesAsync();
        });
        var inactive = await _host.DataSources(luis, _sender, s => s.RunAsync(delivery, default));

        upload.ErrorCode.Should().Be(DataSourceErrorCodes.UploadOnly);
        unconnected.ErrorCode.Should().Be(DataSourceErrorCodes.NotConfigured);
        running.ErrorCode.Should().Be(DataSourceErrorCodes.Running);
        detail.Data!.Runs[0].Status.Should().Be(DataSourceService.RunningStatus);
        detail.Data.Actions.Single(a => a.Action == DataSourceService.ActionRunNow).Allowed.Should().BeFalse();
        inactive.ErrorCode.Should().Be(DataSourceErrorCodes.Inactive);
        _sender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_run_that_never_ended_stops_blocking_after_the_timeout()
    {
        await _host.SeedAsync();
        var delivery = await SourceIdAsync(DataSourceSeed.DeliveryName);
        await _host.Query(async db =>
        {
            db.DataSourceRuns.Add(new DataSourceRun
            {
                DataSourceId = delivery, StartedAt = _host.Db.Clock.UtcNow - DataSourceService.RunTimeout - TimeSpan.FromMinutes(1),
                Status = RunStatus.Failed, Message = DataSourceService.UnfinishedMessage,
            });
            return await db.SaveChangesAsync();
        });

        var result = await _host.DataSources(await _host.LuisAsync(), _sender, s => s.RunAsync(delivery, default));

        result.Success.Should().BeTrue(result.Message);
    }

    [Fact]
    public async Task Read_only_and_college_users_cannot_read_or_run_sources()
    {
        await _host.SeedAsync();
        var delivery = await SourceIdAsync(DataSourceSeed.DeliveryName);
        var readOnly = await _host.ReadOnlyAsync();
        var college = await _host.InstitutionUserAsync();

        (await _host.DataSources(readOnly, _sender, s => s.ListAsync(default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await _host.DataSources(college, _sender, s => s.GetAsync(delivery, default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await _host.DataSources(readOnly, _sender, s => s.RunAsync(delivery, default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await _host.DataSources(await _host.LuisAsync(), _sender, s => s.GetAsync(Guid.NewGuid(), default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task An_administrator_reorders_changes_removes_and_adds_mappings_in_one_audited_save()
    {
        await _host.SeedAsync();
        var id = await SourceIdAsync(DataSourceSeed.DeseName);
        var erin = await _host.ErinAsync();
        var before = (await _host.DataSources(erin, _sender, s => s.GetAsync(id, default))).Data!;
        var removed = before.Mappings.Single(m => m.SourceField == "SUFFIX");
        var phone = before.Mappings.Single(m => m.SourceField == "PHONE");
        var mappings = before.Mappings
            .Where(m => m.Id != removed.Id)
            .Select(m => m.Id == phone.Id ? m with { SourceField = " MOBILE_PHONE ", SortOrder = 0 } : m)
            .Append(new FieldMappingDto(null, "PRONOUNS", nameof(Student), "Pronouns", FieldTransform.Trim, false, 99))
            .ToList();

        var result = await _host.DataSources(erin, _sender, s => s.UpdateMappingsAsync(id, new UpdateMappingsRequest(mappings, GoodReason), default));

        result.Success.Should().BeTrue(result.Message);
        var saved = result.Data!.Mappings;
        saved.Should().HaveCount(18);
        saved[0].SourceField.Should().Be("MOBILE_PHONE", "sort order 0 moves it first and the text is trimmed");
        saved[^1].SourceField.Should().Be("PRONOUNS");
        saved.Select(m => m.SortOrder).Should().Equal(Enumerable.Range(1, 18));
        saved.Should().NotContain(m => m.SourceField == "SUFFIX");
        (await _host.Query(db => db.FieldMappings.IgnoreQueryFilters().SingleAsync(m => m.Id == removed.Id!.Value))).IsDeleted.Should().BeTrue();
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.EntityName == nameof(FieldMapping) && a.Reason == GoodReason))).Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Mapping_changes_need_an_administrator_a_reason_and_a_valid_list()
    {
        await _host.SeedAsync();
        var id = await SourceIdAsync(DataSourceSeed.DeseName);
        var other = await SourceIdAsync(DataSourceSeed.OfferFileName);
        var erin = await _host.ErinAsync();
        var mappings = (await _host.DataSources(erin, _sender, s => s.GetAsync(id, default))).Data!.Mappings;
        var foreignId = (await _host.DataSources(erin, _sender, s => s.GetAsync(other, default))).Data!.Mappings[0].Id;

        var analyst = await _host.DataSources(await _host.LuisAsync(), _sender,
            s => s.UpdateMappingsAsync(id, new UpdateMappingsRequest(mappings, GoodReason), default));
        var noReason = await _host.DataSources(erin, _sender, s => s.UpdateMappingsAsync(id, new UpdateMappingsRequest(mappings, "short"), default));
        var empty = await _host.DataSources(erin, _sender, s => s.UpdateMappingsAsync(id, new UpdateMappingsRequest([], GoodReason), default));
        var duplicate = await _host.DataSources(erin, _sender, s => s.UpdateMappingsAsync(id,
            new UpdateMappingsRequest([.. mappings, new FieldMappingDto(null, "sasid", nameof(Student), nameof(Student.Sasid), FieldTransform.Digits, true, 50)], GoodReason), default));
        var badNames = await _host.DataSources(erin, _sender, s => s.UpdateMappingsAsync(id,
            new UpdateMappingsRequest([mappings[0] with { TargetEntity = "student record", TargetField = "" }], GoodReason), default));
        var foreign = await _host.DataSources(erin, _sender, s => s.UpdateMappingsAsync(id,
            new UpdateMappingsRequest([mappings[0] with { Id = foreignId }], GoodReason), default));
        var unknown = await _host.DataSources(erin, _sender, s => s.UpdateMappingsAsync(Guid.NewGuid(), new UpdateMappingsRequest(mappings, GoodReason), default));

        analyst.ErrorCode.Should().Be(ErrorCodes.Forbidden);
        noReason.ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        empty.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        duplicate.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        badNames.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        foreign.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        unknown.ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await _host.Query(db => db.FieldMappings.CountAsync(m => m.DataSourceId == id))).Should().Be(18);
    }

    [Theory]
    [InlineData(0, 0, RunStatus.Succeeded)]
    [InlineData(5, 0, RunStatus.Succeeded)]
    [InlineData(4, 1, RunStatus.Partial)]
    [InlineData(0, 3, RunStatus.Failed)]
    public void A_run_status_follows_its_counts(int loaded, int failed, RunStatus expected) =>
        DataSourceService.StatusOf(new DataSourceRunOutcome(loaded + failed, loaded, failed, "done")).Should().Be(expected);
}
