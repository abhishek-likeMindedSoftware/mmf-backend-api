using System.Text.Json;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Claims;
using MyMassFuture.Application.Models.Profiles;
using MyMassFuture.Application.Services.Deliveries;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.Profiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Claims;

/// <inheritdoc cref="IConsoleClaimService"/>
public sealed class ConsoleClaimService : IConsoleClaimService
{
    public const string GridName = "claims";
    public const string AuditWithdraw = "Staff.WithdrawClaim";

    /// <summary>The portal page the withdrawal notice opens.</summary>
    public const string PortalActivityRoute = "/portal/activity";

    private const string ReasonMessage = "Enter a reason of at least 10 characters.";

    /// <summary>
    /// The Claims grid. <c>q</c> searches the claim number, the student's name and SASID and the college. Newest submissions first.
    /// </summary>
    public static readonly GridDefinition<ClaimGridSource, ClaimListRowDto> Grid =
        new GridDefinition<ClaimGridSource, ClaimListRowDto>(GridName, c => c.Id, ToRow)
            .Field("claimNumber", "Claim number", c => c.ClaimNumber)
            .Field("studentLastName", "Last name", c => c.StudentLastName)
            .Field("studentFirstName", "First name", c => c.StudentFirstName)
            .Field("sasidLast4", "SASID (last 4)", c => c.SasidLast4)
            .Field("highSchool", "High school", c => c.HighSchool)
            .Field("institution", "College", c => c.Institution)
            .Field("program", "Program", c => c.Program)
            .Field("housing", "Housing", c => c.Housing)
            .Field("status", "Status", c => c.Status)
            .Field("submittedAt", "Submitted", c => c.SubmittedAt)
            .Search(c => c.ClaimNumber, c => c.StudentFirstName, c => c.StudentLastName, c => c.Sasid, c => c.Institution)
            .SortBy("submittedAt", descending: true)
            .SortBy("claimNumber");

    private readonly IClaimRepository _claims;
    private readonly IProfileRepository _profiles;
    private readonly IReferenceRepository _reference;
    private readonly IGridService _grid;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IDeliveryDispatcher _deliveries;
    private readonly IClock _clock;

    public ConsoleClaimService(
        IClaimRepository claims, IProfileRepository profiles, IReferenceRepository reference, IGridService grid, IUnitOfWork unitOfWork,
        ICurrentUser currentUser, IAuditContext auditContext, IDeliveryDispatcher deliveries, IClock clock)
    {
        _auditContext = auditContext;
        _deliveries = deliveries;
        _claims = claims;
        _profiles = profiles;
        _reference = reference;
        _grid = grid;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _clock = clock;
    }

    public Task<ServiceResult<GridResult<ClaimListRowDto>>> GetPageAsync(GridQuery query, CancellationToken cancellationToken) =>
        Allowed()
            ? _grid.PageAsync(Grid, Rows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridResult<ClaimListRowDto>>.Forbidden());

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(GridValuesQuery query, CancellationToken cancellationToken) =>
        Allowed()
            ? _grid.ValuesAsync(Grid, Rows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.Forbidden());

    public Task<ServiceResult<GridFile>> ExportAsync(GridExportQuery query, CancellationToken cancellationToken) =>
        Allowed()
            ? _grid.ExportAsync(Grid, Rows(), query, cancellationToken)
            : Task.FromResult(ServiceResult<GridFile>.Forbidden());

    public async Task<ServiceResult<ConsoleClaimDetailDto>> GetAsync(string claimNumber, CancellationToken cancellationToken)
    {
        if (!Allowed()) return ServiceResult<ConsoleClaimDetailDto>.Forbidden();
        var claim = await FindAsync(claimNumber, cancellationToken);
        return claim is null ? NotFound() : ServiceResult<ConsoleClaimDetailDto>.Ok(await ToDetailAsync(claim, cancellationToken));
    }

