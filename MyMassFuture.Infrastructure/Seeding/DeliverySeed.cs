using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Deliveries;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Application.Services.Deliveries;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// The demo claims and their deliveries (06-seed-data.md "Claims and deliveries"): an Institution portal channel for every
/// participating college without one (no college has a real admissions API yet), then 180 claims of linked students who are
/// not personas: 12 Draft, 140 Delivered, 25 Acknowledged and 3 Withdrawn. Salem State gets up to 38 (32 Delivered and 6
/// Acknowledged by Dana). A portal delivery cannot fail, so nothing is Queued or Failed. Payloads are built as the
/// dispatcher builds them.
/// </summary>
internal sealed class DeliverySeed
{
    public const string SalemStateCode = "SSU";

    public const int SalemStateClaims = 38;
    public const int SalemStateAcknowledged = 6;
    public const int OtherDelivered = 108;
    public const int OtherAcknowledged = 19;
    public const int OtherWithdrawn = 3;
    public const int OtherDrafts = 12;

    private const int DraftStep = 2;
    private const int SubmittedStep = 7;
    private const int SubmittedDaysBackMin = 3;
    private const int SubmittedDaysBackSpread = 25;
    private const string WithdrawReason = "other_college";

    /// <summary>The portal send follows the save at once; a second later keeps the Delivered event after the Submitted one.</summary>
    private const int SendAfterSaveSeconds = 1;

    private readonly MyMassFutureDbContext _db;
    private readonly DateTime _now;

    public DeliverySeed(MyMassFutureDbContext db, IClock clock)
    {
        _db = db;
        _now = clock.UtcNow;
    }

    /// <summary>Runs once: never after a delivery exists, including one the live demo created.</summary>
    public static async Task<bool> IsNeededAsync(MyMassFutureDbContext db, CancellationToken cancellationToken) =>
        !await db.Deliveries.IgnoreQueryFilters().AnyAsync(cancellationToken);

    public async Task AddAsync(Func<CancellationToken, Task<int>> save, CancellationToken cancellationToken)
    {
        var term = await _db.Terms.SingleOrDefaultAsync(t => t.Code == OfferSeed.TermCode, cancellationToken);
        if (term is null)
        {
            return;
        }

        var channels = await AddChannelsAsync(cancellationToken);
        await save(cancellationToken);

        var acknowledgments = await _db.AcknowledgmentTemplates
            .Where(t => t.Status == PublishStatus.Published)
            .OrderBy(t => t.SortOrder)
            .ToListAsync(cancellationToken);
        var consents = await _db.ConsentTemplates
            .Where(t => t.Status == PublishStatus.Published && t.AppliesTo == ConsentParty.Student && !t.Under18Only)
            .ToListAsync(cancellationToken);
        var acknowledgers = await AcknowledgersAsync(cancellationToken);

        var plan = await PlanAsync(term.Id, cancellationToken);
        var students = new DeliveryRepository(_db);
        var claimNumbers = new ClaimRepository(_db);
        var offerIds = plan.Select(p => p.Candidate.OfferId).ToList();
        var offers = await _db.Offers
            .Include(o => o.Institution)
            .Include(o => o.Program)
            .Where(o => offerIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, cancellationToken);

        for (var i = 0; i < plan.Count; i++)
        {
            var (candidate, outcome) = plan[i];
            var offer = offers[candidate.OfferId];
            var submittedAt = _now.AddDays(-(SubmittedDaysBackMin + (i % SubmittedDaysBackSpread))).AddMinutes(-(i * 7 % 600));
            var claim = await NewClaimAsync(candidate, offer, term, (HousingInterest)(i % 3), submittedAt, claimNumbers, cancellationToken);

            if (outcome == Outcome.Draft)
            {
                claim.Status = ClaimStatus.Draft;
                claim.CurrentStep = DraftStep;
                claim.LastSavedAt = submittedAt.AddHours(-1);
                continue;
            }

            Submit(claim, offer, submittedAt, acknowledgments, consents);
            var channel = channels[offer.InstitutionId];
            var view = await students.GetStudentAsync(candidate.StudentId, cancellationToken)
                ?? throw new InvalidOperationException("A seeded claim's student must exist.");
            var delivery = NewDelivery(claim, channel, DeliveryAction.Claim, view);

            switch (outcome)
            {
                case Outcome.Delivered:
                    Deliver(claim, delivery, submittedAt);
                    break;
                case Outcome.Acknowledged:
                    Deliver(claim, delivery, submittedAt);
                    Acknowledge(claim, delivery, acknowledgers.GetValueOrDefault(offer.InstitutionId), submittedAt.AddDays(1));
                    break;
                case Outcome.Withdrawn:
                    Deliver(claim, delivery, submittedAt);
                    Withdraw(claim, offer, channel, view, submittedAt.AddDays(1));
                    break;
            }
        }

        await save(cancellationToken);
    }

