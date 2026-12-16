using System.Text;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Models.OfferFiles;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Seeding;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.DataSources;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>Offer file processing (03-business-rules.md section 5) over the seeded v1 and v2 files.</summary>
public sealed class OfferFileServiceTests : IDisposable
{
    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task The_seed_publishes_v1_and_validates_v2_with_the_planned_errors()
    {
        await _host.SeedAsync();

        var files = await _host.Query(db => db.OfferFiles.OrderBy(f => f.Version).ToListAsync());
        files.Should().HaveCount(2);
        files[0].Should().BeEquivalentTo(new { Status = OfferFileStatus.Published, IsCurrent = true, TotalRows = 1104, ValidRows = 1102, ErrorRows = 2, DuplicateRows = 0 });
        files[1].Should().BeEquivalentTo(new { Status = OfferFileStatus.Validated, IsCurrent = false, TotalRows = 1120, ValidRows = 1108, ErrorRows = 9, DuplicateRows = 3 });
        files.Should().OnlyContain(f => _host.Storage.Keys.Contains(f.StorageKey));

        var v2Errors = await _host.Query(db => db.OfferFileRecords
            .Where(r => r.OfferFileId == files[1].Id && r.Status == RecordStatus.Error)
            .Select(r => r.RowNumber).OrderBy(n => n).ToListAsync());
        v2Errors.Should().Equal(OfferSeed.V2ErrorRows);
        (await _host.Query(db => db.Offers.CountAsync())).Should().Be(1102);
        (await _host.Query(db => db.Offers.CountAsync(o => o.Student.Sasid == "1012345678"))).Should().Be(5);
    }

    [Fact]
    public async Task Fixing_row_214_with_Jordans_SASID_makes_it_Fixed_and_drops_the_error_count()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var v2 = await _host.OfferFileIdAsync(2);
        var record = await RecordAsync(v2, 214);

        var raw = OfferFileValidator.ReadRaw(record.RawData);
        raw[OfferFileLayout.Sasid] = "1023456789";
        var result = await _host.OfferFiles(luis, s => s.FixRecordAsync(record.Id, new FixRecordRequest(raw), default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Status.Should().Be(RecordStatus.Fixed);
        result.Data.ErrorMessages.Should().BeEmpty();
        result.Data.StudentName.Should().Contain("Pierre");
        var detail = await _host.OfferFiles(luis, s => s.GetFileAsync(v2, default));
        detail.Data!.ErrorRows.Should().Be(8);
    }

    [Fact]
    public async Task A_fix_that_still_fails_keeps_the_row_in_error_with_the_new_reason()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var record = await RecordAsync(await _host.OfferFileIdAsync(2), 214);

        var raw = OfferFileValidator.ReadRaw(record.RawData);
        raw[OfferFileLayout.Sasid] = "12345";
        var result = await _host.OfferFiles(luis, s => s.FixRecordAsync(record.Id, new FixRecordRequest(raw), default));

        result.Data!.Status.Should().Be(RecordStatus.Error);
        result.Data.ErrorMessages.Should().Contain("SASID must be 10 digits");
    }

    [Fact]
    public async Task Fix_refuses_valid_rows_and_rows_of_a_published_file()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var valid = await RecordAsync(await _host.OfferFileIdAsync(2), 1);
        var published = await RecordAsync(await _host.OfferFileIdAsync(1), OfferSeed.V1ErrorRows[0]);

