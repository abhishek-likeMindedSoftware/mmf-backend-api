using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Models.DataSources;
using MyMassFuture.Application.Services.DataSources;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// The three data sources (DHE_CONSOLE_PLAN.md section 10.6, 02-data-model.md section 10) with their field mappings and run
/// history, built from what the database already holds:
/// <list type="bullet">
/// <item>DESE student file (Inbound, Sftp, nightly): 18 mappings to <c>Student</c> and one Succeeded run a night for the last
/// <see cref="HistoryDays"/> nights, each reading and loading the seeded students.</item>
/// <item>DHE offer file (Inbound, FileUpload, Manual): the offer file layout as its mappings (<see cref="OfferFileLayout.Fields"/>) and one run
/// per seeded offer file, with its row counts (v2 is Partial).</item>
/// <item>Institution delivery (Outbound, Api, every minute): no mappings (the payload is fixed), and one run a day with that
/// day's delivery attempts.</item>
/// </list>
/// Runs once, also on a database seeded before data sources existed.
/// </summary>
internal static class DataSourceSeed
{
    public const string DeseName = "DESE student file";
    public const string OfferFileName = "DHE offer file";
    public const string DeliveryName = "Institution delivery";
    public const int HistoryDays = 14;

    /// <summary>The DESE pickup runs at 02:00 Eastern and takes a few minutes.</summary>
    private static readonly TimeOnly DeseRunTime = new(2, 0);
    private static readonly TimeSpan DeseRunLength = TimeSpan.FromMinutes(4);

    /// <summary>The daily delivery summary is stamped at the end of the Eastern day.</summary>
    private static readonly TimeOnly DeliverySummaryTime = new(23, 59);

    public static async Task<bool> IsNeededAsync(MyMassFutureDbContext db, CancellationToken cancellationToken) =>
        !await db.DataSources.IgnoreQueryFilters().AnyAsync(cancellationToken);

    public static async Task AddAsync(MyMassFutureDbContext db, DateTime utcNow, CancellationToken cancellationToken)
    {
        var dese = new DataSource { Name = DeseName, Direction = DataDirection.Inbound, SourceType = SourceType.Sftp, Schedule = "Nightly 02:00 ET" };
        var offerFile = new DataSource { Name = OfferFileName, Direction = DataDirection.Inbound, SourceType = SourceType.FileUpload, Schedule = "Manual" };
        var delivery = new DataSource { Name = DeliveryName, Direction = DataDirection.Outbound, SourceType = SourceType.Api, Schedule = "Every minute" };

        AddMappings(dese, DeseMappings);
        AddMappings(offerFile, OfferFileLayout.Fields.Select(f => (f.Column, f.TargetEntity, f.TargetField, f.DefaultTransform, f.AlwaysRequired)).ToArray());

        var today = EasternTime.DateOf(utcNow);
        await AddDeseRunsAsync(db, dese, today, utcNow, cancellationToken);
        await AddOfferFileRunsAsync(db, offerFile, cancellationToken);
        await AddDeliveryRunsAsync(db, delivery, today, utcNow, cancellationToken);

        db.DataSources.AddRange(dese, offerFile, delivery);
    }

    private static async Task AddDeseRunsAsync(MyMassFutureDbContext db, DataSource source, DateOnly today, DateTime utcNow, CancellationToken cancellationToken)
    {
        var students = await db.Students.CountAsync(cancellationToken);
        for (var day = HistoryDays - 1; day >= 0; day--)
        {
            var started = EasternTime.ToUtc(today.AddDays(-day).ToDateTime(DeseRunTime));
            if (started > utcNow)
            {
                continue;
            }

            AddRun(source, started, started + DeseRunLength, new DataSourceRunOutcome(
                students, students, 0, string.Create(CultureInfo.InvariantCulture, $"Loaded {students} student records.")), triggeredBy: null);
        }
    }

    private static async Task AddOfferFileRunsAsync(MyMassFutureDbContext db, DataSource source, CancellationToken cancellationToken)
    {
        var files = await db.OfferFiles.AsNoTracking()
            .Where(f => f.ReceivedAt != null)
            .OrderBy(f => f.ReceivedAt)
            .Select(f => new { f.FileName, f.Version, f.TotalRows, f.ValidRows, f.ErrorRows, f.DuplicateRows, f.ReceivedAt, f.ValidatedAt, f.UploadedByUserName })
            .ToListAsync(cancellationToken);
        foreach (var file in files)
        {
            var failed = file.ErrorRows + file.DuplicateRows;
            var message = OfferFileService.RunSummary(file.FileName, file.Version, file.ValidRows, file.ErrorRows, file.DuplicateRows);
            AddRun(source, file.ReceivedAt!.Value, file.ValidatedAt ?? file.ReceivedAt.Value,
                new DataSourceRunOutcome(file.TotalRows, file.ValidRows, failed, message), file.UploadedByUserName);
        }
    }

