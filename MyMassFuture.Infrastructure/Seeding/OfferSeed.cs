using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// The demo offer files (06-seed-data.md "Offer files"): v1 published 12 days ago by Erin (1,104 rows, 2 errors) and v2
/// validated yesterday by Luis and not published (1,120 rows, 9 errors, 3 duplicates). Both go through the real validator and
/// publisher, and their originals through <see cref="IFileStorage"/>. The named rows of v1 come from <see cref="V1FileName"/>.
/// </summary>
internal sealed class OfferSeed
{
    public const string TermCode = "FA2027";
    public const string V1FileName = "offer_file_FA2027_v1.csv";
    public const string V2FileName = "offer_file_FA2027_v2.csv";

    public const int V1TotalRows = 1104;
    public const int V2TotalRows = 1120;

    /// <summary>v1's rows in error: an unknown college code and a missing tuition.</summary>
    public static readonly int[] V1ErrorRows = [418, 873];

    /// <summary>v2's rows in error (06-seed-data.md); 214 is the one the demo fixes (Jordan's SASID at UMass Lowell).</summary>
    public static readonly int[] V2ErrorRows = [37, 214, 388, 502, 611, 640, 777, 903, 1015];

    /// <summary>v2's rows that repeat an earlier row's SASID and college.</summary>
    public static readonly int[] V2DuplicateRows = [333, 834, 1101];

    public const int V2DroppedRows = 6;
    public const int V2NewRows = 12;
    public const string FixableRowInstitution = "UML";

    /// <summary>Students kept out of v1 so v2 can add new offers and error rows for them.</summary>
    private const int FreshStudents = 40;

    private const int AdditionalStepPercent = 8;
    private const int ProgramPercent = 60;
    private const int UMassTuitionIncreasePercent = 2;
    private const string AdditionalStepNote = "The admissions office needs your final high school transcript before you can claim this offer.";

    private static readonly string[] PersonaSasids = [StudentSeed.MayaSasid, StudentSeed.JordanSasid, StudentSeed.LinSasid];

    private readonly MyMassFutureDbContext _db;
    private readonly IAuditContext _auditContext;
    private readonly IFileStorage _storage;
    private readonly Func<CancellationToken, Task<int>> _save;
    private readonly string _dataDirectory;
    private readonly DateTime _now;
    private readonly Random _random = new(DatabaseSeeder.RandomSeed + 5);

    public OfferSeed(
        MyMassFutureDbContext db, IAuditContext auditContext, IFileStorage storage, Func<CancellationToken, Task<int>> save, string dataDirectory, DateTime now)
    {
        _db = db;
        _auditContext = auditContext;
        _storage = storage;
        _save = save;
        _dataDirectory = dataDirectory;
        _now = now;
    }

    public async Task AddAsync(CancellationToken cancellationToken)
    {
        var term = await _db.Terms.FirstOrDefaultAsync(t => t.Code == TermCode, cancellationToken)
            ?? throw new InvalidOperationException($"Term {TermCode} is missing; load the reference data first.");
        var erin = await SeedStaffAsync("erin", cancellationToken);
        var luis = await SeedStaffAsync("luis", cancellationToken);

        var students = await _db.Students.AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Sasid)
            .Select(s => s.Sasid)
            .ToListAsync(cancellationToken);
        var colleges = await _db.Institutions.AsNoTracking()
            .Where(i => i.IsActive && i.IsParticipating)
            .OrderBy(i => i.Code)
            .Select(i => new College(i.Code, i.Segment, i.HousingAvailable))
            .ToListAsync(cancellationToken);
        var programs = await _db.Programs.AsNoTracking()
            .Where(p => p.IsActive && p.DirectAdmissionEligible)
            .Select(p => new { p.Institution.Code, ProgramCode = p.Code })
            .ToListAsync(cancellationToken);
        var programsByCollege = programs.GroupBy(p => p.Code).ToDictionary(g => g.Key, g => g.Select(p => p.ProgramCode).OrderBy(c => c).ToList());

        var others = students.Where(s => !PersonaSasids.Contains(s)).ToList();
        if (others.Count <= FreshStudents)
        {
            throw new InvalidOperationException("Too few students to build the demo offer files.");
        }

        var fresh = new Queue<string>(others.TakeLast(FreshStudents));
        var lookups = await new OfferFileRepository(_db).GetLookupsAsync(TermCode, cancellationToken);

