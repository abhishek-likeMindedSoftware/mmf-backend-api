using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Services.Students;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// The demo profile corrections (DHE_CONSOLE_PLAN.md section 10.5, 06-seed-data.md "Work queue"): five open requests from
/// linked students who are not personas (last name spelling, middle name, date of birth, graduation year, high school), each
/// with its ProfileCorrection work item. Two are overdue and one is assigned to Luis. Every requested value can be approved.
/// Runs once, also on a database seeded before corrections existed; work item numbers come from the normal sequence.
/// </summary>
internal static class CorrectionSeed
{
    public const int Requests = 5;
    public const int OverdueDays = 2;
    public const string MiddleNameRequested = "Rose";

    public static async Task<bool> IsNeededAsync(MyMassFutureDbContext db, CancellationToken cancellationToken) =>
        !await db.ProfileChangeRequests.IgnoreQueryFilters().AnyAsync(cancellationToken)
        && await db.Students.AnyAsync(s => s.UserId != null, cancellationToken);

    public static async Task AddAsync(MyMassFutureDbContext db, DateOnly today, Func<CancellationToken, Task<int>> save, CancellationToken cancellationToken)
    {
        string[] personas = [StudentSeed.MayaSasid, StudentSeed.JordanSasid, StudentSeed.LinSasid];
        var students = await db.Students
            .Include(s => s.HighSchool)
            .Where(s => s.UserId != null && !personas.Contains(s.Sasid))
            .OrderBy(s => s.Sasid)
            .Take(Requests)
            .ToListAsync(cancellationToken);
        if (students.Count < Requests)
        {
            return;
        }

        var otherSchool = await db.HighSchools.AsNoTracking()
            .Where(h => h.IsActive && h.Id != students[4].HighSchoolId)
            .OrderBy(h => h.Name)
            .Select(h => h.Name)
            .FirstOrDefaultAsync(cancellationToken);
        if (otherSchool is null)
        {
            return;
        }

        var luisEmail = DemoPersonas.All.Single(p => p.Key == "luis").Email;
        var luis = await db.AppUsers.AsNoTracking()
            .Where(u => u.Email == luisEmail)
            .Select(u => (Guid?)u.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var requests = new (Student Student, string Field, string Requested, string Reason)[]
        {
            (students[0], StudentCorrections.LastName, Respell(students[0].LastName), "My last name is spelled wrong on my school record."),
            (students[1], StudentCorrections.MiddleName, MiddleNameRequested, "My middle name is missing from my record."),
            (students[2], StudentCorrections.DateOfBirth,
                students[2].DateOfBirth.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "My birthday is one day off. My birth certificate shows the right date."),
            (students[3], StudentCorrections.GraduationYear,
                (students[3].GraduationYear - 1).ToString(CultureInfo.InvariantCulture), "I am graduating a year early with extra credits."),
            (students[4], StudentCorrections.HighSchool, otherSchool, "I changed schools in September and my record still shows the old one."),
        };

        var items = new WorkItemRepository(db);
        for (var i = 0; i < requests.Length; i++)
        {
            var (student, field, requested, reason) = requests[i];
            var correction = new ProfileChangeRequest
            {
                StudentId = student.Id,
                FieldName = field,
                CurrentValue = StudentCorrections.CurrentValue(student, field),
                RequestedValue = requested,
                Reason = reason,
                Status = ChangeRequestStatus.Submitted,
            };
            db.ProfileChangeRequests.Add(correction);

            var item = new WorkQueueItem
            {
                Number = await items.NextNumberAsync(cancellationToken),
                Type = WorkItemType.ProfileCorrection,
                Priority = Priority.Normal,
                Status = i == 0 && luis is not null ? WorkItemStatus.InProgress : WorkItemStatus.New,
                AssignedToId = i == 0 ? luis : null,
                StudentId = student.Id,
                RelatedEntityName = WorkItemFactory.CorrectionEntity,
                RelatedEntityId = correction.Id,
                Summary = $"{student.FirstName} {student.LastName} asked to change their {StudentCorrections.Words(field)}",
                DueDate = i < 2 ? today.AddDays(-OverdueDays) : WorkItemFactory.DueDate(Priority.Normal, today),
            };
            db.WorkQueueItems.Add(item);
            correction.WorkQueueItemId = item.Id;

            // Saved one by one so the next number (MAX + 1 outside SQL Server) sees the last one.
            await save(cancellationToken);
        }
    }

    /// <summary>The last name with its second and third letters swapped, the kind of typo a correction fixes.</summary>
    private static string Respell(string lastName) =>
        lastName.Length < 3 || lastName[1] == lastName[2]
            ? lastName + "e"
            : string.Concat(lastName[..1], lastName[2].ToString(), lastName[1].ToString(), lastName[3..]);
}
