using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Audit;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>Security &gt; Audit Log (B14): every audit row as a grid, for administrators and Read-only staff only.</summary>
public sealed class AuditServiceTests : IDisposable
{
    private const string Reason = "Student called and confirmed identity with the school counselor.";
    private const string LinSasid = "1034567890";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    /// <summary>Seeds, then Luis unlocks Lin: one Staff.Unlock row with a reason.</summary>
    private async Task<(Guid Lin, string LuisActor)> UnlockLinAsync()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var lin = await _host.StudentIdAsync(LinSasid);
        (await _host.Records(luis, s => s.UnlockAsync(lin, new ReasonRequest(Reason), default))).Success.Should().BeTrue();
        return (lin, luis.ActorId);
    }

    [Fact]
    public async Task The_audit_log_filters_by_action_entity_and_who_and_lists_the_newest_first()
    {
        var (lin, luisActor) = await UnlockLinAsync();
        var erin = await _host.ErinAsync();

        var unlocks = (await _host.Audit(erin, s => s.GetPageAsync(new GridQuery { Filter = [$"action:eq:{StudentRecordService.AuditUnlock}"] }, default))).Data!;
        var row = unlocks.Items.Should().ContainSingle().Which;
        row.EntityId.Should().Be(lin);
        row.Reason.Should().Be(Reason);
        row.ActorId.Should().Be(luisActor);

        var forLin = (await _host.Audit(erin, s => s.GetPageAsync(new GridQuery { Filter = [$"entityId:eq:{lin}"], PageSize = GridQuery.MaxPageSize }, default))).Data!;
        forLin.Items.Should().NotBeEmpty().And.OnlyContain(a => a.EntityId == lin);
        (await _host.Audit(erin, s => s.GetPageAsync(new GridQuery { Filter = [$"actorId:eq:{luisActor}"] }, default))).Data!.Items
            .Should().NotBeEmpty().And.OnlyContain(a => a.ActorId == luisActor);
        (await _host.Audit(erin, s => s.GetPageAsync(new GridQuery { Q = StudentRecordService.AuditUnlock }, default))).Data!.Items
            .Should().Contain(a => a.Id == row.Id);

        var all = (await _host.Audit(await _host.ReadOnlyAsync(), s => s.GetPageAsync(new GridQuery { PageSize = GridQuery.MaxPageSize }, default))).Data!;
        all.TotalCount.Should().Be(await _host.Query(db => db.AuditLogs.CountAsync()));
        all.Items.Select(a => a.OccurredAt).Should().BeInDescendingOrder();
    }

    [Fact]
    public async Task Column_values_count_the_actions_and_long_text_columns_cannot_be_sorted_or_grouped()
    {
        await UnlockLinAsync();
        var erin = await _host.ErinAsync();

        var actions = (await _host.Audit(erin, s => s.GetValuesAsync(new GridValuesQuery { Field = "action" }, default))).Data!;
        actions.Should().ContainSingle(v => v.Value == StudentRecordService.AuditUnlock).Which.Count.Should().Be(1);
        (await _host.Audit(erin, s => s.GetPageAsync(new GridQuery { Sort = "oldValue" }, default))).Errors.Should().ContainKey("oldValue");
        (await _host.Audit(erin, s => s.GetPageAsync(new GridQuery { GroupBy = "reason" }, default))).Errors.Should().ContainKey("reason");
        (await _host.Audit(erin, s => s.GetPageAsync(new GridQuery { Filter = [$"reason:contains:counselor"] }, default))).Data!.Items
            .Should().ContainSingle(a => a.Action == StudentRecordService.AuditUnlock);
    }

    [Fact]
    public async Task An_export_is_itself_audited()
    {
        await UnlockLinAsync();

        var file = await _host.Audit(await _host.ErinAsync(), s => s.ExportAsync(
            new GridExportQuery { Format = "csv", Filter = [$"action:eq:{StudentRecordService.AuditUnlock}"] }, default));

        file.Success.Should().BeTrue(file.Message);
        file.Data!.FileName.Should().StartWith($"{AuditService.GridName}-");
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.Action == GridService.ExportedAction && a.FieldName == AuditService.GridName))).Should().Be(1);
    }

    [Fact]
    public async Task Operations_analysts_and_college_users_cannot_read_the_audit_log()
    {
        await _host.SeedAsync();

        (await _host.Audit(await _host.LuisAsync(), s => s.GetPageAsync(new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Audit(await _host.InstitutionUserAsync(), s => s.GetValuesAsync(new GridValuesQuery { Field = "action" }, default)))
            .Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Audit(await _host.InstitutionUserAsync(), s => s.ExportAsync(new GridExportQuery(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
    }
}
