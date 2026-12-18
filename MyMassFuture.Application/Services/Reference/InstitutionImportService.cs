using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.Extensions.Logging;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Reference;
using MyMassFuture.Shared.DTOs.Students;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Reference;

/// <summary>
/// <inheritdoc cref="IInstitutionImportService"/> Each row goes through the same checks as the Add and Edit form
/// (<see cref="InstitutionSet"/>), so an import cannot save what the form would refuse. A blank cell keeps the current value.
/// </summary>
public sealed class InstitutionImportService : IInstitutionImportService
{
    public const int MaxRows = 500;

    private const int MaxReasonLength = 200;
    private const string TemplateSheet = "Colleges";
    private const string TemplateFileName = "colleges-import-template.xlsx";

    private static readonly string[] Code = ["CODE"];
    private static readonly string[] Name = ["NAME"];
    private static readonly string[] ShortName = ["SHORTNAME"];
    private static readonly string[] Slug = ["SLUG"];
    private static readonly string[] Segment = ["SEGMENT"];
    private static readonly string[] RegionColumn = ["REGION"];
    private static readonly string[] Address1 = ["ADDRESSLINE1", "ADDRESS"];
    private static readonly string[] Address2 = ["ADDRESSLINE2"];
    private static readonly string[] City = ["CITY"];
    private static readonly string[] State = ["STATE"];
    private static readonly string[] PostalCode = ["POSTALCODE", "ZIP", "ZIPCODE"];
    private static readonly string[] Latitude = ["LATITUDE"];
    private static readonly string[] Longitude = ["LONGITUDE"];
    private static readonly string[] Housing = ["HOUSINGAVAILABLE", "HOUSING"];
    private static readonly string[] Participating = ["ISPARTICIPATING", "PARTICIPATING"];
    private static readonly string[] Active = ["ISACTIVE", "ACTIVE"];
    private static readonly string[] Website = ["WEBSITEURL", "WEBSITE"];
    private static readonly string[] AdmissionsEmail = ["ADMISSIONSEMAIL"];
    private static readonly string[] AdmissionsPhone = ["ADMISSIONSPHONE"];
    private static readonly string[] Enrollment = ["UNDERGRADUATEENROLLMENT", "ENROLLMENT"];
    private static readonly string[] Overview = ["OVERVIEW"];
    private static readonly string[] Highlights = ["HIGHLIGHTS"];

    private static readonly string[] TemplateHeaders =
    [
        "Code", "Name", "Short name", "Slug", "Segment", "Region", "Address line 1", "Address line 2", "City", "State", "Postal code",
        "Latitude", "Longitude", "Housing available", "Is participating", "Is active", "Website URL", "Admissions email", "Admissions phone",
        "Undergraduate enrollment", "Overview", "Highlights",
    ];

    private readonly InstitutionSet _set = new();
    private readonly IReferenceDataRepository _data;
    private readonly IGridQueryExecutor _query;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly ILogger<InstitutionImportService> _logger;

    public InstitutionImportService(
        IReferenceDataRepository data, IGridQueryExecutor query, IUnitOfWork unitOfWork, ICurrentUser currentUser, IAuditContext auditContext,
        ILogger<InstitutionImportService> logger)
    {
        _data = data;
        _query = query;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _logger = logger;
    }

    public ServiceResult<GridFile> GetTemplate() =>
        ConsoleCaller.IsAdministrator(_currentUser)
            ? ServiceResult<GridFile>.Ok(new GridFile(
                TemplateFileName, GridFileWriter.XlsxContentType, GridFileWriter.WriteTable(GridExportFormat.Xlsx, TemplateSheet, TemplateHeaders, [])))
            : ServiceResult<GridFile>.Forbidden();

