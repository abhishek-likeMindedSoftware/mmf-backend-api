using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Seeding;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.WorkItems;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>The Work queue (DHE_CONSOLE_PLAN.md section 8.3) over the seeded items.</summary>
public sealed class WorkItemServiceTests : IDisposable
{
    private const string Note = "Checked the record with the student by phone.";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task The_seeded_queue_counts_open_items_by_type_and_for_Luis()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();

        var counts = (await _host.WorkItems(luis, s => s.GetCountsAsync(default))).Data!;

        counts.ByType[WorkItemType.LockedAccount].Should().Be(6);
        counts.ByType[WorkItemType.UnmatchedStudent].Should().Be(WorkItemSeed.UnmatchedItems);
        counts.ByType[WorkItemType.OfferFileError].Should().Be(1);
        counts.ByType[WorkItemType.DeliveryFailure].Should().Be(0);
        counts.ByType[WorkItemType.ProfileCorrection].Should().Be(CorrectionSeed.Requests);
        counts.AllOpen.Should().Be(17);
        counts.AssignedToMe.Should().Be(4);
        counts.Overdue.Should().Be(4);
    }

    [Fact]
    public async Task The_grid_pages_sorts_and_filters_open_items()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();

        var page = await _host.WorkItems(luis, s => s.GetPageAsync(
            new GridQuery { Filter = ["type:eq:LockedAccount", "status:in:New|InProgress"], Sort = "number:asc" }, default));

        page.Success.Should().BeTrue(page.Message);
        page.Data!.TotalCount.Should().Be(6);
        page.Data.Items.Should().OnlyContain(i => i.Priority == Priority.High && i.Student != null);
        page.Data.Items.Select(i => i.Number).Should().Contain("WQ-1042");
    }

    [Fact]
    public async Task WQ_1042_shows_Lins_attempts_and_the_unlock_action()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var id = await ItemIdAsync("WQ-1042");

        var detail = (await _host.WorkItems(luis, s => s.GetAsync(id, default))).Data!;

        detail.Type.Should().Be(WorkItemType.LockedAccount);
        detail.AssignedTo!.DisplayName.Should().Be("Luis Ortega");
        detail.Student!.SasidLast4.Should().Be("7890");
        detail.Related.Should().BeOfType<LinkAttemptsRelatedDto>()
            .Which.Attempts.Should().HaveCount(4).And.Contain(a => a.Result == LinkResult.Locked && a.FailedSetCount == 3);
        detail.StudentSummary!.LinkStatus.Should().Be(LinkStatus.Locked);
        detail.Actions.Should().Contain(a => a.Action == WorkItemService.ActionUnlock && a.Allowed);
        detail.Actions.Should().Contain(a => a.Action == WorkItemService.ActionAssignToMe && !a.Allowed);
    }

    [Fact]
    public async Task WQ_1039_shows_the_offer_file_row_and_cannot_fix_a_published_file()
    {
        await _host.SeedAsync();
        var detail = (await _host.WorkItems(await _host.LuisAsync(), async s => await s.GetAsync(await ItemIdAsync("WQ-1039"), default))).Data!;

        detail.Type.Should().Be(WorkItemType.OfferFileError);
        var related = detail.Related.Should().BeOfType<OfferFileRecordRelatedDto>().Subject;
        related.FileVersion.Should().Be(1);
        related.Record.RowNumber.Should().Be(OfferSeed.V1ErrorRows[0]);
        detail.Actions.Should().Contain(a => a.Action == WorkItemService.ActionFix && !a.Allowed);
    }

    [Fact]
    public async Task Assign_to_me_moves_new_items_in_progress()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var id = await _host.Query(db => db.WorkQueueItems.Where(w => w.Status == WorkItemStatus.New && w.AssignedToId == null).Select(w => w.Id).FirstAsync());

        var result = await _host.WorkItems(erin, s => s.AssignAsync(new AssignWorkItemsRequest([id], null), default));

        result.Data!.Should().ContainSingle().Which.AssignedTo!.UserId.Should().Be(erin.UserId!.Value);
        (await _host.Query(db => db.WorkQueueItems.SingleAsync(w => w.Id == id))).Status.Should().Be(WorkItemStatus.InProgress);
    }

    [Fact]
    public async Task Assign_refuses_users_who_cannot_work_items_and_resolved_items()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var id = await ItemIdAsync("WQ-1042");
        var student = await _host.Query(db => db.AppUsers.Where(u => u.Email == "jordan.pierre@example.org").Select(u => u.Id).SingleAsync());

        (await _host.WorkItems(luis, s => s.AssignAsync(new AssignWorkItemsRequest([id], student), default)))
            .ErrorCode.Should().Be(WorkItemErrorCodes.UserNotAssignable);
        (await _host.WorkItems(luis, s => s.AssignAsync(new AssignWorkItemsRequest([], null), default)))
            .ErrorCode.Should().Be(ErrorCodes.ValidationFailed);

        await _host.WorkItems(luis, s => s.ResolveAsync(id, new ResolveWorkItemRequest(Note), default));
        (await _host.WorkItems(luis, s => s.AssignAsync(new AssignWorkItemsRequest([id], null), default)))
            .ErrorCode.Should().Be(WorkItemErrorCodes.Resolved);
    }

    [Fact]
    public async Task Resolve_needs_a_note_and_takes_the_item_out_of_the_open_counts()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var id = await ItemIdAsync("WQ-1042");

        (await _host.WorkItems(luis, s => s.ResolveAsync(id, new ResolveWorkItemRequest("Done"), default))).ErrorCode.Should().Be(ErrorCodes.NoteRequired);

        var resolved = (await _host.WorkItems(luis, s => s.ResolveAsync(id, new ResolveWorkItemRequest(Note), default))).Data!;

        resolved.Status.Should().Be(WorkItemStatus.Resolved);
        resolved.ResolutionNote.Should().Be(Note);
        resolved.ResolvedBy.Should().Be("Luis Ortega");
        resolved.ResolvedAt.Should().Be(_host.Db.Clock.UtcNow);
        resolved.Actions.Should().OnlyContain(a => !a.Allowed);
        (await _host.WorkItems(luis, s => s.GetCountsAsync(default))).Data!.AllOpen.Should().Be(16);
        (await _host.WorkItems(luis, s => s.ResolveAsync(id, new ResolveWorkItemRequest(Note), default))).ErrorCode.Should().Be(WorkItemErrorCodes.Resolved);
    }

    [Fact]
    public async Task Read_only_users_cannot_use_the_work_queue()
    {
        await _host.SeedAsync();
        var readOnly = await _host.ReadOnlyAsync();

        (await _host.WorkItems(readOnly, s => s.GetPageAsync(new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.WorkItems(readOnly, s => s.GetCountsAsync(default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.WorkItems(readOnly, async s => await s.GetAsync(await ItemIdAsync("WQ-1042"), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    private Task<Guid> ItemIdAsync(string number) => _host.Query(db => db.WorkQueueItems.Where(w => w.Number == number).Select(w => w.Id).SingleAsync());
}