        // ---- v1: the named rows, then generated rows, with its two error rows in place.
        var named = await ReadNamedRowsAsync(cancellationToken);
        var v1Valid = new List<Dictionary<string, string>>(named);
        var used = new HashSet<string>(named.Select(Key), StringComparer.Ordinal);
        var validTarget = V1TotalRows - V1ErrorRows.Length;
        foreach (var sasid in others.SkipLast(FreshStudents))
        {
            foreach (var college in colleges.OrderBy(_ => _random.Next()).Take(_random.Next(2, 6)))
            {
                if (v1Valid.Count == validTarget)
                {
                    break;
                }

                var row = NewRow(sasid, college, programsByCollege);
                if (used.Add(Key(row)))
                {
                    v1Valid.Add(row);
                }
            }
        }

        if (v1Valid.Count != validTarget)
        {
            throw new InvalidOperationException($"Built {v1Valid.Count} valid v1 rows; {validTarget} are needed.");
        }

        var v1Errors = new Dictionary<int, Dictionary<string, string>>
        {
            [V1ErrorRows[0]] = With(NewRow(fresh.Dequeue(), colleges[0], programsByCollege), OfferFileLayout.InstitutionCode, "XYZ"),
            [V1ErrorRows[1]] = With(NewRow(fresh.Dequeue(), colleges[1], programsByCollege), OfferFileLayout.Tuition, string.Empty),
        };
        var v1Rows = Place(V1TotalRows, v1Errors, v1Valid);

        var v1 = await AddFileAsync(term, 1, V1FileName, v1Rows, erin, _now.AddDays(-12).AddHours(-2), cancellationToken);
        var v1Records = await _db.OfferFileRecords.Where(r => r.OfferFileId == v1.Id).ToListAsync(cancellationToken);
        OfferFileValidator.ValidateFile(v1, v1Records, lookups, onlyFailed: false, _now.AddDays(-12).AddHours(-1));
        await SaveAsAsync(erin, cancellationToken);

        var plan = OfferFilePublisher.Plan(v1Records, [], lookups);
        var published = OfferFilePublisher.Apply(plan, v1, new Dictionary<Guid, Offer>(), _now.AddDays(-12));
        _db.Offers.AddRange(published.Created);
        await SaveAsAsync(erin, cancellationToken);

        // ---- v2: v1 less six offers, new UMass tuition, twelve new offers, then the error and duplicate rows in place.
        var droppable = Enumerable.Range(named.Count, v1Valid.Count - named.Count).OrderBy(_ => _random.Next()).Take(V2DroppedRows).ToHashSet();
        var v2Valid = v1Valid
            .Where((_, index) => !droppable.Contains(index))
            .Select(row => RaiseUMassTuition(row, colleges))
            .ToList();
        for (var i = 0; i < V2NewRows; i++)
        {
            v2Valid.Add(NewRow(fresh.Dequeue(), colleges[i % colleges.Count], programsByCollege));
        }

        var uml = colleges.FirstOrDefault(c => c.Code == FixableRowInstitution) ?? colleges[0];
        var v2Specials = new Dictionary<int, Dictionary<string, string>>
        {
            [37] = With(NewRow("1099000101", colleges[2], programsByCollege), OfferFileLayout.ProgramCode, string.Empty),
            [214] = With(NewRow("1099000214", uml, programsByCollege), OfferFileLayout.ProgramCode, string.Empty),
            [388] = With(NewRow("1099000388", colleges[3], programsByCollege), OfferFileLayout.ProgramCode, string.Empty),
            [502] = With(NewRow("1099000502", colleges[4], programsByCollege), OfferFileLayout.ProgramCode, string.Empty),
            [611] = With(NewRow(fresh.Dequeue(), colleges[5], programsByCollege), OfferFileLayout.InstitutionCode, "SSX"),
            [640] = With(NewRow(fresh.Dequeue(), colleges[6], programsByCollege), OfferFileLayout.Tuition, string.Empty),
            [777] = With(With(NewRow(fresh.Dequeue(), colleges[7], programsByCollege),
                OfferFileLayout.OfferType, nameof(OfferType.AdditionalStepRequired)), OfferFileLayout.AdditionalStepNote, string.Empty),
            [903] = With(NewRow(fresh.Dequeue(), colleges[8], programsByCollege), OfferFileLayout.Tuition, "12,500"),
            [1015] = With(NewRow(fresh.Dequeue(), colleges[9], programsByCollege), OfferFileLayout.ProgramCode, "NOPE101"),
        };
        var v2Rows = Place(V2TotalRows, v2Specials, v2Valid, V2DuplicateRows);