    /// <summary>
    /// One persona's claim for the Reset demo action: the student's Available direct admission offer at the college, submitted
    /// an hour ago with every Published acknowledgment and consent (a guardian consent granted by the guardian when the student
    /// is under 18) and delivered. Returns the claim number, or null when the term or the offer is missing.
    /// </summary>
    public async Task<string?> AddDeliveredClaimAsync(
        string sasid, string institutionCode, bool underEighteen, Func<CancellationToken, Task<int>> save, CancellationToken cancellationToken)
    {
        var term = await _db.Terms.SingleOrDefaultAsync(t => t.Code == OfferSeed.TermCode, cancellationToken);
        var candidate = term is null ? null : await _db.Offers.AsNoTracking()
            .Where(o => o.TermId == term.Id && o.Status == OfferStatus.Available && o.OfferType == OfferType.DirectAdmission
                && o.Student.Sasid == sasid && o.Institution.Code == institutionCode)
            .Select(o => new Candidate(
                o.Id, o.StudentId, o.Student.Sasid, o.Institution.Code, o.Student.PreferredLanguage, o.Student.Email, o.Student.MobilePhone, o.Student.SmsOptIn))
            .FirstOrDefaultAsync(cancellationToken);
        if (term is null || candidate is null)
        {
            return null;
        }

        var channels = await AddChannelsAsync(cancellationToken);
        await save(cancellationToken);

        var acknowledgments = await _db.AcknowledgmentTemplates
            .Where(t => t.Status == PublishStatus.Published)
            .OrderBy(t => t.SortOrder)
            .ToListAsync(cancellationToken);
        var consents = await _db.ConsentTemplates
            .Where(t => t.Status == PublishStatus.Published && (underEighteen || !t.Under18Only))
            .ToListAsync(cancellationToken);
        var offer = await _db.Offers.Include(o => o.Institution).Include(o => o.Program).SingleAsync(o => o.Id == candidate.OfferId, cancellationToken);

        var submittedAt = _now.AddHours(-1);
        var claim = await NewClaimAsync(candidate, offer, term, HousingInterest.OnCampus, submittedAt, new ClaimRepository(_db), cancellationToken);
        claim.RequiresGuardianConsent = underEighteen;
        Submit(claim, offer, submittedAt, acknowledgments, consents);
        var view = await new DeliveryRepository(_db).GetStudentAsync(candidate.StudentId, cancellationToken)
            ?? throw new InvalidOperationException("A persona claim's student must exist.");
        var delivery = NewDelivery(claim, channels[offer.InstitutionId], DeliveryAction.Claim, view);
        Deliver(claim, delivery, submittedAt);
        await save(cancellationToken);
        return claim.ClaimNumber;
    }