        (await _host.OfferFiles(luis, s => s.FixRecordAsync(valid.Id, new FixRecordRequest(OfferFileValidator.ReadRaw(valid.RawData)), default)))
            .ErrorCode.Should().Be(OfferFileErrorCodes.RecordNotFixable);
        (await _host.OfferFiles(luis, s => s.FixRecordAsync(published.Id, new FixRecordRequest(OfferFileValidator.ReadRaw(published.RawData)), default)))
            .ErrorCode.Should().Be(OfferFileErrorCodes.Published);
    }

    [Fact]
    public async Task Upload_refuses_other_files_wrong_headers_and_unknown_terms()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();

        (await Upload(luis, "offers.xlsx", Header + "\n" + Row("1023456789", "UML"))).ErrorCode.Should().Be(OfferFileErrorCodes.NotCsv);
        (await Upload(luis, "offers.csv", "sasid,college\n1023456789,UML")).ErrorCode.Should().Be(OfferFileErrorCodes.HeaderMismatch);
        (await Upload(luis, "offers.csv", Header + "\n")).ErrorCode.Should().Be(OfferFileErrorCodes.NotCsv);
        var noTerm = await Upload(luis, "offers.csv", Header + "\n" + Row("1023456789", "UML"), termCode: "SP2099");
        noTerm.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        noTerm.Errors!.Should().ContainKey("termCode");
    }

    [Fact]
    public async Task Upload_stores_a_new_version_then_validate_and_reprocess_check_the_rows()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var csv = string.Join("\n", Header, Row("1023456789", "UML"), Row("1099999999", "SSU"), Row("1023456789", "UML"));

        var uploaded = await Upload(luis, "FA2027_v3.csv", csv);

        uploaded.Success.Should().BeTrue(uploaded.Message);
        uploaded.Data!.Should().BeEquivalentTo(new { Version = 3, Status = OfferFileStatus.Received, TotalRows = 3, UploadedBy = "Luis Ortega" });
        (await _host.OfferFiles(luis, s => s.PublishAsync(uploaded.Data.Id, default))).ErrorCode.Should().Be(OfferFileErrorCodes.NotValidated);
        (await _host.OfferFiles(luis, s => s.ReprocessAsync(uploaded.Data.Id, default))).ErrorCode.Should().Be(OfferFileErrorCodes.NotValidated);

        var validated = await _host.OfferFiles(luis, s => s.ValidateAsync(uploaded.Data.Id, default));
        validated.Data!.Should().BeEquivalentTo(new { Status = OfferFileStatus.Validated, ValidRows = 1, ErrorRows = 1, DuplicateRows = 1 });
        validated.Data.Timeline.Select(t => t.Step).Should().Equal("Received", "Validated", "Published");
        validated.Data.Timeline[1].By.Should().Be("Luis Ortega");

        var errors = await _host.OfferFiles(luis, s => s.GetRecordsAsync(
            uploaded.Data.Id, new GridQuery { Filter = ["status:in:Error|Duplicate"] }, default));
        errors.Data!.Items.Select(r => r.RowNumber).Should().Equal(2, 3);
        errors.Data.Items[0].ErrorMessages.Should().Contain(OfferFileValidator.StudentNotFound);
        errors.Data.Items[1].ErrorMessages.Should().Contain("Duplicate of row 1");

        var reprocessed = await _host.OfferFiles(luis, s => s.ReprocessAsync(uploaded.Data.Id, default));
        reprocessed.Data!.ErrorRows.Should().Be(1);
        reprocessed.Data.DuplicateRows.Should().Be(1);
    }

    [Fact]
    public async Task The_publish_preview_counts_what_publishing_v2_would_do()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();

        var preview = await _host.OfferFiles(luis, async s => await s.GetPublishPreviewAsync(await _host.OfferFileIdAsync(2), default));

        preview.Data.Should().Be(new PublishPreviewDto(
            ToCreate: OfferSeed.V2NewRows, ToUpdate: 1102 - OfferSeed.V2DroppedRows, ToSupersede: OfferSeed.V2DroppedRows, ClaimedUnchanged: 0,
            ErrorRowsRemaining: OfferSeed.V2ErrorRows.Length + OfferSeed.V2DuplicateRows.Length, SupersedesVersion: 1));
    }

    [Fact]
    public async Task Publishing_v2_supersedes_v1_keeps_claimed_offers_and_opens_one_error_item()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var v1 = await _host.OfferFileIdAsync(1);
        var v2 = await _host.OfferFileIdAsync(2);

        // v2 raises UMass tuition, but a claimed offer never changes.
        var claimed = await _host.Query(async db =>
        {
            // Jordan's UMass Dartmouth offer is a named v1 row, so v2 always keeps it.
            var offer = await db.Offers.Include(o => o.Cost).SingleAsync(o => o.Institution.Code == "UMD" && o.Student.Sasid == "1023456789");
            offer.Status = OfferStatus.Claimed;
            await db.SaveChangesAsync();
            return new { offer.Id, offer.Cost!.Tuition };
        });

        var result = await _host.OfferFiles(luis, s => s.PublishAsync(v2, default));

        result.Success.Should().BeTrue(result.Message);
        result.Data!.Should().BeEquivalentTo(new
        {
            Status = OfferFileStatus.Published,
            IsCurrent = true,
            OffersCreated = OfferSeed.V2NewRows,
            OffersSuperseded = OfferSeed.V2DroppedRows,
        });
        (await _host.Query(db => db.OfferFiles.SingleAsync(f => f.Id == v1))).Should().BeEquivalentTo(new { Status = OfferFileStatus.Superseded, IsCurrent = false });
        var after = await _host.Query(db => db.Offers.Include(o => o.Cost).SingleAsync(o => o.Id == claimed.Id));
        after.Status.Should().Be(OfferStatus.Claimed);
        after.Cost!.Tuition.Should().Be(claimed.Tuition);
        (await _host.Query(db => db.Offers.CountAsync(o => o.Status == OfferStatus.Superseded))).Should().Be(OfferSeed.V2DroppedRows);

        var items = await _host.Query(db => db.WorkQueueItems
            .Where(w => w.Type == WorkItemType.OfferFileError && w.Summary.Contains("offer file v2")).ToListAsync());
        items.Should().ContainSingle();
        items[0].Summary.Should().Contain("12 rows").And.Contain("1 claimed offer has different figures");

        (await _host.OfferFiles(luis, s => s.PublishAsync(v2, default))).ErrorCode.Should().Be(OfferFileErrorCodes.Published);
        (await _host.OfferFiles(luis, s => s.ValidateAsync(v2, default))).ErrorCode.Should().Be(OfferFileErrorCodes.Published);
    }

    [Fact]
    public async Task Read_only_users_cannot_use_offer_files()
    {
        await _host.SeedAsync();
        var readOnly = await _host.ReadOnlyAsync();

        (await _host.OfferFiles(readOnly, s => s.GetFilesAsync(new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.OfferFiles(readOnly, async s => await s.PublishAsync(await _host.OfferFileIdAsync(2), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
    }

    [Fact]
    public async Task Each_validation_is_a_run_of_the_offer_file_source()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var sourceId = await _host.Query(db => db.DataSources.Where(d => d.Name == DataSourceSeed.OfferFileName).Select(d => d.Id).SingleAsync());
        var runsBefore = await _host.Query(db => db.DataSourceRuns.CountAsync(r => r.DataSourceId == sourceId));
        var uploaded = await Upload(luis, "FA2027_v3.csv", string.Join("\n", Header, Row("1023456789", "UML"), Row("1099999999", "SSU"), Row("1023456789", "UML")));

        await _host.OfferFiles(luis, s => s.ValidateAsync(uploaded.Data!.Id, default));

        var runs = await _host.Query(db => db.DataSourceRuns.Where(r => r.DataSourceId == sourceId).OrderByDescending(r => r.StartedAt).ToListAsync());
        runs.Should().HaveCount(runsBefore + 1);
        runs[0].Should().BeEquivalentTo(new
        {
            RecordsRead = 3, RecordsLoaded = 1, RecordsFailed = 2, Status = RunStatus.Partial, TriggeredByUserName = luis.UserName,
            Message = OfferFileService.RunSummary("FA2027_v3.csv", 3, 1, 1, 1),
        });
        runs[0].EndedAt.Should().NotBeNull();
        var source = await _host.Query(db => db.DataSources.SingleAsync(d => d.Id == sourceId));
        source.LastRunStatus.Should().Be(RunStatus.Partial);
        source.LastRunAt.Should().Be(runs[0].StartedAt);
    }

    [Fact]
    public async Task Uploads_read_the_headings_transforms_and_required_fields_of_the_saved_mappings()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var sourceId = await _host.Query(db => db.DataSources.Where(d => d.Name == DataSourceSeed.OfferFileName).Select(d => d.Id).SingleAsync());
        var mappings = (await _host.DataSources(await _host.ErinAsync(), new FakeDeliverySender(), s => s.GetAsync(sourceId, default))).Data!.Mappings
            .Select(m => m.SourceField switch
            {
                OfferFileLayout.Sasid => m with { SourceField = "student_id", Transform = FieldTransform.Digits },
                OfferFileLayout.InstitutionCode => m with { Transform = FieldTransform.Upper },
                OfferFileLayout.ProgramCode => m with { IsRequired = true },
                _ => m,
            })
            .ToList();
        var saved = await _host.DataSources(await _host.ErinAsync(), new FakeDeliverySender(),
            s => s.UpdateMappingsAsync(sourceId, new UpdateMappingsRequest(mappings, "The colleges send student_id from this term."), default));
        saved.Success.Should().BeTrue(saved.Message);

        var oldHeader = await Upload(luis, "old.csv", Header + "\n" + Row("1023456789", "UML"));
        var renamed = Header.Replace("sasid,", "student_id,", StringComparison.Ordinal);
        var uploaded = await Upload(luis, "renamed.csv", renamed + "\n" + Row("10234-56789", "uml"));

        oldHeader.ErrorCode.Should().Be(OfferFileErrorCodes.HeaderMismatch);
        oldHeader.Message.Should().Contain("student_id");
        uploaded.Success.Should().BeTrue(uploaded.Message);
        var record = await RecordAsync(uploaded.Data!.Id, 1);
        record.Sasid.Should().Be("1023456789", "the Digits transform drops the dash");
        record.InstitutionCode.Should().Be("UML", "the Upper transform");

        await _host.OfferFiles(luis, s => s.ValidateAsync(uploaded.Data.Id, default));
        (await RecordAsync(uploaded.Data.Id, 1)).ErrorMessages.Should().Contain("Program code is missing");
    }

    [Fact]
    public async Task The_offer_file_source_mappings_must_fill_the_layout()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var sourceId = await _host.Query(db => db.DataSources.Where(d => d.Name == DataSourceSeed.OfferFileName).Select(d => d.Id).SingleAsync());
        var mappings = (await _host.DataSources(erin, new FakeDeliverySender(), s => s.GetAsync(sourceId, default))).Data!.Mappings;
        const string Reason = "Trying a new layout from the colleges.";

        var unknown = await _host.DataSources(erin, new FakeDeliverySender(), s => s.UpdateMappingsAsync(sourceId,
            new UpdateMappingsRequest([mappings[0] with { TargetEntity = "Student", TargetField = "Nickname" }, .. mappings.Skip(1)], Reason), default));
        var twice = await _host.DataSources(erin, new FakeDeliverySender(), s => s.UpdateMappingsAsync(sourceId,
            new UpdateMappingsRequest([.. mappings, new FieldMappingDto(null, "student", "Offer", "StudentId", FieldTransform.None, false, 99)], Reason), default));
        var missing = await _host.DataSources(erin, new FakeDeliverySender(), s => s.UpdateMappingsAsync(sourceId,
            new UpdateMappingsRequest(mappings.Where(m => m.SourceField != OfferFileLayout.Tuition).ToList(), Reason), default));

        unknown.Errors!.Should().ContainKey("mappings[0].targetField");
        twice.Errors!.Should().ContainKey($"mappings[{mappings.Count}].targetField");
        missing.Errors!["mappings"].Single().Should().Contain("OfferCost Tuition");
    }

    private const string Header =
        "sasid,institution_code,program_code,term_code,offer_type,additional_step_note,tuition,mandatory_fees,housing,meals,books_supplies,transportation,personal,pell,massgrant_plus,institutional_grant,other_grant_name,other_grant_amount";

    private static string Row(string sasid, string college) => $"{sasid},{college},,FA2027,DirectAdmission,,15000,2000,11000,6000,1000,900,1500,0,0,0,,";

    private Task<ServiceResult<OfferFileRowDto>> Upload(FakeCurrentUser user, string fileName, string csv, string termCode = "FA2027") =>
        _host.OfferFiles(user, async s =>
        {
            var bytes = Encoding.UTF8.GetBytes(csv);
            await using var content = new MemoryStream(bytes);
            return await s.UploadAsync(new OfferFileUpload(fileName, bytes.Length, termCode, content), default);
        });

    private Task<OfferFileRecord> RecordAsync(Guid fileId, int rowNumber) =>
        _host.Query(db => db.OfferFileRecords.AsNoTracking().SingleAsync(r => r.OfferFileId == fileId && r.RowNumber == rowNumber));
}
