using System.Text.Json;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Claims;
using MyMassFuture.Application.Models.Profiles;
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
    private readonly IClock _clock;

    public ConsoleClaimService(
        IClaimRepository claims, IProfileRepository profiles, IReferenceRepository reference, IGridService grid, IUnitOfWork unitOfWork, ICurrentUser currentUser, IClock clock)
    {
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

        var now = _clock.UtcNow;
        var college = claim.Institution.ShortName;
        claim.Status = ClaimStatus.Acknowledged;
        claim.LastSavedAt = now;
        var received = new ClaimEvent
        {
            StudentId = claim.StudentId, ClaimId = claim.Id, OfferId = claim.OfferId, EventType = ClaimEventType.Acknowledged,
            Summary = $"{college} confirmed it has your claim.", ActorType = ActorType.Institution, OccurredAt = now,
        };
        _claims.AddEvent(received);
        claim.Events.Add(received);
        _claims.AddNotification(new Notification
        {
            StudentId = claim.StudentId, Type = NotificationType.Claim, Channel = NotificationChannel.InApp,
            Title = $"{college} has your claim", Body = $"{college} confirmed it received claim {claim.ClaimNumber}.",
            LinkUrl = $"/portal/claim/{claim.ClaimNumber}/confirmation", Status = NotificationStatus.Sent, SentAt = now,
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);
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
                student.HighSchool.Name, student.GraduationYear),
            claim.Institution.ShortName, claim.InstitutionId, claim.Term.Name,
            claim.Program?.Name, claim.ProgramUndecided, claim.HousingInterest, claim.AccommodationFlag, claim.LlcInterest,
            claim.TypedName, claim.ContactEmail, claim.ContactMobilePhone, claim.ContactSmsOptIn, claim.RequiresGuardianConsent,
            claim.SubmittedAt, acknowledged?.OccurredAt, claim.WithdrawnAt, claim.WithdrawReasonCode,
            CanAcknowledge: college && claim.Status is ClaimStatus.Submitted or ClaimStatus.Delivered,
            await CollegeAnswersAsync(claim, college, cancellationToken),
            claim.Acknowledgments.OrderBy(a => a.AcceptedAt)
                .Select(a => new ConsoleClaimAcknowledgmentDto(Merge(a.AcknowledgmentTemplate.Text, claim), a.TemplateVersion, a.AcceptedAt)).ToList(),
            events.Select(e => new ConsoleClaimEventDto(e.EventType, Describe(e, claim), e.ActorType, e.OccurredAt)).ToList());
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
            ClaimEventType.Acknowledged => $"{college} confirmed it has the claim.",
            ClaimEventType.ClaimWithdrawn => "The student withdrew the claim.",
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
