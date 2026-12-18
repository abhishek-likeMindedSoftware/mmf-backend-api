using Microsoft.Extensions.Logging;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Deliveries;
using MyMassFuture.Application.Models.Profiles;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Application.Services.Profiles;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Deliveries;

/// <inheritdoc cref="IDeliveryDispatcher"/>
public sealed class DeliveryDispatcher : IDeliveryDispatcher
{
    /// <summary><c>TriggeredBy</c> of a send that follows a submit or withdraw (the worker's value, MASTER_PLAN.md section 9).</summary>
    public const string SystemTrigger = "system";

    /// <summary>The explicit audit entry of a staff resend.</summary>
    public const string ResentAction = "Delivery.Resent";

    /// <summary>The error and last-error columns hold 1,000 characters; <c>TriggeredBy</c> 100.</summary>
    public const int ErrorMaxLength = 1000;
    private const int TriggeredByMaxLength = 100;
    private const string RefusedError = "The college did not accept the record.";

    /// <summary>When the next attempt is due after each failure: 1, 5, 15, then 60 minutes (03-business-rules.md section 6).</summary>
    private static readonly TimeSpan[] Backoff = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(60)];

    /// <summary>A <see cref="ChannelType.Portal"/> send: nothing travels, the record is already in the college's console.</summary>
    private static readonly DeliverySendResult InPortal = new(Succeeded: true, HttpStatus: null, Error: null, DurationMs: 0);

    private readonly IDeliveryRepository _deliveries;
    private readonly IClaimRepository _claims;
    private readonly IProfileRepository _profiles;
    private readonly IReferenceRepository _reference;
    private readonly IWorkItemRepository _workItems;
    private readonly WorkItemFactory _workItemFactory;
    private readonly IInstitutionDeliverySender _sender;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _audit;
    private readonly IClock _clock;
    private readonly ILogger<DeliveryDispatcher> _logger;

    public DeliveryDispatcher(
        IDeliveryRepository deliveries,
        IClaimRepository claims,
        IProfileRepository profiles,
        IReferenceRepository reference,
        IWorkItemRepository workItems,
        WorkItemFactory workItemFactory,
        IInstitutionDeliverySender sender,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext audit,
        IClock clock,
        ILogger<DeliveryDispatcher> logger)
    {
        _deliveries = deliveries;
        _claims = claims;
        _profiles = profiles;
        _reference = reference;
        _workItems = workItems;
        _workItemFactory = workItemFactory;
        _sender = sender;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _audit = audit;
        _clock = clock;
        _logger = logger;
    }

    public async Task<Delivery?> QueueAsync(Claim claim, DeliveryAction action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(claim);
        var channel = await _deliveries.FindActiveChannelAsync(claim.InstitutionId, cancellationToken);
        if (channel is null)
        {
            _logger.LogWarning(
                "Claim {ClaimNumber} ({Action}) was not queued: {InstitutionCode} has no active delivery channel.",
                claim.ClaimNumber, action, claim.Institution.Code);
            await _workItemFactory.AddAsync(
                WorkItemType.DeliveryFailure, Priority.High,
                WorkItemFactory.NoChannelSummary(claim.ClaimNumber, claim.Institution.ShortName, action == DeliveryAction.Withdraw),
                claim.StudentId, relatedEntityName: null, relatedEntityId: null, cancellationToken);
            return null;
        }

        var delivery = new Delivery
        {
            ClaimId = claim.Id,
            InstitutionId = claim.InstitutionId,
            ChannelId = channel.Id,
            Action = action,
            Status = DeliveryStatus.Queued,
            PayloadVersion = DeliveryPayload.Version,
            PayloadJson = await PayloadAsync(claim, action, cancellationToken),
        };
        claim.Deliveries.Add(delivery);
        _deliveries.Add(delivery);
        return delivery;
    }

    public async Task<bool> SendAsync(Guid deliveryId, string? resendReason, CancellationToken cancellationToken)
    {
        var delivery = await _deliveries.FindAsync(deliveryId, cancellationToken)
            ?? throw new InvalidOperationException($"Delivery {deliveryId} must be saved before it is sent.");
        var attemptNumber = delivery.AttemptCount + 1;
        var result = delivery.Channel.ChannelType == ChannelType.Portal
            ? InPortal
            : await _sender.SendAsync(
                new DeliverySendRequest(
                    delivery.Id, attemptNumber, delivery.Institution.Code, delivery.Channel.ChannelType, delivery.Channel.EndpointUrl,
                    delivery.Channel.SecretName, delivery.PayloadVersion, delivery.PayloadJson),
                cancellationToken);

        var maxAttempts = (await _claims.GetSettingsAsync(cancellationToken)).DeliveryMaxAttempts;
        var now = _clock.UtcNow;
        var resend = resendReason is not null;
        _deliveries.AddAttempt(new DeliveryAttempt
        {
            DeliveryId = delivery.Id,
            AttemptNumber = attemptNumber,
            AttemptedAt = now,
            Succeeded = result.Succeeded,
            HttpStatus = result.HttpStatus,
            Error = result.Succeeded ? null : Shorten(result.Error ?? RefusedError, ErrorMaxLength),
            DurationMs = result.DurationMs,
            TriggeredBy = resend ? Shorten(_currentUser.ActorId, TriggeredByMaxLength) : SystemTrigger,
            ResendReason = resendReason?.Trim(),
        });
        delivery.AttemptCount = attemptNumber;
        delivery.LastAttemptAt = now;

        if (result.Succeeded)
        {
            Succeeded(delivery, now);
            _logger.LogInformation(
                "Delivery {DeliveryId} of claim {ClaimNumber} reached {InstitutionCode} on attempt {AttemptNumber}.",
                delivery.Id, delivery.Claim.ClaimNumber, delivery.Institution.Code, attemptNumber);
        }
        else
        {
            await FailedAsync(delivery, result, attemptNumber, maxAttempts, now, cancellationToken);
            _logger.LogWarning(
                "Delivery {DeliveryId} of claim {ClaimNumber} to {InstitutionCode} failed on attempt {AttemptNumber} (HTTP {HttpStatus}): {Error}",
                delivery.Id, delivery.Claim.ClaimNumber, delivery.Institution.Code, attemptNumber, result.HttpStatus, result.Error);
        }

        if (resend)
        {
            _audit.Reason = resendReason!.Trim();
            _audit.AddAction(ResentAction, nameof(Delivery), delivery.Id);
        }

        // One save: the attempt, the delivery, the claim, its event and any work item together.
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return result.Succeeded;
    }

    private void Succeeded(Delivery delivery, DateTime now)
    {
        delivery.LastError = null;
        delivery.NextAttemptAt = null;
        if (delivery.Status != DeliveryStatus.Acknowledged)
        {
            delivery.Status = DeliveryStatus.Delivered;
        }

        var claim = delivery.Claim;
        if (delivery.Action != DeliveryAction.Claim || claim.Status != ClaimStatus.Submitted)
        {
            return;
        }

        claim.Status = ClaimStatus.Delivered;
        var delivered = new ClaimEvent
        {
            StudentId = claim.StudentId, ClaimId = claim.Id, OfferId = claim.OfferId, EventType = ClaimEventType.Delivered,
            Summary = $"Your claim was sent to {claim.Institution.ShortName}.", ActorType = ActorType.System, OccurredAt = now,
        };
        _claims.AddEvent(delivered);
        claim.Events.Add(delivered);
    }

    private async Task FailedAsync(Delivery delivery, DeliverySendResult result, int attemptNumber, int maxAttempts, DateTime now, CancellationToken cancellationToken)
    {
        delivery.LastError = Shorten(result.Error ?? RefusedError, ErrorMaxLength);

        // A record the college already has stays Delivered (or Acknowledged) when a resend fails.
        if (delivery.Status is DeliveryStatus.Queued or DeliveryStatus.Sent or DeliveryStatus.Failed)
        {
            delivery.Status = DeliveryStatus.Failed;
        }

        var last = attemptNumber >= maxAttempts;
        delivery.NextAttemptAt = !last && delivery.Status == DeliveryStatus.Failed
            ? now + Backoff[Math.Min(attemptNumber, Backoff.Length) - 1]
            : null;

        if (last && delivery.Status == DeliveryStatus.Failed
            && !await _workItems.HasOpenItemAsync(WorkItemType.DeliveryFailure, WorkItemFactory.DeliveryEntity, [delivery.Id], cancellationToken))
        {
            await _workItemFactory.AddAsync(
                WorkItemType.DeliveryFailure, Priority.High,
                WorkItemFactory.DeliveryFailedSummary(delivery.Claim.ClaimNumber, delivery.Institution.ShortName, attemptNumber, delivery.LastError),
                delivery.Claim.StudentId, WorkItemFactory.DeliveryEntity, delivery.Id, cancellationToken);
        }
    }

    private async Task<string> PayloadAsync(Claim claim, DeliveryAction action, CancellationToken cancellationToken)
    {
        var student = await _deliveries.GetStudentAsync(claim.StudentId, cancellationToken)
            ?? throw new InvalidOperationException("The student of a claim must exist.");
        var (profileAnswers, claimAnswers) = await AnswersAsync(claim, cancellationToken);
        return DeliveryPayload.Serialize(new DeliveryPayloadModel(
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
            claim.Acknowledgments.OrderBy(a => a.AcknowledgmentTemplate.SortOrder)
                .Select(a => new DeliveryPayloadAcknowledgment(a.AcknowledgmentTemplate.Code, a.TemplateVersion)).ToList(),
            claim.Consents.OrderBy(c => c.GrantedAt)
                .Select(c => new DeliveryPayloadConsent(c.ConsentTemplate.Code, c.TemplateVersion, c.GrantedBy)).ToList(),
            profileAnswers,
            claimAnswers));
    }

    /// <summary>The student profile answers (the template for the claim's term) and the answers to the college's questions (the frozen form version).</summary>
    private async Task<(IReadOnlyList<DeliveryPayloadAnswer> Profile, IReadOnlyList<DeliveryPayloadAnswer> Claim)> AnswersAsync(
        Claim claim, CancellationToken cancellationToken)
    {
        var data = await _profiles.GetStudentFormDataAsync(claim.StudentId, cancellationToken);
        if (data is null)
        {
            return ([], []);
        }

        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        var categories = await _reference.GetChoiceCategoriesAsync(cancellationToken);
        var options = new ProfileFormOptions(HideDheOnly: true, IncludeHidden: false);
        var today = _clock.EasternToday;

        IReadOnlyList<DeliveryPayloadAnswer> profile = index.ResolveProfile(ProfileAudience.Student, claim.TermId) is { } template
            ? DeliveryPayload.Answers(ProfileFormBuilder.Compose(index, template, data, categories, ProfileFormBuilder.English, today, options, overlay: null))
            : [];

        IReadOnlyList<DeliveryPayloadAnswer> college = [];
        if (claim.ClaimFormTemplateId is { } formId && index.Template(formId) is { } form)
        {
            var answers = new StudentFormData
            {
                Student = data.Student, HighSchoolName = data.HighSchoolName, Entries = [],
                Answers = await _claims.GetAnswersAsync(claim.Id, cancellationToken),
            };
            college = DeliveryPayload.Answers(ProfileFormBuilder.Compose(index, form, answers, categories, ProfileFormBuilder.English, today, options, overlay: null));
        }

        return (profile, college);
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..max];
}
