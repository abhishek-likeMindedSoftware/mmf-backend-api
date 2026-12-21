using System.Text.Json;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Offers;
using MyMassFuture.Shared.DTOs.Public;
using MyMassFuture.Shared.Enums;
using Program = MyMassFuture.Core.Entities.Program;

namespace MyMassFuture.Application.Services.Offers;

/// <inheritdoc cref="IOfferService"/>
public sealed class OfferService : IOfferService
{
    private const int MaxNoteLength = 1000;
    private const int MaxCompare = 3;
    private const int WorkWeeksPerYear = 30;
    private const string PlannerDisclaimerKey = "planner_disclaimer";

    private readonly IOfferRepository _repository;
    private readonly IPublicService _content;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IClock _clock;

    public OfferService(IOfferRepository repository, IPublicService content, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock)
    {
        _repository = repository;
        _content = content;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    // ---------- offers ----------

    public async Task<ServiceResult<OfferListDto>> ListAsync(OfferListQuery query, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<OfferListDto>.Forbidden();
        var term = await _repository.GetCurrentTermAsync(cancellationToken);
        if (term is null) return ServiceResult<OfferListDto>.NotFound("The term is not set up yet.");

        var offers = (await _repository.GetStudentOffersAsync(studentId, cancellationToken)).ToList();
        var actions = await _repository.GetActionsAsync(studentId, cancellationToken);

        if (Enum.TryParse<OfferType>(query.Type, true, out var type)) offers = offers.Where(o => o.OfferType == type).ToList();
        if (Enum.TryParse<InstitutionSegment>(query.Segment, true, out var segment)) offers = offers.Where(o => o.Institution.Segment == segment).ToList();
        if (query.Housing == true) offers = offers.Where(o => o.Institution.HousingAvailable).ToList();

        offers = (query.Sort ?? "forYou").ToLowerInvariant() switch
        {
            "cost" => offers.OrderBy(NetCost).ToList(),
            "name" => offers.OrderBy(o => o.Institution.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => await SortForYouAsync(offers, studentId, cancellationToken),
        };

        var items = offers.Select(o => Card(o, IsSaved(actions, o))).ToList();
        return ServiceResult<OfferListDto>.Ok(new OfferListDto(ToDto(term), items));
    }

    public async Task<ServiceResult<OfferDetailDto>> GetAsync(string slug, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<OfferDetailDto>.Forbidden();
        var offer = await FindOfferAsync(studentId, slug, cancellationToken);
        if (offer is null) return OfferNotFound<OfferDetailDto>();

        // A staff preview or impersonation is not the student looking: no "viewed" record or Activity line.
        if (!_currentUser.IsPreview && !_currentUser.IsImpersonating) await RecordViewAsync(studentId, offer, cancellationToken);
        return ServiceResult<OfferDetailDto>.Ok(await DetailAsync(studentId, offer, cancellationToken));
    }

    public async Task<ServiceResult<SavedOfferResponse>> SetSavedAsync(string slug, bool isSaved, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<SavedOfferResponse>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<SavedOfferResponse>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var offer = await FindOfferAsync(studentId, slug, cancellationToken);
        if (offer is null) return OfferNotFound<SavedOfferResponse>();

        var action = await GetOrAddActionAsync(studentId, offer.Id, cancellationToken);
        var changed = action.IsSaved != isSaved;
        action.IsSaved = isSaved;
        if (changed && isSaved) AddEvent(studentId, offer.Id, ClaimEventType.OfferSaved, $"You saved the {offer.Institution.ShortName} offer.");
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<SavedOfferResponse>.Ok(new SavedOfferResponse(isSaved));
    }

    public async Task<ServiceResult<NoteResponse>> SetNoteAsync(string slug, string? note, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<NoteResponse>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<NoteResponse>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        if ((note ?? string.Empty).Length > MaxNoteLength)
        {
            return ServiceResult<NoteResponse>.ValidationFailed(Error("note", "Notes can be up to 1,000 characters."), "Notes can be up to 1,000 characters.");
        }

        var offer = await FindOfferAsync(studentId, slug, cancellationToken);
        if (offer is null) return OfferNotFound<NoteResponse>();

        var clean = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        var action = await GetOrAddActionAsync(studentId, offer.Id, cancellationToken);
        action.PrivateNote = clean;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<NoteResponse>.Ok(new NoteResponse(clean));
    }

    public async Task<ServiceResult<AskQuestionResponse>> AskAsync(string slug, AskQuestionRequest request, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<AskQuestionResponse>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<AskQuestionResponse>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var body = request.Body?.Trim() ?? string.Empty;
        var subject = request.Subject?.Trim() ?? string.Empty;
        if (body.Length is < 10 or > 1000 || subject.Length == 0)
        {
            return ServiceResult<AskQuestionResponse>.ValidationFailed(Error("body", "Write your question in 10 to 1,000 characters."), "Write your question in 10 to 1,000 characters.");
        }

        var offer = await FindOfferAsync(studentId, slug, cancellationToken);
        if (offer is null) return OfferNotFound<AskQuestionResponse>();

        var now = _clock.UtcNow;
        var thread = new MessageThread
        {
            StudentId = studentId,
            InstitutionId = offer.InstitutionId,
            OfferId = offer.Id,
            Subject = $"{subject}: {offer.Institution.ShortName}",
            Category = ThreadCategory.Question,
            Status = ThreadStatus.Open,
            LastMessageAt = now,
            Messages =
            [
                new Message { SenderType = ActorType.Student, SenderUserName = _currentUser.UserName, Body = body, SentAt = now, ReadByStudentAt = now },
            ],
        };
        _repository.AddThread(thread);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<AskQuestionResponse>.Ok(new AskQuestionResponse(thread.Id));
    }

    public async Task<ServiceResult<CompareDto>> CompareAsync(string? slugs, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<CompareDto>.Forbidden();
        var wanted = (slugs ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Take(MaxCompare).ToList();
        var offers = await _repository.GetStudentOffersAsync(studentId, cancellationToken);

        var columns = new List<OfferDetailDto>();
        foreach (var slug in wanted)
        {
            var offer = offers.FirstOrDefault(o => o.Institution.Slug == slug);
            if (offer is null) return OfferNotFound<CompareDto>();
            columns.Add(await DetailAsync(studentId, offer, cancellationToken));
        }

        var lowest = columns.Count == 0 ? 0 : columns.Min(c => c.Costs.EstimatedNetCost);
        return ServiceResult<CompareDto>.Ok(new CompareDto(columns, columns.Where(c => c.Costs.EstimatedNetCost == lowest).Select(c => c.Slug).ToList()));
    }

    // ---------- explore ----------

    public async Task<ServiceResult<IReadOnlyList<InstitutionMapItemDto>>> ListInstitutionsAsync(InstitutionListQuery query, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<IReadOnlyList<InstitutionMapItemDto>>.Forbidden();
        var institutions = await _repository.GetInstitutionsAsync(cancellationToken);
        var offerSlugs = (await _repository.GetStudentOffersAsync(studentId, cancellationToken)).Select(o => o.Institution.Slug).ToHashSet();

        IEnumerable<Institution> list = institutions;
        if (Enum.TryParse<InstitutionSegment>(query.Segment, true, out var segment)) list = list.Where(i => i.Segment == segment);
        if (Enum.TryParse<Region>(query.Region, true, out var region)) list = list.Where(i => i.Region == region);
        if (query.Housing == true) list = list.Where(i => i.HousingAvailable);
        if (!string.IsNullOrWhiteSpace(query.InterestArea))
        {
            list = list.Where(i => i.Programs.Any(p => string.Equals(p.InterestArea.Code, query.InterestArea, StringComparison.OrdinalIgnoreCase)));
        }

        var q = query.Q?.Trim();
        if (!string.IsNullOrEmpty(q))
        {
            list = list.Where(i => Contains(i.Name, q) || Contains(i.City, q) || Contains(i.ShortName, q));
        }

        var items = list.Select(i => MapItem(i, offerSlugs)).ToList();
        return ServiceResult<IReadOnlyList<InstitutionMapItemDto>>.Ok(items);
    }

    public async Task<ServiceResult<InstitutionProfileDto>> GetInstitutionAsync(string slug, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<InstitutionProfileDto>.Forbidden();
        var institution = (await _repository.GetInstitutionsAsync(cancellationToken)).FirstOrDefault(i => i.Slug == slug);
        if (institution is null) return ServiceResult<InstitutionProfileDto>.NotFound();

        var offerSlugs = (await _repository.GetStudentOffersAsync(studentId, cancellationToken)).Select(o => o.Institution.Slug).ToHashSet();
        var map = MapItem(institution, offerSlugs);
        var programs = institution.Programs.OrderBy(p => p.Name).Select(ToProgramDto).ToList();
        return ServiceResult<InstitutionProfileDto>.Ok(new InstitutionProfileDto(
            map.Slug, map.Name, map.ShortName, map.Segment, map.Region, map.City, map.HousingAvailable, map.ImageUrl,
            map.Latitude, map.Longitude, map.HasOffer, map.OfferSlug,
            institution.Overview, ParseHighlights(institution.Highlights), programs,
            institution.WebsiteUrl, institution.AdmissionsEmail, institution.AdmissionsPhone, institution.UndergraduateEnrollment));
    }

    // ---------- planner ----------

    public async Task<ServiceResult<PlanDto>> GetPlanAsync(string slug, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<PlanDto>.Forbidden();
        var offer = await FindOfferAsync(studentId, slug, cancellationToken);
        if (offer is null) return OfferNotFound<PlanDto>();
        var plan = await _repository.FindPlanAsync(studentId, offer.Id, cancellationToken);
        return await BuildPlanAsync(studentId, offer, plan, cancellationToken);
    }

    public async Task<ServiceResult<PlanDto>> SavePlanAsync(string slug, PlanInputsDto inputs, CancellationToken cancellationToken)
    {
        if (StudentId() is not { } studentId) return ServiceResult<PlanDto>.Forbidden();
        if (_currentUser.IsPreview) return ServiceResult<PlanDto>.Forbidden("Preview is read only.", ErrorCodes.PreviewReadOnly);
        var offer = await FindOfferAsync(studentId, slug, cancellationToken);
        if (offer is null) return OfferNotFound<PlanDto>();

        var errors = ValidatePlan(inputs);
        if (errors is not null) return ServiceResult<PlanDto>.ValidationFailed(errors, errors.Values.First()[0]);

        var plan = await _repository.FindPlanAsync(studentId, offer.Id, cancellationToken);
        if (plan is null)
        {
            plan = new AffordabilityPlan { StudentId = studentId, OfferId = offer.Id };
            _repository.AddPlan(plan);
        }

        plan.ScholarshipsOutside = inputs.ScholarshipsOutside;
        plan.FamilyContributionPerYear = inputs.FamilyContributionPerYear;
        plan.SavingsPerYear = inputs.SavingsPerYear;
        plan.WorkHoursPerWeek = inputs.WorkHoursPerWeek;
        plan.HourlyWage = inputs.HourlyWage;
        plan.OtherResources = inputs.OtherResources;
        plan.LastSavedAt = _clock.UtcNow;
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await BuildPlanAsync(studentId, offer, plan, cancellationToken);
    }

    // ---------- rules ----------

    /// <summary>First match wins (PORT-FROM-MOCK 1.1); the rule lives in <see cref="ClaimRules"/> so the claim itself uses the same one.</summary>
    private ClaimabilityDto ClaimabilityFor(Offer offer, Term term, IReadOnlyCollection<Claim> activeClaims, int? maxActiveClaims, bool claimAgainBlocked) =>
        ClaimRules.Claimability(offer, term, activeClaims, maxActiveClaims, _clock.UtcNow, claimAgainBlocked);

    /// <summary>"Sorted for you": the student's priorities in order. Sorting never hides an offer.</summary>
    private async Task<List<Offer>> SortForYouAsync(List<Offer> offers, Guid studentId, CancellationToken cancellationToken)
    {
        var preference = await _repository.GetPreferenceAsync(studentId, cancellationToken);
        var student = await _repository.GetStudentAsync(studentId, cancellationToken);
        var areas = preference?.InterestAreas.Select(a => a.Id).ToHashSet() ?? [];
        var priorities = new[] { preference?.Priority1Code, preference?.Priority2Code, preference?.Priority3Code }.Where(p => p is not null).ToList();

        int Key(string code, Offer o) => code switch
        {
            "Cost" => NetCost(o),
            "Housing" => o.Institution.HousingAvailable ? 0 : 1,
            "ProgramFit" => o.Program is not null && areas.Contains(o.Program.InterestAreaId) ? 0 : 1,
            "DistanceFromHome" => student is not null && string.Equals(o.Institution.City, student.City, StringComparison.OrdinalIgnoreCase) ? 0 : 1,
            "Size" => o.Institution.UndergraduateEnrollment ?? int.MaxValue,
            "Transfer" => o.Institution.Segment == InstitutionSegment.CommunityCollege ? 0 : 1,
            _ => 0,
        };

        IOrderedEnumerable<Offer>? ordered = null;
        foreach (var code in priorities)
        {
            ordered = ordered is null ? offers.OrderBy(o => Key(code!, o)) : ordered.ThenBy(o => Key(code!, o));
        }

        ordered = ordered is null ? offers.OrderBy(NetCost) : ordered.ThenBy(NetCost);
        return ordered.ToList();
    }

    private static Dictionary<string, string[]>? ValidatePlan(PlanInputsDto i)
    {
        var money = new[] { i.ScholarshipsOutside, i.FamilyContributionPerYear, i.SavingsPerYear, i.OtherResources };
        if (money.Any(v => v is < 0 or > 100000)) return Error("amount", "Amounts must be whole dollars from 0 to 100,000.");
        if (i.WorkHoursPerWeek is < 0 or > 40) return Error("workHoursPerWeek", "Work hours must be from 0 to 40.");
        if (i.HourlyWage is < 0 or > 100) return Error("hourlyWage", "Hourly wage must be from 0 to 100 dollars.");
        return null;
    }

    // ---------- helpers ----------

    private Guid? StudentId() => _currentUser.StudentId;

    private static ServiceResult<T> OfferNotFound<T>() => ServiceResult<T>.NotFound("We could not find that offer.", ErrorCodes.OfferNotFound);

    private static Dictionary<string, string[]> Error(string field, string message) => new() { [field] = [message] };

    private static bool Contains(string value, string text) => value.Contains(text, StringComparison.OrdinalIgnoreCase);

    private static int NetCost(Offer o) => o.Cost?.EstimatedNetCost ?? 0;

    private static bool IsSaved(IReadOnlyDictionary<Guid, OfferStudentAction> actions, Offer o) => actions.TryGetValue(o.Id, out var a) && a.IsSaved;

    private async Task<Offer?> FindOfferAsync(Guid studentId, string slug, CancellationToken cancellationToken) =>
        (await _repository.GetStudentOffersAsync(studentId, cancellationToken)).FirstOrDefault(o => o.Institution.Slug == slug);

    private async Task<OfferStudentAction> GetOrAddActionAsync(Guid studentId, Guid offerId, CancellationToken cancellationToken)
    {
        var action = await _repository.FindActionAsync(studentId, offerId, cancellationToken);
        if (action is not null) return action;
        action = new OfferStudentAction { StudentId = studentId, OfferId = offerId };
        _repository.AddAction(action);
        return action;
    }

    private void AddEvent(Guid studentId, Guid offerId, ClaimEventType type, string summary) =>
        _repository.AddEvent(new ClaimEvent
        {
            StudentId = studentId, OfferId = offerId, EventType = type, Summary = summary, ActorType = ActorType.Student, OccurredAt = _clock.UtcNow,
        });

    /// <summary>One "offer viewed" event per offer per day.</summary>
    private async Task RecordViewAsync(Guid studentId, Offer offer, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var action = await GetOrAddActionAsync(studentId, offer.Id, cancellationToken);
        action.FirstViewedAt ??= now;
        action.LastViewedAt = now;
        if (!await _repository.HasViewEventSinceAsync(studentId, offer.Id, now.Date, cancellationToken))
        {
            AddEvent(studentId, offer.Id, ClaimEventType.OfferViewed, $"You viewed the {offer.Institution.ShortName} offer.");
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<OfferDetailDto> DetailAsync(Guid studentId, Offer offer, CancellationToken cancellationToken)
    {
        var term = await _repository.GetCurrentTermAsync(cancellationToken) ?? offer.Term;
        var claims = await _repository.GetActiveClaimsAsync(studentId, cancellationToken);
        var maxActiveClaims = await _repository.GetMaxActiveClaimsAsync(cancellationToken);
        var (allowAgain, hasOpen, withdrew) = await _repository.GetClaimAgainFactsAsync(studentId, term.Id, cancellationToken);
        var actions = await _repository.GetActionsAsync(studentId, cancellationToken);
        actions.TryGetValue(offer.Id, out var action);
        var card = Card(offer, action?.IsSaved ?? false);
        var claimability = ClaimabilityFor(offer, term, claims, maxActiveClaims, ClaimRules.ClaimAgainBlocked(allowAgain, hasOpen, withdrew));
        return new OfferDetailDto(
            card.Slug, card.Institution, card.ProgramName, card.OfferType, card.Status, card.EstimatedNetCost, card.IsSaved, card.IsSampleFigure,
            ToDto(term), CostOf(offer), AidOf(offer), offer.AdditionalStepNote, claimability, action?.PrivateNote, offer.Program?.Credential);
    }

    private async Task<ServiceResult<PlanDto>> BuildPlanAsync(Guid studentId, Offer offer, AffordabilityPlan? plan, CancellationToken cancellationToken)
    {
        var student = await _repository.GetStudentAsync(studentId, cancellationToken);
        var disclaimer = await _content.GetContentAsync(PlannerDisclaimerKey, student?.PreferredLanguage, cancellationToken);
        if (!disclaimer.Success || disclaimer.Data is null) return ServiceResult<PlanDto>.NotFound("The planner text is not set up yet.");

        var inputs = plan is null
            ? new PlanInputsDto(0, 0, 0, 0, 0, 0)
            : new PlanInputsDto(plan.ScholarshipsOutside, plan.FamilyContributionPerYear, plan.SavingsPerYear, plan.WorkHoursPerWeek, plan.HourlyWage, plan.OtherResources);
        var workEarnings = inputs.WorkHoursPerWeek * inputs.HourlyWage * WorkWeeksPerYear;
        var covered = inputs.ScholarshipsOutside + inputs.FamilyContributionPerYear + inputs.SavingsPerYear + workEarnings + inputs.OtherResources;
        var gapPerYear = Math.Max(0, NetCost(offer) - covered);
        var years = offer.Program?.Credential switch
        {
            Credential.Certificate => 1,
            Credential.Associate => 2,
            Credential.Bachelor => 4,
            _ => offer.Institution.Segment == InstitutionSegment.CommunityCollege ? 2 : 4,
        };
        var computed = new PlanComputedDto(workEarnings, covered, gapPerYear, (int)Math.Round(gapPerYear / 10.0, MidpointRounding.AwayFromZero), years, gapPerYear * years);

        var actions = await _repository.GetActionsAsync(studentId, cancellationToken);
        return ServiceResult<PlanDto>.Ok(new PlanDto(Card(offer, IsSaved(actions, offer)), CostOf(offer), AidOf(offer), inputs, computed, disclaimer.Data, plan?.LastSavedAt));
    }

    // ---------- mapping ----------

    internal static TermDto ToDto(Term t) => new(t.Code, t.Name, t.StartDate, t.ClaimWindowOpensAt, t.ClaimDeadlineAt, t.ChangeSelectionDeadlineAt);

    internal static InstitutionSummaryDto Summary(Institution i) => new(i.Slug, i.Name, i.ShortName, i.Segment, i.Region, i.City, i.HousingAvailable, i.ImageUrl);

    internal static OfferCardDto Card(Offer o, bool isSaved) =>
        new(o.Institution.Slug, Summary(o.Institution), o.Program?.Name, o.OfferType, o.Status, NetCost(o), isSaved, o.Cost?.IsSampleFigure ?? true);

    internal static OfferCostDto CostOf(Offer o)
    {
        var c = o.Cost;
        return c is null
            ? new OfferCostDto(0, 0, null, null, 0, 0, 0, 0, 0, 0, true)
            : new OfferCostDto(c.Tuition, c.MandatoryFees, c.Housing, c.Meals, c.BooksAndSupplies, c.Transportation, c.Personal, c.TotalCost, c.TotalGrants, c.EstimatedNetCost, c.IsSampleFigure);
    }

    internal static List<AidItemDto> AidOf(Offer o) =>
        o.AidItems.OrderByDescending(a => a.Amount).Select(a => new AidItemDto(a.AidType, a.Name, a.Amount, a.IsGrant, a.IsEstimate)).ToList();

    private static InstitutionMapItemDto MapItem(Institution i, HashSet<string> offerSlugs)
    {
        var has = offerSlugs.Contains(i.Slug);
        return new InstitutionMapItemDto(i.Slug, i.Name, i.ShortName, i.Segment, i.Region, i.City, i.HousingAvailable, i.ImageUrl, i.Latitude, i.Longitude, has, has ? i.Slug : null);
    }

    internal static ProgramDto ToProgramDto(Program p) => new(p.Code, p.Name, p.Credential, p.InterestArea.Code, p.DirectAdmissionEligible);

    /// <summary>Highlights are stored as a JSON array of short lines.</summary>
    private static IReadOnlyList<string> ParseHighlights(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(stored) ?? [];
        }
        catch (JsonException)
        {
            return stored.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
    }
}