    public async Task<ServiceResult<ConsoleClaimDetailDto>> AcknowledgeAsync(string claimNumber, CancellationToken cancellationToken)
    {
        // Only the claim's own college confirms receipt; DHE staff read.
        if (ConsoleCaller.InstitutionScope(_currentUser) is null) return ServiceResult<ConsoleClaimDetailDto>.Forbidden();
        var claim = await FindAsync(claimNumber, cancellationToken);
        if (claim is null) return NotFound();
        if (claim.Status is not (ClaimStatus.Submitted or ClaimStatus.Delivered))
        {
            var message = claim.Status == ClaimStatus.Acknowledged ? "You already confirmed this claim." : "This claim was withdrawn, so there is nothing to confirm.";
            return ServiceResult<ConsoleClaimDetailDto>.Conflict(ErrorCodes.ClaimNotAcknowledgeable, message);
        }

        // The same change as acknowledging on the Deliveries page: the delivered record is acknowledged with the claim.
        var delivered = claim.Deliveries
            .Where(d => d.Action == DeliveryAction.Claim && d.Status == DeliveryStatus.Delivered)
            .OrderByDescending(d => d.CreatedAt)
            .FirstOrDefault();
        CollegeAcknowledgement.Apply(claim, delivered, _claims, _currentUser.UserName ?? _currentUser.ActorId, _clock.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return ServiceResult<ConsoleClaimDetailDto>.Ok(await ToDetailAsync(claim, cancellationToken));
    }

    public async Task<ServiceResult<ConsoleClaimDetailDto>> WithdrawAsync(string claimNumber, WithdrawOnBehalfRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // Program Administrator only (03-business-rules.md section 4.4); a college user never reaches a claim this way.
        if (!ConsoleCaller.IsStaff(_currentUser)) return NotFound();
        if (!ConsoleCaller.IsAdministrator(_currentUser)) return ServiceResult<ConsoleClaimDetailDto>.Forbidden();
        var claim = await FindAsync(claimNumber, cancellationToken);
        if (claim is null) return NotFound();

        var reasonCode = request.ReasonCode?.Trim() ?? string.Empty;
        if (!await IsWithdrawReasonAsync(reasonCode, cancellationToken))
        {
            const string message = "Choose a withdraw reason.";
            return ServiceResult<ConsoleClaimDetailDto>.ValidationFailed(
                new Dictionary<string, string[]> { ["reasonCode"] = [message] }, message);
        }

        if (!ReasonRules.IsValid(request.Reason)) return ServiceResult<ConsoleClaimDetailDto>.Invalid(ErrorCodes.ReasonRequired, ReasonMessage);
        var now = _clock.UtcNow;
        if (ClaimWithdrawal.Refusal(claim, now) is { } refused) return ServiceResult<ConsoleClaimDetailDto>.FailedFrom(refused);

        var college = claim.Institution.ShortName;
        Delivery? queued = null;
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            ClaimWithdrawal.Apply(claim, reasonCode, _currentUser.ActorId, now);
            // The stored summaries speak to the student, as the portal's Activity shows them.
            _claims.AddEvent(new ClaimEvent
            {
                StudentId = claim.StudentId, Claim = claim, OfferId = claim.OfferId, EventType = ClaimEventType.ClaimWithdrawn,
                Summary = $"DHE withdrew your claim for {college}.", ActorType = ActorType.Staff, OccurredAt = now,
            });
            _claims.AddNotification(new Notification
            {
                StudentId = claim.StudentId, Type = NotificationType.Claim, Channel = NotificationChannel.InApp,
                Title = $"Claim {claim.ClaimNumber} withdrawn", Body = $"DHE withdrew your claim for {college}. {college} will be told.",
                LinkUrl = PortalActivityRoute, Status = NotificationStatus.Sent, SentAt = now,
            });
            _auditContext.Reason = request.Reason.Trim();
            _auditContext.AddAction(AuditWithdraw, nameof(Claim), claim.Id, nameof(Claim.WithdrawReasonCode), null, reasonCode);
            // The college is told with a withdrawal record (03-business-rules.md section 4.4), sent once it is saved.
            queued = await _deliveries.QueueAsync(claim, DeliveryAction.Withdraw, ct);
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        // No background worker yet (MASTER_PLAN.md D8): the record is sent as soon as the withdrawal is saved.
        if (queued is not null) await _deliveries.SendAsync(queued.Id, resendReason: null, cancellationToken);
        return ServiceResult<ConsoleClaimDetailDto>.Ok(await ToDetailAsync(claim, cancellationToken));
    }

    // ---------- scope ----------

    /// <summary>A DHE staff role or a college user; anyone else is turned away (the controller's policy says the same).</summary>
    private bool Allowed() => ConsoleCaller.IsStaff(_currentUser) || ConsoleCaller.InstitutionScope(_currentUser) is not null;

    private IQueryable<ClaimGridSource> Rows()
    {
        var rows = _claims.GridRows();
        return ConsoleCaller.InstitutionScope(_currentUser) is { } college ? rows.Where(r => r.InstitutionId == college) : rows;
    }

    /// <summary>A college user finds only its own claims: another college's claim number is "not found", never "forbidden".</summary>
    private async Task<Claim?> FindAsync(string claimNumber, CancellationToken cancellationToken)
    {
        var claim = await _claims.FindForConsoleAsync(claimNumber?.Trim() ?? string.Empty, cancellationToken);
        return claim is not null && ConsoleCaller.InstitutionScope(_currentUser) is { } college && claim.InstitutionId != college ? null : claim;
    }

    /// <summary>An active value of the WithdrawReason lookup.</summary>
    private async Task<bool> IsWithdrawReasonAsync(string code, CancellationToken cancellationToken) =>
        code.Length is > 0 and <= ClaimWithdrawal.ReasonCodeMax
        && (await _reference.GetChoiceCategoriesAsync(cancellationToken))
            .Any(c => c.Code == LookupCategories.WithdrawReason && c.Choices.Any(v => string.Equals(v.Code, code, StringComparison.Ordinal)));

    private static ServiceResult<ConsoleClaimDetailDto> NotFound() => ServiceResult<ConsoleClaimDetailDto>.NotFound("We could not find that claim.");

    // ---------- shaping ----------

    private static ClaimListRowDto ToRow(ClaimGridSource c) => new()
    {
        Id = c.Id,
        ClaimNumber = c.ClaimNumber,
        StudentId = c.StudentId,
        StudentName = $"{c.StudentLastName}, {c.StudentFirstName}",
        SasidLast4 = c.SasidLast4,
        HighSchool = c.HighSchool,
        Institution = c.Institution,
        Program = c.Program ?? (c.ProgramUndecided ? "Undecided" : string.Empty),
        Housing = c.Housing,
        Status = c.Status,
        SubmittedAt = c.SubmittedAt,
    };

    private async Task<ConsoleClaimDetailDto> ToDetailAsync(Claim claim, CancellationToken cancellationToken)
    {
        var student = claim.Student;
        var college = ConsoleCaller.InstitutionScope(_currentUser) is not null;
        var sasid = student.Sasid;
        var events = claim.Events.OrderBy(e => e.OccurredAt).ThenBy(e => e.CreatedAt).ToList();
        var acknowledged = events.LastOrDefault(e => e.EventType == ClaimEventType.Acknowledged);

        return new ConsoleClaimDetailDto(
            claim.ClaimNumber, claim.Status,
            new ConsoleClaimStudentDto(
                college ? null : student.Id, student.FirstName, student.LastName, student.PreferredName,
                sasid.Length > 4 ? sasid[^4..] : sasid, claim.ContactEmail ?? student.Email, claim.ContactMobilePhone ?? student.MobilePhone,
                student.HighSchool.Name, student.GraduationYear, student.Id),
            claim.Institution.ShortName, claim.InstitutionId, claim.Term.Name,
            claim.Program?.Name, claim.ProgramUndecided, claim.HousingInterest, claim.AccommodationFlag, claim.LlcInterest,
            claim.TypedName, claim.ContactEmail, claim.ContactMobilePhone, claim.ContactSmsOptIn, claim.RequiresGuardianConsent,
            claim.SubmittedAt, acknowledged?.OccurredAt, claim.WithdrawnAt, claim.WithdrawReasonCode,
            CanAcknowledge: college && claim.Status is ClaimStatus.Submitted or ClaimStatus.Delivered,
            await CollegeAnswersAsync(claim, college, cancellationToken),
            await ProfileAnswersAsync(claim, college, cancellationToken),
            claim.Acknowledgments.OrderBy(a => a.AcceptedAt)
                .Select(a => new ConsoleClaimAcknowledgmentDto(Merge(a.AcknowledgmentTemplate.Text, claim), a.TemplateVersion, a.AcceptedAt)).ToList(),
            events.Select(e => new ConsoleClaimEventDto(e.EventType, Describe(e, claim), e.ActorType, e.OccurredAt)).ToList(),
            claim.Deliveries.OrderBy(d => d.CreatedAt)
                .Select(d => new ConsoleClaimDeliveryDto(d.Id, d.Action, d.Status, d.AttemptCount, d.LastAttemptAt, d.CreatedAt)).ToList());
    }

    /// <summary>The agreement wording as the student saw it: the college and term filled in.</summary>
    private static string Merge(string text, Claim claim) =>
        text.Replace("{{institution}}", claim.Institution.ShortName, StringComparison.Ordinal).Replace("{{term}}", claim.Term.Name, StringComparison.Ordinal);

    /// <summary>The timeline as staff and colleges read it: the stored summaries speak to the student ("You claimed..."), so the known ones are restated.</summary>
    private static string Describe(ClaimEvent e, Claim claim)
    {
        var college = claim.Institution.ShortName;
        return e.EventType switch
        {
            ClaimEventType.ClaimStarted => "The student started the claim.",
            ClaimEventType.ClaimSubmitted => $"The student claimed their spot at {college}.",
            ClaimEventType.DeliveryQueued => $"The claim was queued to send to {college}.",
            ClaimEventType.Delivered => $"The claim was delivered to {college}.",
            ClaimEventType.Acknowledged => $"{college} confirmed it has the claim.",
            ClaimEventType.ClaimWithdrawn => e.ActorType == ActorType.Staff ? "DHE withdrew the claim for the student." : "The student withdrew the claim.",
            ClaimEventType.SelectionChanged => "The student changed their selection to another college.",
            _ => e.Summary,
        };
    }

    /// <summary>The answers to the college's own questions, read through the form version the claim was frozen with.</summary>
    private async Task<IReadOnlyList<ConsoleClaimAnswerDto>> CollegeAnswersAsync(Claim claim, bool college, CancellationToken cancellationToken)
    {
        if (claim.ClaimFormTemplateId is not { } templateId) return [];
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        if (index.Template(templateId) is not { } template) return [];
        var profile = await _profiles.GetStudentFormDataAsync(claim.StudentId, cancellationToken);
        if (profile is null) return [];

        var data = new StudentFormData
        {
            Student = profile.Student, HighSchoolName = profile.HighSchoolName, Entries = [],
            Answers = await _claims.GetAnswersAsync(claim.Id, cancellationToken),
        };
        var form = ProfileFormBuilder.Build(
            index, template, data, await _reference.GetChoiceCategoriesAsync(cancellationToken), ProfileFormBuilder.English, _clock.EasternToday,
            new ProfileFormOptions(HideDheOnly: college, IncludeHidden: false));

        return AnswersOf(form);
    }

    /// <summary>
    /// The student's own profile answers, read through the profile template for the claim's term. A college user sees only the
    /// questions marked for delivery to colleges (the same ones the claim record carries); DHE staff see every answered question.
    /// </summary>
    private async Task<IReadOnlyList<ConsoleClaimAnswerDto>> ProfileAnswersAsync(Claim claim, bool college, CancellationToken cancellationToken)
    {
        var index = new ProfileCatalogIndex(await _profiles.LoadCatalogAsync(forUpdate: false, cancellationToken));
        if (index.ResolveProfile(ProfileAudience.Student, claim.TermId) is not { } template) return [];
        var profile = await _profiles.GetStudentFormDataAsync(claim.StudentId, cancellationToken);
        if (profile is null) return [];

        var form = ProfileFormBuilder.Build(
            index, template, profile, await _reference.GetChoiceCategoriesAsync(cancellationToken), ProfileFormBuilder.English, _clock.EasternToday,
            new ProfileFormOptions(HideDheOnly: college, IncludeHidden: false));
        return AnswersOf(form);
    }

    private static List<ConsoleClaimAnswerDto> AnswersOf(ProfileFormDto form)
    {
        var answers = new List<ConsoleClaimAnswerDto>();
        foreach (var section in form.Sections.SelectMany(s => s.SubSections.Prepend(s)))
        {
            foreach (var question in section.Questions.Where(IsAnswer))
            {
                var text = question.DisplayValue ?? Text(question.Value);
                if (!string.IsNullOrWhiteSpace(text)) answers.Add(new ConsoleClaimAnswerDto(section.Title, question.Label, text));
            }
        }

        return answers;
    }

    private static bool IsAnswer(ProfileQuestionDto question) =>
        question.FieldType is not (ProfileFieldType.Content or ProfileFieldType.Display or ProfileFieldType.Calculation or ProfileFieldType.Hidden);

    private static string? Text(object? value) => value switch
    {
        null => null,
        string s => s,
        bool b => b ? "Yes" : "No",
        _ => JsonSerializer.Serialize(value),
    };
}
