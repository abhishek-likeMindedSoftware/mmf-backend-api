using System.Globalization;
using System.Text.Json;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.OfferFiles;

/// <summary>A student the offer file can name, by SASID.</summary>
public sealed record OfferFileStudent(Guid Id, string Name);

/// <summary>An active, participating college.</summary>
public sealed record OfferFileInstitution(Guid Id, string Code, string ShortName);

/// <summary>An active program of a participating college.</summary>
public sealed record OfferFileProgram(Guid Id, string Code, string Name, bool DirectAdmissionEligible);

/// <summary>What the rows are checked against: the DESE students, the participating colleges and their programs, and the file's term.</summary>
public sealed class OfferFileLookups
{
    private readonly IReadOnlyDictionary<string, OfferFileStudent> _students;
    private readonly IReadOnlyDictionary<string, OfferFileInstitution> _institutions;
    private readonly IReadOnlyDictionary<(Guid InstitutionId, string Code), OfferFileProgram> _programs;

    public OfferFileLookups(
        string termCode,
        IReadOnlyDictionary<string, OfferFileStudent> studentsBySasid,
        IEnumerable<OfferFileInstitution> institutions,
        IEnumerable<(Guid InstitutionId, OfferFileProgram Program)> programs)
    {
        TermCode = termCode;
        _students = studentsBySasid;
        _institutions = institutions.ToDictionary(i => i.Code, StringComparer.OrdinalIgnoreCase);
        _programs = programs.ToDictionary(p => (p.InstitutionId, p.Program.Code.ToUpperInvariant()), p => p.Program);
    }

    public string TermCode { get; }

    public OfferFileStudent? Student(string sasid) => _students.GetValueOrDefault(sasid);

    public OfferFileInstitution? Institution(string code) => _institutions.GetValueOrDefault(code);

    public OfferFileProgram? Program(Guid institutionId, string code) => _programs.GetValueOrDefault((institutionId, code.ToUpperInvariant()));
}

/// <summary>One row after its checks: the problems found, and the values an offer is built from when there are none.</summary>
public sealed class CheckedOfferRow
{
    public List<string> Errors { get; } = [];
    public string Sasid { get; init; } = string.Empty;
    public string InstitutionCode { get; init; } = string.Empty;
    public OfferFileStudent? Student { get; set; }
    public OfferFileInstitution? Institution { get; set; }
    public OfferFileProgram? Program { get; set; }
    public OfferType? OfferType { get; set; }
    public string? AdditionalStepNote { get; set; }
    public int Tuition { get; set; }
    public int MandatoryFees { get; set; }
    public int? Housing { get; set; }
    public int? Meals { get; set; }
    public int BooksAndSupplies { get; set; }
    public int Transportation { get; set; }
    public int Personal { get; set; }
    public int Pell { get; set; }
    public int MassGrantPlus { get; set; }
    public int InstitutionalGrant { get; set; }
    public string? OtherGrantName { get; set; }
    public int OtherGrantAmount { get; set; }

    public bool IsValid => Errors.Count == 0;

    /// <summary>The student and college the row is about, when both are known (even if the row has other errors).</summary>
    public (Guid StudentId, Guid InstitutionId)? Key => Student is not null && Institution is not null ? (Student.Id, Institution.Id) : null;

    /// <summary>The duplicate check key: the SASID and college code as written, when both are given.</summary>
    public string? DuplicateKey => Sasid.Length > 0 && InstitutionCode.Length > 0 ? $"{Sasid}|{InstitutionCode.ToUpperInvariant()}" : null;
}

/// <summary>
/// The row checks of 03-business-rules.md section 5 step 2, and how their results are written to <see cref="OfferFileRecord"/>.
/// Pure: the caller loads the lookups and saves. The console service and the demo seed both validate through here.
/// </summary>
public static class OfferFileValidator
{
    public const string StudentNotFound = "Student not found in DESE enrollment";
    public const string UnknownInstitution = "Unknown or non-participating institution";
    public const string TuitionMissing = "Tuition is missing";
    public const string NoteMissing = "Additional step required needs a note";
    public const int SasidLength = 10;
    public const int MaxNoteLength = 500;
    public const int MaxGrantNameLength = 100;