    private async Task<Claim> NewClaimAsync(
        Candidate candidate, Offer offer, Term term, HousingInterest housing, DateTime submittedAt, ClaimRepository claimNumbers, CancellationToken cancellationToken)
    {
        var claim = new Claim
        {
            ClaimNumber = await claimNumbers.NextClaimNumberAsync(term, cancellationToken),
            StudentId = candidate.StudentId, OfferId = offer.Id, Offer = offer,
            InstitutionId = offer.InstitutionId, Institution = offer.Institution,
            ProgramId = offer.ProgramId, Program = offer.Program,
            TermId = term.Id, Term = term,
            HousingInterest = housing,
            CommunicationLanguage = candidate.Language,
            ContactEmail = candidate.Email, ContactMobilePhone = candidate.MobilePhone, ContactSmsOptIn = candidate.SmsOptIn,
            LastSavedAt = submittedAt,
        };
        _db.Claims.Add(claim);
        AddEvent(claim, ClaimEventType.ClaimStarted, $"You started a claim for {offer.Institution.ShortName}.", ActorType.Student, submittedAt.AddHours(-1));
        return claim;
    }

    // ---------- channels and people ----------

    /// <summary>The active channel of every participating college, adding an Institution portal channel where there is none.</summary>
    private async Task<Dictionary<Guid, InstitutionChannel>> AddChannelsAsync(CancellationToken cancellationToken)
    {
        var colleges = await _db.Institutions
            .Where(i => i.IsParticipating)
            .Select(i => new { i.Id, Channel = i.Channels.FirstOrDefault(c => c.IsActive) })
            .ToListAsync(cancellationToken);

        var result = new Dictionary<Guid, InstitutionChannel>();
        foreach (var college in colleges)
        {
            if (college.Channel is not null)
            {
                result[college.Id] = college.Channel;
                continue;
            }

            var channel = new InstitutionChannel
            {
                InstitutionId = college.Id,
                ChannelType = ChannelType.Portal,
                PayloadVersion = DeliveryPayload.Version,
                IsActive = true,
            };
            _db.InstitutionChannels.Add(channel);
            result[college.Id] = channel;
        }

        return result;
    }

    /// <summary>Who acknowledges for each college: Dana at Salem State, the college's admissions account elsewhere.</summary>
    private async Task<Dictionary<Guid, string>> AcknowledgersAsync(CancellationToken cancellationToken)
    {
        var dana = DemoPersonas.Find("dana")!.Email;
        var users = await _db.AppUsers.AsNoTracking()
            .Where(u => u.InstitutionId != null && u.IsActive)
            .Select(u => new { InstitutionId = u.InstitutionId!.Value, u.UserName, IsDana = u.Email == dana })
            .ToListAsync(cancellationToken);
        return users
            .GroupBy(u => u.InstitutionId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(u => u.IsDana).ThenBy(u => u.UserName, StringComparer.Ordinal).First().UserName);
    }

    // ---------- the plan ----------

    private enum Outcome { Draft, Delivered, Acknowledged, Withdrawn }

    private sealed record Candidate(
        Guid OfferId, Guid StudentId, string Sasid, string InstitutionCode, string? Language, string? Email, string? MobilePhone, bool SmsOptIn);

