using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// The Reset demo action (06-seed-data.md, "The demo script"): undoes what the script changes so it can run again, with soft
/// deletes only, in one transaction.
/// <list type="bullet">
/// <item>Maya, Jordan and Lin: every claim with its acknowledgments, consents, consent requests, events, deliveries (and their
/// attempts and work items), claim answers and claim receipts is removed, and their claimed offers are Available again.</item>
/// <item>Jordan: his account is unlinked from his record, and his link attempts and checklist are removed.</item>
/// <item>Lin: locked again, with the attempts after the lock removed; WQ-1042 is New and assigned to Luis.</item>
/// <item>The <c>claim_next_steps</c> content block: versions after 2 are removed and version 2 is Published.</item>
/// <item>Maya <c>claimed</c>: a new Salem State claim, submitted with her guardian's consent and delivered.</item>
/// </list>
/// Everything else (other students, offer files, the outbox, audit history) is left as it is.
/// </summary>
public sealed class DemoResetter : IDemoResetter
{
    /// <summary>The <c>claim_next_steps</c> version the seed publishes (version 1 is its Retired history).</summary>
    public const int ClaimNextStepsSeededVersion = 2;

    private const string English = "en";

    private readonly MyMassFutureDbContext _db;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;
    private readonly ILogger<DemoResetter> _logger;

    public DemoResetter(MyMassFutureDbContext db, IAuditContext auditContext, IClock clock, ILogger<DemoResetter> logger)
    {
        _db = db;
        _auditContext = auditContext;
        _clock = clock;
        _logger = logger;
    }

    public async Task<IReadOnlyList<string>> ResetAsync(bool mayaClaimed, CancellationToken cancellationToken)
    {
        var changes = new List<string>();
        var reason = _auditContext.Reason;
        var strategy = _db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async ct =>
        {
            changes.Clear();
            await using var transaction = await _db.Database.BeginTransactionAsync(ct);
            Task<int> Save(CancellationToken token)
            {
                // The audit context clears the reason after every save.
                _auditContext.Reason = reason;
                return _db.SaveChangesAsync(token);
            }

            List<string> personas = [StudentSeed.MayaSasid, StudentSeed.JordanSasid, StudentSeed.LinSasid];
            var students = await _db.Students.Where(s => personas.Contains(s.Sasid)).ToListAsync(ct);
            var ids = students.Select(s => s.Id).ToList();

            var claims = await RemoveClaimsAsync(ids, ct);
            changes.Add(claims == 1 ? "1 persona claim was removed." : $"{claims} persona claims were removed.");
            var offers = await _db.Offers.Where(o => ids.Contains(o.StudentId) && o.Status == OfferStatus.Claimed).ToListAsync(ct);
            offers.ForEach(o => o.Status = OfferStatus.Available);
            await Save(ct);

            if (students.FirstOrDefault(s => s.Sasid == StudentSeed.JordanSasid) is { } jordan && await ResetJordanAsync(jordan, ct))
            {
                changes.Add("Jordan Pierre is not linked again.");
            }

            if (students.FirstOrDefault(s => s.Sasid == StudentSeed.LinSasid) is { } lin && await ResetLinAsync(lin, ct))
            {
                changes.Add("Lin Chen is locked again and WQ-1042 is open.");
            }

            await Save(ct);

            if (await ResetClaimNextStepsAsync(Save, ct))
            {
                changes.Add("The claim next steps content is back to version 2.");
            }

            if (mayaClaimed)
            {
                var number = await new DeliverySeed(_db, _clock).AddDeliveredClaimAsync(
                    StudentSeed.MayaSasid, DeliverySeed.SalemStateCode, underEighteen: true, Save, ct);
                changes.Add(number is null
                    ? "Maya has no Available Salem State offer, so no claim was made."
                    : $"Maya claimed her Salem State spot ({number}), delivered.");
            }
            else
            {
                changes.Add("Maya has no claim.");
            }

            await transaction.CommitAsync(ct);
        }, cancellationToken);