    // The record's column lengths (OfferFileRecordConfiguration): longer values are cut when stored, never rejected by SQL.
    private const int MaxStoredSasid = 10;
    private const int MaxStoredInstitutionCode = 20;
    private const int MaxStoredProgramCode = 30;
    private const int MaxStoredOfferType = 30;
    private const int MaxStoredErrors = 1000;
    private const string ErrorSeparator = "\n";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly Dictionary<string, string> Labels = new(StringComparer.Ordinal)
    {
        [OfferFileLayout.Sasid] = "SASID",
        [OfferFileLayout.InstitutionCode] = "Institution code",
        [OfferFileLayout.ProgramCode] = "Program code",
        [OfferFileLayout.TermCode] = "Term code",
        [OfferFileLayout.OfferType] = "Offer type",
        [OfferFileLayout.AdditionalStepNote] = "Additional step note",
        [OfferFileLayout.Tuition] = "Tuition",
        [OfferFileLayout.MandatoryFees] = "Mandatory fees",
        [OfferFileLayout.Housing] = "Housing",
        [OfferFileLayout.Meals] = "Meals",
        [OfferFileLayout.BooksSupplies] = "Books and supplies",
        [OfferFileLayout.Transportation] = "Transportation",
        [OfferFileLayout.Personal] = "Personal",
        [OfferFileLayout.Pell] = "Pell",
        [OfferFileLayout.MassGrantPlus] = "MASSGrant Plus",
        [OfferFileLayout.InstitutionalGrant] = "Institutional grant",
        [OfferFileLayout.OtherGrantName] = "Other grant name",
        [OfferFileLayout.OtherGrantAmount] = "Other grant amount",
    };