        var v2 = await AddFileAsync(term, 2, V2FileName, v2Rows, luis, _now.AddDays(-1).AddHours(-1), cancellationToken);
        var v2Records = await _db.OfferFileRecords.Where(r => r.OfferFileId == v2.Id).ToListAsync(cancellationToken);
        OfferFileValidator.ValidateFile(v2, v2Records, lookups, onlyFailed: false, _now.AddDays(-1));
        await SaveAsAsync(luis, cancellationToken);
    }

    private async Task<OfferFile> AddFileAsync(
        Term term, int version, string fileName, IReadOnlyList<Dictionary<string, string>> rows, AppUser uploader, DateTime receivedAt, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        text.AppendLine(Csv.Line(OfferFileLayout.Columns));
        foreach (var row in rows)
        {
            text.AppendLine(Csv.Line(OfferFileLayout.Columns.Select(c => row[c])));
        }

        await using var content = new MemoryStream(Encoding.UTF8.GetBytes(text.ToString()));
        var file = new OfferFile
        {
            Id = Guid.NewGuid(),
            FileName = fileName,
            TermId = term.Id,
            Version = version,
            Status = OfferFileStatus.Received,
            StorageKey = await _storage.SaveAsync(OfferFileLayout.StorageFolder, fileName, content, cancellationToken),
            UploadedByUserName = uploader.UserName,
            ReceivedAt = receivedAt,
            TotalRows = rows.Count,
        };
        _db.OfferFiles.Add(file);
        _db.OfferFileRecords.AddRange(rows.Select((row, index) => OfferFileValidator.NewRecord(file.Id, index + 1, row)));
        await SaveAsAsync(uploader, cancellationToken);
        return file;
    }

    /// <summary>Saves with the staff persona as the actor, so the file's timeline shows who did each step.</summary>
    private Task<int> SaveAsAsync(AppUser user, CancellationToken cancellationToken)
    {
        _auditContext.ActAs(new AuditActor(ActorType.Staff, ActorIdentity.IdFor(ActorType.Staff, user.UserName, user.Id, null, null), user.Id));
        return _save(cancellationToken);
    }

    private async Task<AppUser> SeedStaffAsync(string persona, CancellationToken cancellationToken)
    {
        var email = DemoPersonas.All.Single(p => p.Key == persona).Email;
        return await _db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email, cancellationToken)
            ?? throw new InvalidOperationException($"The {persona} persona is missing; load the accounts first.");
    }

    private async Task<List<Dictionary<string, string>>> ReadNamedRowsAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(_dataDirectory, V1FileName);
        var lines = Csv.Parse(await File.ReadAllTextAsync(path, Encoding.UTF8, cancellationToken));
        var header = lines[0];
        return lines.Skip(1)
            .Select(values => OfferFileLayout.Normalize(header.Zip(values).ToDictionary(p => p.First, p => p.Second, StringComparer.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>
    /// The file's rows in order: each special row at its row number, each duplicate row repeating the valid row 100 rows
    /// before it, and the valid rows filling the rest.
    /// </summary>
    private static List<Dictionary<string, string>> Place(
        int total, IReadOnlyDictionary<int, Dictionary<string, string>> specials, IReadOnlyList<Dictionary<string, string>> valid, IReadOnlyCollection<int>? duplicates = null)
    {
        const int DuplicateLookBack = 100;
        var rows = new List<Dictionary<string, string>>(total);
        var next = 0;
        for (var rowNumber = 1; rowNumber <= total; rowNumber++)
        {
            if (specials.TryGetValue(rowNumber, out var special))
            {
                rows.Add(special);
            }
            else if (duplicates?.Contains(rowNumber) == true)
            {
                rows.Add(new Dictionary<string, string>(rows[rowNumber - 1 - DuplicateLookBack], StringComparer.Ordinal));
            }
            else
            {
                rows.Add(valid[next++]);
            }
        }

        if (next != valid.Count)
        {
            throw new InvalidOperationException($"Placed {next} of {valid.Count} valid rows in a file of {total}.");
        }

        return rows;
    }

    /// <summary>A valid row with sample figures for the college's segment (every figure is a sample, shown as an estimate).</summary>
    private Dictionary<string, string> NewRow(string sasid, College college, IReadOnlyDictionary<string, List<string>> programsByCollege)
    {
        var (tuition, fees, housing, meals, books, transport) = college.Segment switch
        {
            InstitutionSegment.UMass => (14_600 + _random.Next(0, 9) * 250, 1_800 + _random.Next(0, 5) * 100, 10_500 + _random.Next(0, 9) * 250, 5_800 + _random.Next(0, 5) * 200, 1_000, 900),
            InstitutionSegment.StateUniversity => (910 + _random.Next(0, 7) * 10, 10_800 + _random.Next(0, 9) * 100, 9_800 + _random.Next(0, 9) * 150, 5_200 + _random.Next(0, 5) * 100, 1_000, 900),
            _ => (720, 5_900 + _random.Next(0, 10) * 100, 0, 0, 1_200, 1_500),
        };
        var additionalStep = _random.Next(100) < AdditionalStepPercent;
        var program = programsByCollege.TryGetValue(college.Code, out var codes) && codes.Count > 0 && _random.Next(100) < ProgramPercent
            ? codes[_random.Next(codes.Count)]
            : string.Empty;
        var pell = new[] { 0, 0, 3_500, 5_800, 7_395 }[_random.Next(5)];
        var massGrant = college.Segment == InstitutionSegment.CommunityCollege ? new[] { 0, 1_885, 1_900 }[_random.Next(3)] : new[] { 0, 4_000, 8_200, 9_500 }[_random.Next(4)];
        var institutional = college.Segment == InstitutionSegment.CommunityCollege ? 0 : _random.Next(0, 9) * 500;

        return OfferFileLayout.Normalize(new Dictionary<string, string>
        {
            [OfferFileLayout.Sasid] = sasid,
            [OfferFileLayout.InstitutionCode] = college.Code,
            [OfferFileLayout.ProgramCode] = program,
            [OfferFileLayout.TermCode] = TermCode,
            [OfferFileLayout.OfferType] = additionalStep ? nameof(OfferType.AdditionalStepRequired) : nameof(OfferType.DirectAdmission),
            [OfferFileLayout.AdditionalStepNote] = additionalStep ? AdditionalStepNote : string.Empty,
            [OfferFileLayout.Tuition] = Money(tuition),
            [OfferFileLayout.MandatoryFees] = Money(fees),
            [OfferFileLayout.Housing] = college.HousingAvailable && housing > 0 ? Money(housing) : string.Empty,
            [OfferFileLayout.Meals] = college.HousingAvailable && meals > 0 ? Money(meals) : string.Empty,
            [OfferFileLayout.BooksSupplies] = Money(books),
            [OfferFileLayout.Transportation] = Money(transport),
            [OfferFileLayout.Personal] = Money(1_500),
            [OfferFileLayout.Pell] = Money(pell),
            [OfferFileLayout.MassGrantPlus] = Money(massGrant),
            [OfferFileLayout.InstitutionalGrant] = Money(institutional),
        });
    }

    private static Dictionary<string, string> RaiseUMassTuition(Dictionary<string, string> row, IReadOnlyList<College> colleges)
    {
        var college = colleges.FirstOrDefault(c => c.Code == row[OfferFileLayout.InstitutionCode]);
        if (college?.Segment != InstitutionSegment.UMass || !int.TryParse(row[OfferFileLayout.Tuition], NumberStyles.None, CultureInfo.InvariantCulture, out var tuition))
        {
            return row;
        }

        return With(row, OfferFileLayout.Tuition, Money(tuition + tuition * UMassTuitionIncreasePercent / 100));
    }

    private static Dictionary<string, string> With(Dictionary<string, string> row, string column, string value) =>
        new(row, StringComparer.Ordinal) { [column] = value };

    private static string Key(Dictionary<string, string> row) => $"{row[OfferFileLayout.Sasid]}|{row[OfferFileLayout.InstitutionCode]}";

    private static string Money(int amount) => amount.ToString(CultureInfo.InvariantCulture);

    private sealed record College(string Code, InstitutionSegment Segment, bool HousingAvailable);
}