        _logger.LogInformation("The demo was reset: {Changes}", string.Join(" ", changes));
        return changes;
    }

    /// <summary>Removes the students' claims and everything hanging off them; returns how many claims.</summary>
    private async Task<int> RemoveClaimsAsync(List<Guid> studentIds, CancellationToken cancellationToken)
    {
        var claims = await _db.Claims
            .Include(c => c.Acknowledgments)
            .Include(c => c.Consents)
            .Include(c => c.Events)
            .Include(c => c.Deliveries).ThenInclude(d => d.Attempts)
            .Where(c => studentIds.Contains(c.StudentId))
            .ToListAsync(cancellationToken);
        if (claims.Count == 0)
        {
            return 0;
        }

        var claimIds = claims.Select(c => (Guid?)c.Id).ToList();
        var requiredIds = claims.Select(c => c.Id).ToList();
        var deliveryIds = claims.SelectMany(c => c.Deliveries).Select(d => (Guid?)d.Id).ToList();

        _db.ConsentRequests.RemoveRange(await _db.ConsentRequests.Where(r => requiredIds.Contains(r.ClaimId)).ToListAsync(cancellationToken));
        _db.ClaimEvents.RemoveRange(await _db.ClaimEvents.Where(e => e.ClaimId != null && claimIds.Contains(e.ClaimId)).ToListAsync(cancellationToken));
        _db.ProfileAnswers.RemoveRange(await _db.ProfileAnswers.Where(a => claimIds.Contains(a.ClaimId)).ToListAsync(cancellationToken));
        _db.ProfileSectionEntries.RemoveRange(await _db.ProfileSectionEntries.Where(e => claimIds.Contains(e.ClaimId)).ToListAsync(cancellationToken));
        _db.ProfileSubmissions.RemoveRange(await _db.ProfileSubmissions.Where(p => claimIds.Contains(p.ClaimId)).ToListAsync(cancellationToken));
        _db.WorkQueueItems.RemoveRange(await _db.WorkQueueItems
            .Where(w => w.RelatedEntityName == WorkItemFactory.DeliveryEntity && deliveryIds.Contains(w.RelatedEntityId))
            .ToListAsync(cancellationToken));
        _db.StudentDocuments.RemoveRange(await _db.StudentDocuments
            .Where(d => studentIds.Contains(d.StudentId) && d.Category == DocumentCategory.ClaimReceipt)
            .ToListAsync(cancellationToken));

        foreach (var claim in claims)
        {
            _db.ClaimAcknowledgments.RemoveRange(claim.Acknowledgments);
            _db.ClaimConsents.RemoveRange(claim.Consents);
            foreach (var delivery in claim.Deliveries)
            {
                _db.DeliveryAttempts.RemoveRange(delivery.Attempts);
                _db.Deliveries.Remove(delivery);
            }

            _db.Claims.Remove(claim);
        }

        return claims.Count;
    }

    /// <summary>Jordan's account and record are not linked, as the seed leaves them; true when something changed.</summary>
    private async Task<bool> ResetJordanAsync(Student jordan, CancellationToken cancellationToken)
    {
        var email = DemoPersonas.Find("jordan")?.Email;
        var userId = await _db.AppUsers.Where(u => u.Email == email).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(cancellationToken);
        var attempts = await _db.LinkAttempts
            .Where(a => (userId != null && a.UserId == userId.Value) || a.CandidateStudentId == jordan.Id)
            .ToListAsync(cancellationToken);
        var tasks = await _db.StudentTasks.Where(t => t.StudentId == jordan.Id).ToListAsync(cancellationToken);
        var changed = jordan.UserId is not null || jordan.LinkStatus != LinkStatus.NotLinked || attempts.Count > 0 || tasks.Count > 0;

        jordan.UserId = null;
        jordan.LinkStatus = LinkStatus.NotLinked;
        jordan.LinkedAt = null;
        _db.LinkAttempts.RemoveRange(attempts);
        _db.StudentTasks.RemoveRange(tasks);
        return changed;
    }

    /// <summary>Lin is locked after her three failed sets, and her work item waits for Luis; true when something changed.</summary>
    private async Task<bool> ResetLinAsync(Student lin, CancellationToken cancellationToken)
    {
        var attempts = await _db.LinkAttempts.Where(a => a.CandidateStudentId == lin.Id).OrderBy(a => a.CreatedAt).ToListAsync(cancellationToken);
        var locked = attempts.FirstOrDefault(a => a.Result == LinkResult.Locked);
        List<LinkAttempt> later = locked is null ? [] : [.. attempts.Where(a => a.CreatedAt > locked.CreatedAt)];
        var number = WorkItemRepository.Format(WorkItemSeed.LinNumber);
        var item = await _db.WorkQueueItems.FirstOrDefaultAsync(w => w.Number == number, cancellationToken);
        var changed = lin.UserId is not null || lin.LinkStatus != LinkStatus.Locked || later.Count > 0 || (item is not null && item.Status != WorkItemStatus.New);

        lin.UserId = null;
        lin.LinkStatus = LinkStatus.Locked;
        lin.LinkedAt = null;
        _db.LinkAttempts.RemoveRange(later);

        if (item is not null)
        {
            var luis = DemoPersonas.Find("luis")?.Email;
            item.Status = WorkItemStatus.New;
            item.ResolutionNote = null;
            item.ResolvedAt = null;
            item.ResolvedByUserName = null;
            item.AssignedToId = await _db.AppUsers.Where(u => u.Email == luis).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(cancellationToken);
        }

        return changed;
    }

    /// <summary>Removes the versions the demo added to <c>claim_next_steps</c> and publishes version 2 again; true when something changed.</summary>
    private async Task<bool> ResetClaimNextStepsAsync(Func<CancellationToken, Task<int>> save, CancellationToken cancellationToken)
    {
        var versions = await _db.ContentBlocks.Where(b => b.Key == ContentBlockKeys.ClaimNextSteps).ToListAsync(cancellationToken);
        var added = versions.Where(b => b.Language != English || b.Version > ClaimNextStepsSeededVersion).ToList();
        var seeded = versions.FirstOrDefault(b => b.Language == English && b.Version == ClaimNextStepsSeededVersion);
        if (added.Count == 0 && (seeded is null || seeded.Status == PublishStatus.Published))
        {
            return false;
        }

        // One Published version per key and language (a filtered unique index): remove the added ones first, then publish.
        _db.ContentBlocks.RemoveRange(added);
        await save(cancellationToken);
        if (seeded is not null)
        {
            seeded.Status = PublishStatus.Published;
            await save(cancellationToken);
        }

        return true;
    }
}