    /// <summary>
    /// Checks one row (already <see cref="OfferFileLayout.Normalize"/>d). Duplicates are checked across the file, not here.
    /// <paramref name="requiredColumns"/> are the columns the offer file source's field mappings mark required, on top of the
    /// layout's own (<see cref="OfferFileField.AlwaysRequired"/>).
    /// </summary>
    public static CheckedOfferRow Check(IReadOnlyDictionary<string, string> raw, OfferFileLookups lookups, IReadOnlySet<string>? requiredColumns = null)
    {
        ArgumentNullException.ThrowIfNull(raw);
        ArgumentNullException.ThrowIfNull(lookups);
        string Value(string column) => raw.TryGetValue(column, out var value) ? value : string.Empty;

        var row = new CheckedOfferRow { Sasid = Value(OfferFileLayout.Sasid), InstitutionCode = Value(OfferFileLayout.InstitutionCode) };
        var errors = row.Errors;

        // Required fields (tuition and fees: every row is a cost row in layout v1).
        foreach (var column in new[] { OfferFileLayout.Sasid, OfferFileLayout.InstitutionCode, OfferFileLayout.OfferType, OfferFileLayout.TermCode })
        {
            if (Value(column).Length == 0)
            {
                errors.Add($"{Labels[column]} is missing");
            }
        }

        foreach (var field in OfferFileLayout.Fields)
        {
            if (!field.AlwaysRequired && requiredColumns?.Contains(field.Column) == true && Value(field.Column).Length == 0)
            {
                errors.Add($"{Labels[field.Column]} is missing");
            }
        }

        if (row.Sasid.Length > 0)
        {
            if (row.Sasid.Length != SasidLength || !row.Sasid.All(char.IsAsciiDigit))
            {
                errors.Add($"SASID must be {SasidLength} digits");
            }
            else if ((row.Student = lookups.Student(row.Sasid)) is null)
            {
                errors.Add(StudentNotFound);
            }
        }

        if (row.InstitutionCode.Length > 0 && (row.Institution = lookups.Institution(row.InstitutionCode)) is null)
        {
            errors.Add(UnknownInstitution);
        }

        var programCode = Value(OfferFileLayout.ProgramCode);
        if (programCode.Length > 0 && row.Institution is { } institution)
        {
            row.Program = lookups.Program(institution.Id, programCode);
            if (row.Program is null)
            {
                errors.Add($"Program {programCode} is not offered at {institution.ShortName}");
            }
            else if (!row.Program.DirectAdmissionEligible)
            {
                errors.Add($"Program {programCode} is not a direct admission program at {institution.ShortName}");
            }
        }

        CheckOfferType(Value(OfferFileLayout.OfferType), Value(OfferFileLayout.AdditionalStepNote), row);

        var termCode = Value(OfferFileLayout.TermCode);
        if (termCode.Length > 0 && !string.Equals(termCode, lookups.TermCode, StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"Term code {termCode} does not match the file's term {lookups.TermCode}");
        }

        row.Tuition = Money(raw, OfferFileLayout.Tuition, errors, required: true) ?? 0;
        row.MandatoryFees = Money(raw, OfferFileLayout.MandatoryFees, errors, required: true) ?? 0;
        row.Housing = Money(raw, OfferFileLayout.Housing, errors);
        row.Meals = Money(raw, OfferFileLayout.Meals, errors);
        row.BooksAndSupplies = Money(raw, OfferFileLayout.BooksSupplies, errors) ?? 0;
        row.Transportation = Money(raw, OfferFileLayout.Transportation, errors) ?? 0;
        row.Personal = Money(raw, OfferFileLayout.Personal, errors) ?? 0;
        row.Pell = Money(raw, OfferFileLayout.Pell, errors) ?? 0;
        row.MassGrantPlus = Money(raw, OfferFileLayout.MassGrantPlus, errors) ?? 0;
        row.InstitutionalGrant = Money(raw, OfferFileLayout.InstitutionalGrant, errors) ?? 0;
        row.OtherGrantAmount = Money(raw, OfferFileLayout.OtherGrantAmount, errors) ?? 0;

        var otherGrantName = Value(OfferFileLayout.OtherGrantName);
        row.OtherGrantName = otherGrantName.Length > 0 ? otherGrantName : null;
        if (row.OtherGrantAmount > 0 && row.OtherGrantName is null)
        {
            errors.Add("Other grant needs a name");
        }
        else if (otherGrantName.Length > MaxGrantNameLength)
        {
            errors.Add($"Other grant name is longer than {MaxGrantNameLength} characters");
        }

        return row;
    }

    /// <summary>
    /// Validates every row of a file (<paramref name="onlyFailed"/> false), or only the rows in Error or Duplicate (true, for
    /// Reprocess failed rows). Rows are taken in row order; the first row for a SASID and college wins and later ones are
    /// Duplicate. A failed row that now passes becomes Fixed. Then the file's counts and status are updated.
    /// </summary>
    public static void ValidateFile(
        OfferFile file, IReadOnlyList<OfferFileRecord> records, OfferFileLookups lookups, bool onlyFailed, DateTime now,
        IReadOnlySet<string>? requiredColumns = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(records);
        var ordered = records.OrderBy(r => r.RowNumber).ToList();
        var owners = new Dictionary<string, int>(StringComparer.Ordinal);
        if (onlyFailed)
        {
            // Rows that already passed keep their status and own their key.
            foreach (var record in ordered.Where(r => !IsFailed(r.Status)))
            {
                if (StoredKey(record) is { } key)
                {
                    owners.TryAdd(key, record.RowNumber);
                }
            }
        }

        foreach (var record in ordered)
        {
            if (onlyFailed && !IsFailed(record.Status))
            {
                continue;
            }

            var raw = ReadRaw(record);
            var checkedRow = Check(raw, lookups, requiredColumns);
            var passStatus = IsFailed(record.Status) || record.Status == RecordStatus.Fixed ? RecordStatus.Fixed : RecordStatus.Valid;
            if (checkedRow.DuplicateKey is { } key && owners.TryGetValue(key, out var ownerRow) && ownerRow != record.RowNumber)
            {
                checkedRow.Errors.Clear();
                checkedRow.Errors.Add($"Duplicate of row {ownerRow}");
                Apply(record, raw, checkedRow, RecordStatus.Duplicate);
                continue;
            }

            if (checkedRow.DuplicateKey is { } newKey)
            {
                owners.TryAdd(newKey, record.RowNumber);
            }

            Apply(record, raw, checkedRow, checkedRow.IsValid ? passStatus : RecordStatus.Error);
        }

        UpdateCounts(file, records);
        file.Status = OfferFileStatus.Validated;
        file.ValidatedAt = now;
    }