    private static async Task AddDeliveryRunsAsync(MyMassFutureDbContext db, DataSource source, DateOnly today, DateTime utcNow, CancellationToken cancellationToken)
    {
        var from = EasternTime.StartOfDayUtc(today.AddDays(-(HistoryDays - 1)));
        var attempts = await db.DeliveryAttempts.AsNoTracking()
            .Where(a => a.AttemptedAt >= from && a.AttemptedAt <= utcNow)
            .Select(a => new { a.AttemptedAt, a.Succeeded })
            .ToListAsync(cancellationToken);
        var byDay = attempts.GroupBy(a => EasternTime.DateOf(a.AttemptedAt)).ToDictionary(g => g.Key, g => g.ToList());

        for (var day = HistoryDays - 1; day >= 0; day--)
        {
            var date = today.AddDays(-day);
            var ended = day == 0 ? utcNow : EasternTime.ToUtc(date.ToDateTime(DeliverySummaryTime));
            var read = 0;
            var loaded = 0;
            if (byDay.TryGetValue(date, out var sent))
            {
                read = sent.Count;
                loaded = sent.Count(a => a.Succeeded);
            }

            var message = read == 0
                ? "No records were waiting to be sent."
                : string.Create(CultureInfo.InvariantCulture, $"Sent {loaded} of {read} {(read == 1 ? "record" : "records")}.");
            AddRun(source, EasternTime.StartOfDayUtc(date), ended, new DataSourceRunOutcome(read, loaded, read - loaded, message), triggeredBy: null);
        }
    }

    private static void AddRun(DataSource source, DateTime started, DateTime ended, DataSourceRunOutcome outcome, string? triggeredBy)
    {
        var run = new DataSourceRun { StartedAt = started, TriggeredByUserName = triggeredBy };
        DataSourceService.Close(source, run, outcome, ended);
        source.Runs.Add(run);
    }

    private static void AddMappings(DataSource source, (string, string, string, FieldTransform, bool)[] mappings)
    {
        for (var i = 0; i < mappings.Length; i++)
        {
            var (sourceField, entity, field, transform, required) = mappings[i];
            source.FieldMappings.Add(new FieldMapping
            {
                SourceField = sourceField, TargetEntity = entity, TargetField = field, Transform = transform, IsRequired = required, SortOrder = i + 1,
            });
        }
    }

    /// <summary>The DESE student file columns (18).</summary>
    private static readonly (string, string, string, FieldTransform, bool)[] DeseMappings =
    [
        ("SASID", nameof(Student), nameof(Student.Sasid), FieldTransform.Digits, true),
        ("FIRST_NAME", nameof(Student), nameof(Student.FirstName), FieldTransform.Trim, true),
        ("MIDDLE_NAME", nameof(Student), nameof(Student.MiddleName), FieldTransform.Trim, false),
        ("LAST_NAME", nameof(Student), nameof(Student.LastName), FieldTransform.Trim, true),
        ("SUFFIX", nameof(Student), nameof(Student.Suffix), FieldTransform.Trim, false),
        ("DOB", nameof(Student), nameof(Student.DateOfBirth), FieldTransform.ParseDate, true),
        ("SCHOOL_CODE", nameof(Student), nameof(Student.HighSchoolId), FieldTransform.LookupCode, true),
        ("GRAD_YEAR", nameof(Student), nameof(Student.GraduationYear), FieldTransform.Digits, true),
        ("MIDDLE_SCHOOL", nameof(Student), nameof(Student.MiddleSchoolName), FieldTransform.Trim, false),
        ("ADDRESS_1", nameof(Student), nameof(Student.AddressLine1), FieldTransform.Trim, true),
        ("ADDRESS_2", nameof(Student), nameof(Student.AddressLine2), FieldTransform.Trim, false),
        ("CITY", nameof(Student), nameof(Student.City), FieldTransform.Trim, true),
        ("STATE", nameof(Student), nameof(Student.State), FieldTransform.Upper, true),
        ("ZIP", nameof(Student), nameof(Student.PostalCode), FieldTransform.Digits, true),
        ("EMAIL", nameof(Student), nameof(Student.Email), FieldTransform.Trim, false),
        ("PHONE", nameof(Student), nameof(Student.MobilePhone), FieldTransform.Digits, false),
        ("HOME_LANGUAGE", nameof(Student), nameof(Student.PreferredLanguage), FieldTransform.LookupCode, false),
        ("DESE_RECORD_ID", nameof(Student), nameof(Student.DeseRecordId), FieldTransform.Trim, true),
    ];
}