    public async Task<ServiceResult<SpreadsheetImportResultDto>> ImportAsync(
        string fileName, long length, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(content);
        if (!ConsoleCaller.IsAdministrator(_currentUser)) return ServiceResult<SpreadsheetImportResultDto>.Forbidden();
        if (ImportFile.Problem(fileName, length) is { } fileProblem) return FileProblem(fileProblem);

        SheetTable table;
        try
        {
            table = SheetTable.Read(fileName, content);
        }
        catch (FormatException ex)
        {
            return FileProblem(ex.Message);
        }

        if (!table.Has(Code)) return FileProblem("The first row needs a Code column.");
        if (table.Rows.Count == 0) return FileProblem("The file has no rows under the column headings.");
        if (table.Rows.Count > MaxRows) return FileProblem($"Import at most {MaxRows} rows at a time.");

        // The colleges are a small set: one read gives every current value for the rows that update one.
        var existing = (await _query.ToListAsync(_set.Rows(_data), cancellationToken)).ToDictionary(i => i.Code, StringComparer.OrdinalIgnoreCase);
        var context = new ReferenceSaveContext(_data, _query, ct => _unitOfWork.SaveChangesAsync(ct));

        var skipped = new List<SkippedItemDto>();
        var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenSlugs = new HashSet<string>(StringComparer.Ordinal);
        var created = 0;
        var updated = 0;

        foreach (var row in table.Rows)
        {
            void Skip(string reason) => skipped.Add(new SkippedItemDto($"Row {row.Number}", reason));

            var code = row.Get(Code);
            if (code.Length == 0) { Skip("Enter the code."); continue; }
            if (!seenCodes.Add(code)) { Skip("This code is in the file more than once."); continue; }

            var isNew = !existing.TryGetValue(code, out var current);
            var (item, problem) = Build(row, current);
            if (item is null) { Skip(problem!); continue; }

            if (isNew && !seenSlugs.Add(item.Slug)) { Skip("Another row in the file uses the same web address name."); continue; }

            var saved = await _set.SaveAsync(current?.Id, item, context, cancellationToken);
            if (!saved.Success) { Skip(MessageOf(saved)); continue; }

            if (isNew) created++;
            else updated++;
        }

        if (created + updated > 0)
        {
            var reason = $"Imported colleges from {Path.GetFileName(fileName)}";
            _auditContext.Reason = reason.Length > MaxReasonLength ? reason[..MaxReasonLength] : reason;
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        _logger.LogInformation("Colleges imported: {Created} created, {Updated} updated, {Skipped} rows skipped.", created, updated, skipped.Count);
        return ServiceResult<SpreadsheetImportResultDto>.Ok(new SpreadsheetImportResultDto(created, updated, skipped));
    }

    /// <summary>The college as the row describes it: the current values with every filled cell on top. Null with the problem when a cell is wrong.</summary>
    private static (InstitutionDto? Item, string? Problem) Build(SheetRow row, InstitutionDto? current)
    {
        var item = current is null ? new InstitutionDto { Code = row.Get(Code), IsActive = true } : Copy(current);

        if (row.Get(Name) is { Length: > 0 } name) item.Name = name;
        if (row.Get(ShortName) is { Length: > 0 } shortName) item.ShortName = shortName;
        if (row.Get(Slug) is { Length: > 0 } slug) item.Slug = slug;
        if (row.Get(Address1) is { Length: > 0 } address1) item.AddressLine1 = address1;
        if (row.Get(Address2) is { Length: > 0 } address2) item.AddressLine2 = address2;
        if (row.Get(City) is { Length: > 0 } city) item.City = city;
        if (row.Get(State) is { Length: > 0 } state) item.State = state.ToUpperInvariant();
        if (row.Get(PostalCode) is { Length: > 0 } postal) item.PostalCode = postal.Length < 5 && postal.All(char.IsAsciiDigit) ? postal.PadLeft(5, '0') : postal;
        if (row.Get(Website) is { Length: > 0 } website) item.WebsiteUrl = website;
        if (row.Get(AdmissionsEmail) is { Length: > 0 } email) item.AdmissionsEmail = email;
        if (row.Get(AdmissionsPhone) is { Length: > 0 } phone) item.AdmissionsPhone = phone;
        if (row.Get(Overview) is { Length: > 0 } overview) item.Overview = overview;
        if (row.Get(Highlights) is { Length: > 0 } highlights) item.Highlights = highlights;

        if (row.Get(Segment) is { Length: > 0 } segment)
        {
            if (!SheetValues.TryEnum<InstitutionSegment>(segment, out var parsed)) return (null, $"The segment must be one of: {Names<InstitutionSegment>()}.");
            item.Segment = parsed;
        }
        else if (current is null)
        {
            return (null, $"Choose a segment: {Names<InstitutionSegment>()}.");
        }

        if (row.Get(RegionColumn) is { Length: > 0 } region)
        {
            if (!SheetValues.TryEnum<Region>(region, out var parsed)) return (null, $"The region must be one of: {Names<Region>()}.");
            item.Region = parsed;
        }
        else if (current is null)
        {
            return (null, $"Choose a region: {Names<Region>()}.");
        }

        if (!TryCoordinate(row.Get(Latitude), item.Latitude, current is null, "latitude", out var latitude, out var problem)) return (null, problem);
        if (!TryCoordinate(row.Get(Longitude), item.Longitude, current is null, "longitude", out var longitude, out problem)) return (null, problem);
        item.Latitude = latitude;
        item.Longitude = longitude;

        foreach (var (columns, label, apply) in new (string[], string, Action<bool>)[]
                 {
                     (Housing, "Housing available", v => item.HousingAvailable = v),
                     (Participating, "Is participating", v => item.IsParticipating = v),
                     (Active, "Is active", v => item.IsActive = v),
                 })
        {
            if (row.Get(columns) is not { Length: > 0 } text) continue;
            if (!SheetValues.TryBool(text, out var flag)) return (null, $"{label} must be Yes or No.");
            apply(flag);
        }

        if (row.Get(Enrollment) is { Length: > 0 } enrollment)
        {
            if (!int.TryParse(enrollment, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)) return (null, "Undergraduate enrollment must be a whole number.");
            item.UndergraduateEnrollment = count;
        }

        // A new college's web address name comes from its short name unless the file gives one.
        if (current is null && item.Slug.Length == 0) item.Slug = SheetValues.Slug(item.ShortName.Length > 0 ? item.ShortName : item.Name);

        var errors = new List<ValidationResult>();
        return Validator.TryValidateObject(item, new ValidationContext(item), errors, validateAllProperties: true)
            ? (item, null)
            : (null, errors[0].ErrorMessage ?? "A value is not valid.");
    }

    private static bool TryCoordinate(string text, decimal current, bool isNew, string label, out decimal value, out string problem)
    {
        value = current;
        problem = string.Empty;
        if (text.Length == 0)
        {
            problem = $"Enter the {label}.";
            return !isNew;
        }

        if (decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return true;
        problem = $"The {label} must be a number such as 42.3868.";
        return false;
    }

    private static string Names<T>()
        where T : struct, Enum =>
        string.Join(", ", Enum.GetNames<T>());

    private static string MessageOf(ServiceResult failure) =>
        failure.Errors?.Values.SelectMany(messages => messages).FirstOrDefault() ?? failure.Message;

    private static InstitutionDto Copy(InstitutionDto source) => new()
    {
        Id = source.Id,
        Code = source.Code,
        Name = source.Name,
        ShortName = source.ShortName,
        Slug = source.Slug,
        Segment = source.Segment,
        Region = source.Region,
        AddressLine1 = source.AddressLine1,
        AddressLine2 = source.AddressLine2,
        City = source.City,
        State = source.State,
        PostalCode = source.PostalCode,
        Latitude = source.Latitude,
        Longitude = source.Longitude,
        HousingAvailable = source.HousingAvailable,
        AllowMultiplePrograms = source.AllowMultiplePrograms,
        IsParticipating = source.IsParticipating,
        IsActive = source.IsActive,
        WebsiteUrl = source.WebsiteUrl,
        AdmissionsEmail = source.AdmissionsEmail,
        AdmissionsPhone = source.AdmissionsPhone,
        Overview = source.Overview,
        Highlights = source.Highlights,
        UndergraduateEnrollment = source.UndergraduateEnrollment,
    };

    private static ServiceResult<SpreadsheetImportResultDto> FileProblem(string message) =>
        ServiceResult<SpreadsheetImportResultDto>.ValidationFailed(new Dictionary<string, string[]> { ["file"] = [message] }, message);
}