    /// <summary>
    /// Replaces a failed row's values and checks it again: Fixed when it passes, Duplicate when another passing row of the file has
    /// the same SASID and college, otherwise Error with the new messages. Then the file's counts are updated.
    /// </summary>
    public static void FixRecord(
        OfferFile file, OfferFileRecord record, IReadOnlyList<OfferFileRecord> fileRecords, IReadOnlyDictionary<string, string> rawData, OfferFileLookups lookups,
        IReadOnlySet<string>? requiredColumns = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(fileRecords);
        var raw = OfferFileLayout.Normalize(rawData);
        var checkedRow = Check(raw, lookups, requiredColumns);
        var owner = checkedRow.DuplicateKey is { } key
            ? fileRecords
                .Where(r => r.Id != record.Id && !IsFailed(r.Status))
                .OrderBy(r => r.RowNumber)
                .FirstOrDefault(r => StoredKey(r) == key)
            : null;
        if (owner is not null)
        {
            checkedRow.Errors.Clear();
            checkedRow.Errors.Add($"Duplicate of row {owner.RowNumber}");
            Apply(record, raw, checkedRow, RecordStatus.Duplicate);
        }
        else
        {
            Apply(record, raw, checkedRow, checkedRow.IsValid ? RecordStatus.Fixed : RecordStatus.Error);
        }

        UpdateCounts(file, fileRecords);
    }

    /// <summary>
    /// A row as received, before validation: status Valid with no errors (the console shows "not validated yet" while the file
    /// is Received). <paramref name="raw"/> is normalized to every layout column.
    /// </summary>
    public static OfferFileRecord NewRecord(Guid offerFileId, int rowNumber, IReadOnlyDictionary<string, string> raw)
    {
        var values = OfferFileLayout.Normalize(raw);
        var record = new OfferFileRecord { OfferFileId = offerFileId, RowNumber = rowNumber };
        var received = new CheckedOfferRow { Sasid = values[OfferFileLayout.Sasid], InstitutionCode = values[OfferFileLayout.InstitutionCode] };
        Apply(record, values, received, RecordStatus.Valid);
        return record;
    }

    /// <summary>Error and Duplicate rows: the ones Fix and Reprocess work on, and that do not load.</summary>
    public static bool IsFailed(RecordStatus status) => status is RecordStatus.Error or RecordStatus.Duplicate;

    /// <summary>Valid and Fixed rows load into offers when the file is published.</summary>
    public static bool IsLoadable(RecordStatus status) => status is RecordStatus.Valid or RecordStatus.Fixed;

