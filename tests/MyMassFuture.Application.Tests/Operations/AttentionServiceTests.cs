using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Overview;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Console;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>
/// The console badges and bell (DHE_CONSOLE_PLAN.md section 8.3) over the demo seed: DHE operators see the work queue and failed
/// deliveries, read-only staff do not see the queue, and a college sees only its own students. Counts are checked against
/// the slow way (distinct students in the tables).
/// </summary>
public sealed class AttentionServiceTests : IDisposable
{
    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Operators_see_the_work_queue_and_what_students_and_deliveries_wait_on()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var open = await _host.Query(db => db.WorkQueueItems.CountAsync(w => w.Status != WorkItemStatus.Resolved));
        var corrections = await _host.Query(
            db => db.WorkQueueItems.CountAsync(w => w.Status != WorkItemStatus.Resolved && w.Type == WorkItemType.ProfileCorrection));
        var messages = await UnreadMessageStudentsAsync(null);
        var failed = await DeliveryStudentsAsync(DeliveryStatus.Failed, null);
        var documents = await DocumentStudentsAsync(null);

        var items = (await Attention(erin)).Data!.Items;

        Count(items, AttentionKeys.WorkQueue).Should().Be(open);
        Count(items, AttentionKeys.Corrections).Should().Be(corrections);
        Count(items, AttentionKeys.Messages).Should().Be(messages);
        Count(items, AttentionKeys.Deliveries).Should().Be(failed);
        Count(items, AttentionKeys.DocumentRequests).Should().Be(documents);
        items.Should().OnlyContain(i => i.Count > 0, "a zero never shows as a badge");
    }

    [Fact]
    public async Task A_student_with_several_unread_messages_counts_once_and_a_read_message_does_not_count()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var before = Count((await Attention(erin)).Data!.Items, AttentionKeys.Messages);
        var studentId = await _host.Query(db => db.Students.OrderBy(s => s.Id).Select(s => s.Id).FirstAsync());
        await AddThreadAsync(studentId, unread: 3, read: 2);

        var items = (await Attention(erin)).Data!.Items;

        // The student may already have had an unread message; either way the three new ones add at most one student, not three.
        (Count(items, AttentionKeys.Messages) - before).Should().BeInRange(0, 1);
        Count(items, AttentionKeys.Messages).Should().Be(await UnreadMessageStudentsAsync(null));
    }

    [Fact]
    public async Task Read_only_staff_do_not_see_the_work_queue_or_documents()
    {
        await _host.SeedAsync();

        var items = (await Attention(await _host.ReadOnlyAsync())).Data!.Items;

        items.Select(i => i.Key).Should().NotContain(
            [AttentionKeys.WorkQueue, AttentionKeys.Corrections, AttentionKeys.DocumentRequests]);
    }

    [Fact]
    public async Task A_college_sees_only_its_own_students_and_deliveries_to_acknowledge()
    {
        await _host.SeedAsync(demoDeliveries: true);
        var dana = await _host.InstitutionUserAsync();
        var college = dana.InstitutionId!.Value;

        var items = (await Attention(dana)).Data!.Items;

        items.Select(i => i.Key).Should().NotContain([AttentionKeys.WorkQueue, AttentionKeys.Corrections]);
        Count(items, AttentionKeys.Messages).Should().Be(await UnreadMessageStudentsAsync(college));
        Count(items, AttentionKeys.Deliveries).Should().Be(await DeliveryStudentsAsync(DeliveryStatus.Delivered, college));
        Count(items, AttentionKeys.DocumentRequests).Should().Be(await DocumentStudentsAsync(college));
        items.Where(i => i.Key == AttentionKeys.Deliveries).Should().OnlyContain(i => i.Route.Contains("Delivered"));
    }

    [Fact]
    public async Task Students_and_college_users_without_a_college_are_forbidden()
    {
        await _host.SeedAsync();
        var noCollege = await _host.StaffAsync("dana", RoleConstants.InstitutionUser);
        noCollege.InstitutionId = null;

        (await Attention(FakeCurrentUser.Student(Guid.NewGuid()))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await Attention(noCollege)).ErrorCode.Should().Be(ErrorCodes.Forbidden);
    }

    private async Task<ServiceResult<AttentionDto>> Attention(FakeCurrentUser user)
    {
        _host.Db.CurrentUser = user;
        await using var context = _host.Db.NewContext();
        var service = new AttentionService(new AttentionRepository(context), new WorkItemRepository(context), user, _host.Db.Clock);
        return await service.GetAsync(default);
    }

    private static int Count(IEnumerable<AttentionItemDto> items, string key) => items.FirstOrDefault(i => i.Key == key)?.Count ?? 0;

    private Task<int> UnreadMessageStudentsAsync(Guid? college) => _host.Query(async db =>
        (await db.Messages
            .Where(m => m.SenderType == ActorType.Student && m.ReadByStaffAt == null && (college == null || m.Thread.InstitutionId == college))
            .Select(m => m.Thread.StudentId).Distinct().ToListAsync()).Count);

    private Task<int> DeliveryStudentsAsync(DeliveryStatus status, Guid? college) => _host.Query(async db =>
        (await db.Deliveries
            .Where(d => d.Status == status && (college == null || d.InstitutionId == college))
            .Select(d => d.Claim.StudentId).Distinct().ToListAsync()).Count);

    private Task<int> DocumentStudentsAsync(Guid? college) => _host.Query(async db =>
        (await db.DocumentRequests
            .Where(r => r.Status == DocumentRequestStatus.Uploaded && (college == null || r.InstitutionId == college))
            .Select(r => r.StudentId).Distinct().ToListAsync()).Count);

    private async Task AddThreadAsync(Guid studentId, int unread, int read)
    {
        await using var db = _host.Db.NewContext();
        var now = _host.Db.Clock.UtcNow;
        var thread = new Core.Entities.MessageThread
        {
            StudentId = studentId, Subject = "Question", Category = ThreadCategory.Question, Status = ThreadStatus.Open, LastMessageAt = now,
        };
        for (var i = 0; i < unread; i++)
        {
            thread.Messages.Add(new Core.Entities.Message { SenderType = ActorType.Student, Body = $"Unread {i}", SentAt = now, ReadByStudentAt = now });
        }

        for (var i = 0; i < read; i++)
        {
            thread.Messages.Add(new Core.Entities.Message
            {
                SenderType = ActorType.Student, Body = $"Read {i}", SentAt = now, ReadByStudentAt = now, ReadByStaffAt = now,
            });
        }

        db.MessageThreads.Add(thread);
        await db.SaveChangesAsync();
    }
}