    /// <summary>One claimable offer per student, Salem State first, then the other colleges in turn.</summary>
    private async Task<List<(Candidate Candidate, Outcome Outcome)>> PlanAsync(Guid termId, CancellationToken cancellationToken)
    {
        List<string> personas = [StudentSeed.MayaSasid, StudentSeed.JordanSasid, StudentSeed.LinSasid];
        var candidates = await _db.Offers.AsNoTracking()
            .Where(o => o.TermId == termId && o.Status == OfferStatus.Available && o.OfferType == OfferType.DirectAdmission
                && (o.Student.LinkStatus == LinkStatus.LinkedByVerification || o.Student.LinkStatus == LinkStatus.LinkedByDhe)
                && !personas.Contains(o.Student.Sasid)
                && !_db.Claims.Any(c => c.StudentId == o.StudentId))
            .Select(o => new Candidate(
                o.Id, o.StudentId, o.Student.Sasid, o.Institution.Code, o.Student.PreferredLanguage, o.Student.Email, o.Student.MobilePhone, o.Student.SmsOptIn))
            .ToListAsync(cancellationToken);
        candidates = [.. candidates.OrderBy(c => c.InstitutionCode, StringComparer.Ordinal).ThenBy(c => c.Sasid, StringComparer.Ordinal)];

        var used = new HashSet<Guid>();
        var plan = new List<(Candidate, Outcome)>();
        IEnumerable<Candidate> Free(string code) => candidates.Where(c => c.InstitutionCode == code && !used.Contains(c.StudentId));
        void Take(Candidate candidate, Outcome outcome)
        {
            used.Add(candidate.StudentId);
            plan.Add((candidate, outcome));
        }

        var salem = 0;
        foreach (var candidate in Free(SalemStateCode).Take(SalemStateClaims).ToList())
        {
            Take(candidate, salem < SalemStateAcknowledged ? Outcome.Acknowledged : Outcome.Delivered);
            salem++;
        }

        var outcomes = Enumerable.Repeat(Outcome.Delivered, OtherDelivered)
            .Concat(Enumerable.Repeat(Outcome.Acknowledged, OtherAcknowledged))
            .Concat(Enumerable.Repeat(Outcome.Withdrawn, OtherWithdrawn))
            .Concat(Enumerable.Repeat(Outcome.Draft, OtherDrafts))
            .ToList();
        var queues = candidates
            .Where(c => c.InstitutionCode != SalemStateCode)
            .GroupBy(c => c.InstitutionCode)
            .Select(g => new Queue<Candidate>(g))
            .ToList();
        var next = 0;
        while (next < outcomes.Count && queues.Any(q => q.Count > 0))
        {
            foreach (var queue in queues)
            {
                while (queue.Count > 0 && used.Contains(queue.Peek().StudentId))
                {
                    queue.Dequeue();
                }

                if (queue.Count == 0 || next >= outcomes.Count)
                {
                    continue;
                }

                Take(queue.Dequeue(), outcomes[next++]);
            }
        }

        return plan;
    }

    // ---------- claim steps ----------

    private void Submit(Claim claim, Offer offer, DateTime at, List<AcknowledgmentTemplate> acknowledgments, List<ConsentTemplate> consents)
    {
        claim.Status = ClaimStatus.Submitted;
        claim.CurrentStep = SubmittedStep;
        claim.SubmittedAt = at;
        claim.LastSavedAt = at;
        claim.ConfirmedProfileAt = at.AddMinutes(-20);
        claim.ConfirmedContactAt = at.AddMinutes(-15);
        offer.Status = OfferStatus.Claimed;

        foreach (var template in acknowledgments)
        {
            claim.Acknowledgments.Add(new ClaimAcknowledgment
            {
                Claim = claim, AcknowledgmentTemplateId = template.Id, AcknowledgmentTemplate = template, TemplateVersion = template.Version, AcceptedAt = at,
            });
        }

        foreach (var template in consents)
        {
            claim.Consents.Add(new ClaimConsent
            {
                Claim = claim, ConsentTemplateId = template.Id, ConsentTemplate = template, TemplateVersion = template.Version,
                GrantedBy = template.AppliesTo, GrantedAt = at,
            });
        }

        var college = offer.Institution.ShortName;
        AddEvent(claim, ClaimEventType.ClaimSubmitted, $"You claimed your spot at {college}. Claim {claim.ClaimNumber}.", ActorType.Student, at);
        AddEvent(claim, ClaimEventType.DeliveryQueued, $"Your claim was queued to send to {college}.", ActorType.System, at);
    }