    public static void UpdateCounts(OfferFile file, IReadOnlyList<OfferFileRecord> records)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(records);
        file.TotalRows = records.Count;
        file.ValidRows = records.Count(r => r.Status is RecordStatus.Valid or RecordStatus.Fixed or RecordStatus.Loaded);
        file.ErrorRows = records.Count(r => r.Status == RecordStatus.Error);
        file.DuplicateRows = records.Count(r => r.Status == RecordStatus.Duplicate);
    }

    /// <summary>A record's values, keyed by every layout column.</summary>
    public static Dictionary<string, string> ReadRaw(OfferFileRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return ReadRaw(record.RawData);
    }

    /// <summary>Stored <c>RawData</c> JSON, keyed by every layout column.</summary>
    public static Dictionary<string, string> ReadRaw(string rawData) =>
        OfferFileLayout.Normalize(JsonSerializer.Deserialize<Dictionary<string, string>>(rawData, Json));

    /// <summary>The JSON stored in <c>OfferFileRecord.RawData</c>.</summary>
    public static string WriteRaw(IReadOnlyDictionary<string, string> raw) => JsonSerializer.Serialize(raw, Json);

    /// <summary>The stored error messages as a list.</summary>
    public static IReadOnlyList<string> ErrorsOf(string? errorMessages) =>
        string.IsNullOrEmpty(errorMessages) ? [] : errorMessages.Split(ErrorSeparator, StringSplitOptions.RemoveEmptyEntries);

    private static void CheckOfferType(string offerType, string note, CheckedOfferRow row)
    {
        if (offerType.Length > 0)
        {
            if (Enum.TryParse<OfferType>(offerType, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) && !offerType.All(char.IsAsciiDigit))
            {
                row.OfferType = parsed;
            }
            else
            {
                row.Errors.Add($"Offer type must be {nameof(OfferType.DirectAdmission)} or {nameof(OfferType.AdditionalStepRequired)}");
            }
        }

        if (note.Length > MaxNoteLength)
        {
            row.Errors.Add($"The additional step note is longer than {MaxNoteLength} characters");
        }
        else if (row.OfferType == OfferType.AdditionalStepRequired && note.Length == 0)
        {
            row.Errors.Add(NoteMissing);
        }

        row.AdditionalStepNote = row.OfferType == OfferType.AdditionalStepRequired && note.Length > 0 ? note : null;
    }

    private static int? Money(IReadOnlyDictionary<string, string> raw, string column, List<string> errors, bool required = false)
    {
        var value = raw.TryGetValue(column, out var text) ? text : string.Empty;
        if (value.Length == 0)
        {
            if (required && column == OfferFileLayout.Tuition)
            {
                errors.Add(TuitionMissing);
            }
            else if (required)
            {
                errors.Add($"{Labels[column]} is missing");
            }

            return null;
        }

        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
        {
            return amount;
        }

        errors.Add($"{Labels[column]} must be a whole number of dollars");
        return null;
    }

    private static void Apply(OfferFileRecord record, IReadOnlyDictionary<string, string> raw, CheckedOfferRow row, RecordStatus status)
    {
        record.RawData = WriteRaw(raw);
        record.Sasid = Cut(row.Sasid, MaxStoredSasid);
        record.InstitutionCode = Cut(row.InstitutionCode, MaxStoredInstitutionCode);
        record.ProgramCode = Cut(raw[OfferFileLayout.ProgramCode], MaxStoredProgramCode);
        record.OfferType = Cut(raw[OfferFileLayout.OfferType], MaxStoredOfferType);
        record.StudentId = row.Student?.Id;
        record.Status = status;
        record.ErrorMessages = row.Errors.Count == 0 ? null : Cut(string.Join(ErrorSeparator, row.Errors), MaxStoredErrors);
    }

    /// <summary>The duplicate key of a record that was already checked, from its stored SASID and college code.</summary>
    private static string? StoredKey(OfferFileRecord record) =>
        record.Sasid is { Length: > 0 } sasid && record.InstitutionCode is { Length: > 0 } code ? $"{sasid}|{code.ToUpperInvariant()}" : null;

    private static string? Cut(string value, int max) => value.Length == 0 ? null : value.Length <= max ? value : value[..max];
}
