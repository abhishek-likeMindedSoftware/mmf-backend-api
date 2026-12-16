using System.Globalization;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Models.Reports;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.DTOs.Reports;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Reports;

/// <inheritdoc cref="IReportService"/>
public sealed partial class ReportService : IReportService
{
    /// <summary>Every report download writes this audit action, with the report code as the field.</summary>
    public const string ExportedAction = "Report.Exported";

    /// <summary>The audit entity name of a report download (there is no row: the entity id is empty).</summary>
    public const string AuditEntityName = "Report";

    /// <summary>A date range with no <c>from</c> covers this many Eastern dates, ending today (or on <c>to</c>).</summary>
    public const int DefaultDays = 30;

    /// <summary>The longest date range a report accepts.</summary>
    public const int MaxDays = 366;

    private const string DateFormat = "yyyy-MM-dd";
    private const int FilterValueMax = 40;

    private sealed record ReportDefinition(string Code, string Name, string Description, bool ForColleges);

    /// <summary>The six standard reports in the order the Reports page lists them (DHE_CONSOLE_PLAN.md section 8.3 "Reports").</summary>
    private static readonly ReportDefinition[] Definitions =
    [
        new(ReportCodes.Participation, "Participation",
            "Students with an offer by high school district: how many linked their account, started a claim and claimed a spot.", ForColleges: false),
        new(ReportCodes.OffersByInstitution, "Offers by Institution",
            "Each college's offers for the term by status, and the share that were claimed.", ForColleges: true),
        new(ReportCodes.ClaimsActivity, "Claims Activity",
            "Claims submitted and withdrawn on each day of the date range.", ForColleges: true),
        new(ReportCodes.InstitutionActivity, "Institution Activity",
            "Each college's submitted claims: waiting to send, delivered, acknowledged and withdrawn, and failed deliveries.", ForColleges: true),
        new(ReportCodes.OfferFileStatus, "Offer File Status",
            "Every offer file version for the term with its row counts and what publishing changed.", ForColleges: false),
        new(ReportCodes.ExceptionsAging, "Exceptions Aging",
            "Open work queue items by type and age, overdue and high priority, and what was resolved in the last 30 days.", ForColleges: false),
    ];

    private readonly IReportRepository _reports;
    private readonly IOverviewRepository _overview;
    private readonly IReferenceRepository _reference;
    private readonly ISavedReportService _savedReports;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;

    public ReportService(
        IReportRepository reports, IOverviewRepository overview, IReferenceRepository reference, ISavedReportService savedReports,
        IUnitOfWork unitOfWork, ICurrentUser currentUser, IAuditContext auditContext, IClock clock)
    {
        _savedReports = savedReports;
        _reports = reports;
        _overview = overview;
        _reference = reference;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
    }

    public async Task<ServiceResult<ReportListDto>> ListAsync(CancellationToken cancellationToken)
    {
        if (Caller() is not { } caller) return ServiceResult<ReportListDto>.Forbidden();
        var standard = Definitions
            .Where(d => caller.College is null || d.ForColleges)
            .Select(d => new ReportSummaryDto(d.Code, d.Name, d.Description))
            .ToList();
        var saved = await _savedReports.ListAsync(cancellationToken);
        if (!saved.Success || saved.Data is not { } savedReports) return ServiceResult<ReportListDto>.FailedFrom(saved);
        return ServiceResult<ReportListDto>.Ok(new ReportListDto(standard, savedReports));
    }

