using Microsoft.EntityFrameworkCore;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// What Maya (the linked demo student) finds in the portal's record pages: a document request, a message from DHE and one from a
/// college, a few notifications and a little activity. Jordan and Lin have none (one is not linked yet, one is locked).
/// Also makes sure the checklist template for document requests exists. Runs once; the checklist itself is generated from her situation.
/// </summary>
internal static class RecordsSeed
{
    public static async Task<bool> IsNeededAsync(MyMassFutureDbContext db, CancellationToken cancellationToken) =>
        !await db.TaskTemplates.IgnoreQueryFilters().AnyAsync(t => t.Code == ContentSeed.DocumentRequestTaskCode, cancellationToken)
        || (await db.Students.IgnoreQueryFilters().AnyAsync(s => s.Sasid == StudentSeed.MayaSasid, cancellationToken)
            && !await db.DocumentRequests.IgnoreQueryFilters().AnyAsync(cancellationToken));

    public static async Task AddAsync(MyMassFutureDbContext db, DateTime now, CancellationToken cancellationToken)
    {
        if (!await db.TaskTemplates.IgnoreQueryFilters().AnyAsync(t => t.Code == ContentSeed.DocumentRequestTaskCode, cancellationToken))
        {
            db.TaskTemplates.Add(new TaskTemplate
            {
                Code = ContentSeed.DocumentRequestTaskCode, Title = "Send the document you were asked for", Description = "A college or DHE asked you for a document.",
                Stage = TaskStage.AfterClaim, AppliesWhen = TaskCondition.OpenDocumentRequest, DueRule = DueRule.None, CompletionMode = CompletionMode.System,
                SortOrder = (await db.TaskTemplates.IgnoreQueryFilters().MaxAsync(t => (int?)t.SortOrder, cancellationToken) ?? 0) + 1,
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        var maya = await db.Students.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Sasid == StudentSeed.MayaSasid, cancellationToken);
        if (maya is null || await db.DocumentRequests.IgnoreQueryFilters().AnyAsync(cancellationToken)) return;

        var offers = await db.Offers.Include(o => o.Institution).Where(o => o.StudentId == maya.Id && o.Status == OfferStatus.Available)
            .OrderBy(o => o.Institution.ShortName).ToListAsync(cancellationToken);
        var first = offers.FirstOrDefault()?.Institution;
        var second = offers.Skip(1).FirstOrDefault()?.Institution;
        var today = DateOnly.FromDateTime(now);

        db.DocumentRequests.AddRange(
            new DocumentRequest
            {
                StudentId = maya.Id, InstitutionId = first?.Id, Title = "Final high school transcript",
                Instructions = "Ask your school counselor for an official transcript once your grades are posted. A photo of the whole page is fine for now.",
                Status = DocumentRequestStatus.Requested, DueDate = today.AddDays(45), RequestedAt = now.AddDays(-3),
            },
            new DocumentRequest
            {
                StudentId = maya.Id, InstitutionId = null, Title = "Proof of Massachusetts residency",
                Instructions = "A recent utility bill or a school letter showing your address.",
                Status = DocumentRequestStatus.Requested, DueDate = today.AddDays(30), RequestedAt = now.AddDays(-5),
            });

        var dhe = new MessageThread { StudentId = maya.Id, Subject = "Welcome to MyMassFuture", Category = ThreadCategory.General, LastMessageAt = now.AddDays(-2) };
        dhe.Messages.Add(new Message
        {
            SenderType = ActorType.Staff, SenderUserName = "Erin Walsh (DHE)", SentAt = now.AddDays(-2),
            Body = "Welcome, Maya! Your offers are ready. If you have a question about claiming your spot, write to us here and we will reply within two business days.",
        });
        db.MessageThreads.Add(dhe);

        if (second is not null)
        {
            var college = new MessageThread
            {
                StudentId = maya.Id, InstitutionId = second.Id, Subject = "Question about housing", Category = ThreadCategory.Question,
                LastMessageAt = now.AddDays(-1),
            };
            college.Messages.Add(new Message
            {
                SenderType = ActorType.Student, SentAt = now.AddDays(-2).AddHours(-3), ReadByStudentAt = now.AddDays(-2).AddHours(-3),
                Body = "When can I apply for a room on campus? I plan to live there in the fall.",
            });
            college.Messages.Add(new Message
            {
                SenderType = ActorType.Institution, SenderUserName = "Admissions Office", SentAt = now.AddDays(-1),
                Body = "Housing applications open after you claim your spot. We will send the link to your email. Please keep the deadline in mind.",
            });
            db.MessageThreads.Add(college);
        }

        db.Notifications.AddRange(
            new Notification
            {
                StudentId = maya.Id, Type = NotificationType.Deadline, Channel = NotificationChannel.InApp, Title = "Your claim deadline is coming up",
                Body = "Claim your spot before the deadline to keep your offer.", LinkUrl = "/portal/claim", Status = NotificationStatus.Sent, SentAt = now.AddDays(-1),
            },
            new Notification
            {
                StudentId = maya.Id, Type = NotificationType.Document, Channel = NotificationChannel.InApp, Title = "A document was requested",
                Body = "Please send your final high school transcript.", LinkUrl = "/portal/documents", Status = NotificationStatus.Sent, SentAt = now.AddDays(-3),
            },
            new Notification
            {
                StudentId = maya.Id, Type = NotificationType.Message, Channel = NotificationChannel.InApp, Title = "New message from DHE",
                Body = "Welcome to MyMassFuture.", LinkUrl = "/portal/messages", Status = NotificationStatus.Sent, SentAt = now.AddDays(-2),
            },
            new Notification
            {
                StudentId = maya.Id, Type = NotificationType.Offer, Channel = NotificationChannel.InApp, Title = "You have new offers",
                Body = "See what each college offered you.", LinkUrl = "/portal/offers", Status = NotificationStatus.Sent, SentAt = now.AddDays(-6), ReadAt = now.AddDays(-5),
            });

        foreach (var offer in offers.Take(2))
        {
            db.ClaimEvents.Add(new ClaimEvent
            {
                StudentId = maya.Id, OfferId = offer.Id, EventType = ClaimEventType.OfferViewed, ActorType = ActorType.Student,
                Summary = $"You viewed your offer from {offer.Institution.ShortName}.", OccurredAt = now.AddDays(-4),
            });
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
