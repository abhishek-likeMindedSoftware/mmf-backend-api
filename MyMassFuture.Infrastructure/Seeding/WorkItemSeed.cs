using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// The demo work queue for the types that have their data seeded so far (06-seed-data.md "Work queue"): a LockedAccount item
/// for each locked record (Lin's is WQ-1042, assigned to Luis), UnmatchedStudent items for five accounts that searched twice
/// without a match, and WQ-1039 for the rows of offer file v1 that did not load. Numbered WQ-1037 on; the SQL Server sequence
/// then restarts after the last one. Delivery, correction and question items come with their tasks.
/// </summary>
internal sealed class WorkItemSeed
{
    public const int FirstNumber = 1037;
    public const int OfferFileErrorNumber = 1039;
    public const int LinNumber = 1042;
    public const int UnmatchedItems = 5;
    public const int OverdueDays = 3;

    private readonly MyMassFutureDbContext _db;
    private readonly DateOnly _today;

    public WorkItemSeed(MyMassFutureDbContext db, DateOnly today)
    {
        _db = db;
        _today = today;
    }

    public async Task AddAsync(Func<CancellationToken, Task<int>> save, CancellationToken cancellationToken)
    {
        var luis = await UserIdAsync("luis", cancellationToken);
        var erin = await UserIdAsync("erin", cancellationToken);

        var locked = await _db.Students.AsNoTracking()
            .Where(s => s.LinkStatus == LinkStatus.Locked)
            .OrderBy(s => s.Sasid)
            .Select(s => new
            {
                s.Id,
                s.Sasid,
                Attempt = _db.LinkAttempts
                    .Where(a => a.CandidateStudentId == s.Id && a.Result == LinkResult.Locked)
                    .OrderByDescending(a => a.FailedSetCount)
                    .Select(a => new { a.Id, a.FailedSetCount })
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        // A few dozen rows: grouped in memory.
        var noMatch = await _db.LinkAttempts.AsNoTracking()
            .Where(a => a.Step == LinkStep.FindRecord && a.Result == LinkResult.NoMatch)
            .Select(a => new { a.Id, a.UserId, a.EnteredFirstName, a.EnteredLastName, a.EnteredDateOfBirth, a.User.Email })
            .ToListAsync(cancellationToken);
        var unmatchedItems = noMatch
            .GroupBy(a => a.UserId)
            .Where(g => g.Count() >= 2)
            .Select(g => new { Latest = g.OrderByDescending(a => a.EnteredDateOfBirth).ThenBy(a => a.Id).First(), Searches = g.Count() })
            .OrderBy(u => u.Latest.Email, StringComparer.Ordinal)
            .Take(UnmatchedItems)
            .Select(u => new
            {
                u.Latest.Id,
                u.Latest.EnteredFirstName,
                u.Latest.EnteredLastName,
                u.Latest.EnteredDateOfBirth,
                u.Searches,
            })
            .ToList();

        var v1Error = await _db.OfferFiles.AsNoTracking()
            .Where(f => f.Version == 1 && f.Term.Code == OfferSeed.TermCode)
            .Select(f => new
            {
                f.Version,
                Failed = f.Records.Count(r => r.Status == RecordStatus.Error || r.Status == RecordStatus.Duplicate),
                First = f.Records
                    .Where(r => r.Status == RecordStatus.Error || r.Status == RecordStatus.Duplicate)
                    .OrderBy(r => r.RowNumber)
                    .Select(r => new { r.Id, r.RowNumber, r.StudentId })
                    .FirstOrDefault(),
            })
            .FirstOrDefaultAsync(cancellationToken);

        var items = new List<WorkQueueItem>();
        var lin = locked.FirstOrDefault(s => s.Sasid == StudentSeed.LinSasid);
        foreach (var student in locked.Where(s => s.Attempt is not null))
        {
            items.Add(new WorkQueueItem
            {
                Type = WorkItemType.LockedAccount,
                Priority = Priority.High,
                StudentId = student.Id,
                RelatedEntityName = WorkItemFactory.LinkAttemptEntity,
                RelatedEntityId = student.Attempt!.Id,
                Summary = WorkItemFactory.LockedSummary(student.Attempt.FailedSetCount),
                DueDate = WorkItemFactory.DueDate(Priority.High, _today),
            });
        }

        foreach (var account in unmatchedItems)
        {
            items.Add(new WorkQueueItem
            {
                Type = WorkItemType.UnmatchedStudent,
                Priority = Priority.Normal,
                RelatedEntityName = WorkItemFactory.LinkAttemptEntity,
                RelatedEntityId = account.Id,
                Summary = WorkItemFactory.UnmatchedSummary(
                    account.EnteredFirstName ?? string.Empty, account.EnteredLastName ?? string.Empty, account.EnteredDateOfBirth ?? default, account.Searches),
                DueDate = WorkItemFactory.DueDate(Priority.Normal, _today),
            });
        }

        WorkQueueItem? offerFileItem = null;
        if (v1Error?.First is { } first)
        {
            offerFileItem = new WorkQueueItem
            {
                Type = WorkItemType.OfferFileError,
                Priority = Priority.Normal,
                StudentId = first.StudentId,
                RelatedEntityName = WorkItemFactory.OfferFileRecordEntity,
                RelatedEntityId = first.Id,
                Summary = WorkItemFactory.OfferFileErrorSummary(v1Error.Failed, v1Error.Version, first.RowNumber, 0),
                DueDate = WorkItemFactory.DueDate(Priority.Normal, _today),
                AssignedToId = erin,
                Status = WorkItemStatus.InProgress,
            };
        }

        // Numbers: WQ-1039 is the offer file item and WQ-1042 is Lin's; the others fill the gaps in order.
        var linItem = items.FirstOrDefault(i => lin is not null && i.StudentId == lin.Id);
        var rest = new Queue<WorkQueueItem>(items.Where(i => i != linItem));
        var numbered = new List<WorkQueueItem>();
        var total = items.Count + (offerFileItem is null ? 0 : 1);
        for (var number = FirstNumber; numbered.Count < total; number++)
        {
            var item = number == OfferFileErrorNumber && offerFileItem is not null ? offerFileItem
                : number == LinNumber && linItem is not null ? linItem
                : rest.Count > 0 ? rest.Dequeue()
                : null;
            if (item is null)
            {
                continue;
            }

            item.Number = WorkItemRepository.Format(number);
            numbered.Add(item);
        }

        if (linItem is not null)
        {
            linItem.AssignedToId = luis;
        }

        // A few more for Luis, and two overdue, so the chips and views have something to show.
        foreach (var item in numbered.Where(i => i != linItem && i != offerFileItem).Take(2))
        {
            item.AssignedToId = luis;
            item.Status = WorkItemStatus.InProgress;
        }

        foreach (var item in numbered.Where(i => i.Type == WorkItemType.UnmatchedStudent).Take(2))
        {
            item.DueDate = _today.AddDays(-OverdueDays);
        }

        _db.WorkQueueItems.AddRange(numbered);
        await save(cancellationToken);

        if (_db.Database.IsSqlServer() && numbered.Count > 0)
        {
            // Later items continue after the seeded numbers. ALTER SEQUENCE takes no parameters; the value is a number we computed.
            var next = numbered.Max(i => int.Parse(i.Number[WorkItemRepository.NumberPrefix.Length..], CultureInfo.InvariantCulture)) + 1;
            var sql = "ALTER SEQUENCE [" + MyMassFutureDbContext.WorkItemNumberSequence + "] RESTART WITH " + next.ToString(CultureInfo.InvariantCulture);
            await _db.Database.ExecuteSqlRawAsync(sql, cancellationToken);
        }
    }

    private async Task<Guid> UserIdAsync(string persona, CancellationToken cancellationToken)
    {
        var email = DemoPersonas.All.Single(p => p.Key == persona).Email;
        return await _db.AppUsers.AsNoTracking().Where(u => u.Email == email).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException($"The {persona} persona is missing; load the accounts first.");
    }
}