    public Task<ServiceResult<ReportResultDto>> RunAsync(string code, ReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var format = query.Format?.Trim();
        if (!string.IsNullOrEmpty(format) && !string.Equals(format, ReportFormats.Json, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(FormatProblem<ReportResultDto>());
        }

        return BuildAsync(code, query, cancellationToken);
    }

    public async Task<ServiceResult<GridFile>> ExportAsync(string code, ReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        GridExportFormat format;
        switch (query.Format?.Trim().ToLowerInvariant())
        {
            case ReportFormats.Csv:
                format = GridExportFormat.Csv;
                break;
            case ReportFormats.Xlsx:
                format = GridExportFormat.Xlsx;
                break;
            default:
                return FormatProblem<GridFile>();
        }

        var built = await BuildAsync(code, query, cancellationToken);
        if (!built.Success || built.Data is not { } report) return ServiceResult<GridFile>.FailedFrom(built);

        var rows = report.Rows.Select(row => (IReadOnlyList<object?>)report.Columns.Select(c => row.GetValueOrDefault(c.Key)).ToList()).ToList();
        var content = GridFileWriter.WriteTable(format, report.Name, report.Columns.Select(c => c.Label).ToList(), rows);

        _auditContext.AddAction(
            ExportedAction, AuditEntityName, Guid.Empty, fieldName: report.Code,
            newValue: $"{rows.Count} rows; format={GridFileWriter.Extension(format)}; "
                + string.Join("; ", report.AppliedFilters.Select(f => $"{f.Key}={f.Value}")));
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var fileName = $"{report.Code}-{_clock.EasternToday.ToString(DateFormat, CultureInfo.InvariantCulture)}.{GridFileWriter.Extension(format)}";
        return ServiceResult<GridFile>.Ok(new GridFile(fileName, GridFileWriter.ContentType(format), content));
    }

    // ---------- the pipeline: caller, report, filters, then the report itself ----------

    /// <summary>Who is asking: DHE staff (every college) or a college user (their own college only).</summary>
    private sealed record ReportCaller(Guid? College);

    /// <summary>The filters as parsed. The term is always resolved (the current one by default); the rest are null when not given.</summary>
    private sealed record ReportInput(
        ReportCaller Caller, Guid TermId, string TermCode, DateOnly? From, DateOnly? To, string? InstitutionCode, Guid? InstitutionId,
        InstitutionSegment? Segment, OfferFileStatus? Status)
    {
        public ReportScope Scope => new(Caller.College ?? InstitutionId, Caller.College is null ? Segment : null);
    }

    private ReportCaller? Caller()
    {
        if (ConsoleCaller.IsStaff(_currentUser)) return new ReportCaller(null);
        return ConsoleCaller.InstitutionScope(_currentUser) is { } college && college != Guid.Empty ? new ReportCaller(college) : null;
    }

    private async Task<ServiceResult<ReportResultDto>> BuildAsync(string code, ReportQuery query, CancellationToken cancellationToken)
    {
        if (Caller() is not { } caller) return ServiceResult<ReportResultDto>.Forbidden();

        // A report a college user may not run is "not found" for them, as any record outside their scope is.
        var definition = Definitions.FirstOrDefault(d => string.Equals(d.Code, code?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (definition is null || (caller.College is not null && !definition.ForColleges)) return NotFound();

        var errors = new Dictionary<string, string[]>();
        var input = await ParseAsync(caller, query, errors, cancellationToken);
        if (errors.Count > 0) return ServiceResult<ReportResultDto>.ValidationFailed(errors);
        if (input is null)
        {
            return ServiceResult<ReportResultDto>.NotFound("No term is marked current. A Program Administrator can set one in Reference Data > Terms.");
        }

        var (filters, applied, chart, columns, rows, totals) = definition.Code switch
        {
            ReportCodes.Participation => await ParticipationAsync(input, cancellationToken),
            ReportCodes.OffersByInstitution => await OffersByInstitutionAsync(input, cancellationToken),
            ReportCodes.ClaimsActivity => await ClaimsActivityAsync(input, cancellationToken),
            ReportCodes.InstitutionActivity => await InstitutionActivityAsync(input, cancellationToken),
            ReportCodes.OfferFileStatus => await OfferFileStatusAsync(input, cancellationToken),
            ReportCodes.ExceptionsAging => await ExceptionsAgingAsync(cancellationToken),
            _ => throw new InvalidOperationException($"Report {definition.Code} has no builder."),
        };

        return ServiceResult<ReportResultDto>.Ok(new ReportResultDto(
            definition.Code, definition.Name, _clock.UtcNow, filters, applied, chart, columns, rows, totals));
    }

    /// <summary>
    /// Parses every filter given, adding an error per bad value (keyed by its query name). Null without errors when there is no current term.
    /// A college user's <c>institution</c> and <c>segment</c> are ignored: their scope comes from the token.
    /// </summary>
    private async Task<ReportInput?> ParseAsync(ReportCaller caller, ReportQuery query, Dictionary<string, string[]> errors, CancellationToken cancellationToken)
    {
        var from = ParseDate(query.From, "from", errors);
        var to = ParseDate(query.To, "to", errors);
        if (from is { } first && to is { } last)
        {
            if (first > last) errors["to"] = ["The end date must be on or after the start date."];
            else if (last.DayNumber - first.DayNumber + 1 > MaxDays) errors["from"] = [$"Choose a date range of at most {MaxDays} days."];
        }

        var segment = caller.College is null ? ParseEnum<InstitutionSegment>(query.Segment, "segment", errors) : null;
        var status = ParseEnum<OfferFileStatus>(query.Status, "status", errors);

        string? institutionCode = null;
        Guid? institutionId = null;
        if (caller.College is null && Trimmed(query.Institution) is { } code)
        {
            institutionId = code.Length <= FilterValueMax ? await _reference.FindInstitutionIdAsync(code, cancellationToken) : null;
            if (institutionId is null) errors["institution"] = ["We could not find that college."];
            else institutionCode = code;
        }

        var termCode = Trimmed(query.Term);
        if (termCode is { Length: > FilterValueMax })
        {
            errors["term"] = ["We could not find that term."];
            return null;
        }

        var term = await _overview.FindTermAsync(termCode, cancellationToken);
        if (term is null)
        {
            if (termCode is not null) errors["term"] = ["We could not find that term."];
            return null;
        }

        return new ReportInput(caller, term.Id, term.Code, from, to, institutionCode, institutionId, segment, status);
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateOnly? ParseDate(string? text, string key, Dictionary<string, string[]> errors)
    {
        if (Trimmed(text) is not { } value) return null;
        if (DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
        errors[key] = ["Enter a date as yyyy-mm-dd."];
        return null;
    }

    private static TEnum? ParseEnum<TEnum>(string? text, string key, Dictionary<string, string[]> errors)
        where TEnum : struct, Enum
    {
        if (Trimmed(text) is not { } value) return null;
        if (!value.Any(char.IsAsciiDigit) && Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed)) return parsed;
        errors[key] = [$"'{(value.Length > FilterValueMax ? value[..FilterValueMax] : value)}' is not a valid {key}."];
        return null;
    }

    private static ServiceResult<T> FormatProblem<T>() =>
        ServiceResult<T>.ValidationFailed(new Dictionary<string, string[]> { ["format"] = ["Choose json, csv or xlsx."] });

    private static ServiceResult<ReportResultDto> NotFound() => ServiceResult<ReportResultDto>.NotFound("We could not find that report.");

    // ---------- the filters each report offers ----------

    private async Task<ReportFilterDefDto> TermFilterAsync(CancellationToken cancellationToken) =>
        new("term", "Term", ReportFilterTypes.Select,
            (await _reference.GetTermsAsync(cancellationToken)).Select(t => new LookupItemDto(t.Code, t.Name)).ToList());

    private static ReportFilterDefDto DatesFilter() => new("dates", "Dates", ReportFilterTypes.DateRange, null);

    /// <summary>The college and segment selects, for DHE staff only (a college user is scoped to their college).</summary>
    private async Task<IReadOnlyList<ReportFilterDefDto>> CollegeFiltersAsync(ReportInput input, CancellationToken cancellationToken)
    {
        if (input.Caller.College is not null) return [];
        var colleges = await _reference.GetInstitutionsAsync(null, cancellationToken);
        return
        [
            new("institution", "College", ReportFilterTypes.Select, colleges.Select(c => new LookupItemDto(c.Code, c.ShortName)).ToList()),
            new("segment", "Segment", ReportFilterTypes.Select, EnumOptions<InstitutionSegment>()),
        ];
    }

    private static List<LookupItemDto> EnumOptions<TEnum>()
        where TEnum : struct, Enum =>
        Enum.GetValues<TEnum>().Select(v => new LookupItemDto(v.ToString(), GridLabels.LabelOf(v))).ToList();

    /// <summary>The values a report used, by query key; the term is always there.</summary>
    private static Dictionary<string, string> Applied(ReportInput input, bool term = true, bool dates = false, bool college = false, bool status = false)
    {
        var applied = new Dictionary<string, string>();
        if (term) applied["term"] = input.TermCode;
        if (dates && input.From is { } from) applied["from"] = from.ToString(DateFormat, CultureInfo.InvariantCulture);
        if (dates && input.To is { } to) applied["to"] = to.ToString(DateFormat, CultureInfo.InvariantCulture);
        if (college && input.Caller.College is null && input.InstitutionCode is { } code) applied["institution"] = code;
        if (college && input.Caller.College is null && input.Segment is { } segment) applied["segment"] = segment.ToString();
        if (status && input.Status is { } fileStatus) applied["status"] = fileStatus.ToString();
        return applied;
    }

    /// <summary>The colleges a college report lists: a college user's own, or every active college in the staff filters.</summary>
    private async Task<IReadOnlyList<InstitutionRef>> CollegesAsync(ReportInput input, CancellationToken cancellationToken)
    {
        var colleges = await _reference.GetInstitutionsAsync(input.Caller.College, cancellationToken);
        return colleges
            .Where(c => input.Caller.College is not null
                || ((input.Segment is null || c.Segment == input.Segment) && (input.InstitutionCode is null || c.Code == input.InstitutionCode)))
            .ToList();
    }
}