    private Delivery NewDelivery(Claim claim, InstitutionChannel channel, DeliveryAction action, DeliveryStudentView student)
    {
        var delivery = new Delivery
        {
            Id = Guid.NewGuid(),
            Claim = claim,
            InstitutionId = claim.InstitutionId,
            Channel = channel,
            Action = action,
            Status = DeliveryStatus.Queued,
            PayloadVersion = DeliveryPayload.Version,
            PayloadJson = DeliveryPayload.Serialize(new DeliveryPayloadModel(
                DeliveryPayload.Version,
                DeliveryPayload.ActionName(action),
                claim.ClaimNumber,
                claim.SubmittedAt,
                claim.Term.Code,
                claim.Institution.Code,
                claim.Program?.Code,
                ClaimPrograms.Chosen(claim).Select(p => p.Code).ToList(),
                DeliveryPayload.Student(student, claim.ContactEmail, claim.ContactMobilePhone),
                claim.HousingInterest,
                claim.CommunicationLanguage,
                claim.Acknowledgments.Select(a => new DeliveryPayloadAcknowledgment(a.AcknowledgmentTemplate.Code, a.TemplateVersion)).ToList(),
                claim.Consents.Select(c => new DeliveryPayloadConsent(c.ConsentTemplate.Code, c.TemplateVersion, c.GrantedBy)).ToList(),
                [],
                [])),
        };
        claim.Deliveries.Add(delivery);
        _db.Deliveries.Add(delivery);
        return delivery;
    }

    /// <summary>The one attempt of a portal send, as the dispatcher records it: right after the save, no HTTP status, no transfer time.</summary>
    private void Deliver(Claim claim, Delivery delivery, DateTime savedAt)
    {
        var at = savedAt.AddSeconds(SendAfterSaveSeconds);
        var attempt = new DeliveryAttempt
        {
            Delivery = delivery,
            AttemptNumber = 1,
            AttemptedAt = at,
            Succeeded = true,
            TriggeredBy = DeliveryDispatcher.SystemTrigger,
        };
        delivery.Attempts.Add(attempt);
        delivery.AttemptCount = 1;
        delivery.LastAttemptAt = at;
        delivery.Status = DeliveryStatus.Delivered;
        _db.DeliveryAttempts.Add(attempt);

        if (delivery.Action == DeliveryAction.Claim)
        {
            claim.Status = ClaimStatus.Delivered;
            AddEvent(claim, ClaimEventType.Delivered, $"Your claim was sent to {claim.Institution.ShortName}.", ActorType.System, at);
        }
    }

    private void Acknowledge(Claim claim, Delivery delivery, string? userName, DateTime at)
    {
        claim.Status = ClaimStatus.Acknowledged;
        claim.LastSavedAt = at;
        delivery.Status = DeliveryStatus.Acknowledged;
        delivery.AcknowledgedAt = at;
        delivery.AcknowledgedByUserName = userName;
        AddEvent(claim, ClaimEventType.Acknowledged, $"{claim.Institution.ShortName} confirmed it has your claim.", ActorType.Institution, at);
    }

    private void Withdraw(Claim claim, Offer offer, InstitutionChannel channel, DeliveryStudentView student, DateTime at)
    {
        claim.Status = ClaimStatus.Withdrawn;
        claim.WithdrawnAt = at;
        claim.WithdrawReasonCode = WithdrawReason;
        claim.WithdrawnBy = claim.StudentId.ToString();
        claim.LastSavedAt = at;
        offer.Status = OfferStatus.Available;
        AddEvent(claim, ClaimEventType.ClaimWithdrawn, $"You withdrew your claim for {offer.Institution.ShortName}.", ActorType.Student, at);

        var withdrawal = NewDelivery(claim, channel, DeliveryAction.Withdraw, student);
        Deliver(claim, withdrawal, at);
    }

    private void AddEvent(Claim claim, ClaimEventType type, string summary, ActorType actor, DateTime at)
    {
        var item = new ClaimEvent
        {
            StudentId = claim.StudentId, Claim = claim, OfferId = claim.OfferId, EventType = type, Summary = summary, ActorType = actor, OccurredAt = at,
        };
        claim.Events.Add(item);
        _db.ClaimEvents.Add(item);
    }
}
