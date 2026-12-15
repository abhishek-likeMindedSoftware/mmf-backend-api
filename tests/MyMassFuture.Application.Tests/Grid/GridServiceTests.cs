using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Tests.Data;
using MyMassFuture.Core.Models;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Grid;

/// <summary>The grid engine on SQLite (DHE_CONSOLE_PLAN.md section 8.1): filters, search, sort, groups, values and export.</summary>
public sealed class GridServiceTests : IDisposable
{
    private static readonly DateTime Day = new(2027, 3, 14, 0, 0, 0, DateTimeKind.Utc);

    private static readonly GridDefinition<ProbeRow, ProbeRow> Probes =
        new GridDefinition<ProbeRow, ProbeRow>("probes", p => p.Id, p => p)
            .Field("name", "Name", p => p.Name)
            .Field("nameLength", "Name length", p => p.NameLength)
            .Field("status", "Status", p => p.Status)
            .Field("previous.status", "Previous status", p => p.PreviousStatus)
            .Field("dueAt", "Due", p => p.DueAt)
            .Field("hidden", "Hidden", p => p.Name, GridFieldUse.Sort)
            .Search(p => p.Name)
            .SortBy("name");

    private readonly SqliteTestDb _db = new();

    [Fact]
    public async Task Each_operator_filters()
    {
        await SeedAsync(
            Probe("Alpha", ProbeStatus.Draft),
            Probe("Alphabet", ProbeStatus.Submitted, ProbeStatus.Draft),
            Probe("Beta", ProbeStatus.Submitted),
            Probe("Gamma", ProbeStatus.Draft, due: Day));

        (await Names("name:eq:Beta")).Should().Equal("Beta");
        (await Names("name:ne:Beta")).Should().Equal("Alpha", "Alphabet", "Gamma");
        (await Names("name:contains:ALPHA")).Should().Equal("Alpha", "Alphabet");
        (await Names("name:in:Beta|Gamma")).Should().Equal("Beta", "Gamma");
        (await Names("nameLength:gte:5")).Should().Equal("Alpha", "Alphabet", "Gamma");
        (await Names("nameLength:lte:4")).Should().Equal("Beta");
        (await Names("previous.status:isnull")).Should().Equal("Alpha", "Beta", "Gamma");
        (await Names("previous.status:notnull")).Should().Equal("Alphabet");
        (await Names("status:eq:submitted", "nameLength:gte:5")).Should().Equal("Alphabet");
    }

    [Fact]
    public async Task A_dotted_path_and_an_enum_filter_by_name()
    {
        await SeedAsync(Probe("One", ProbeStatus.Draft, ProbeStatus.Submitted), Probe("Two", ProbeStatus.Draft, ProbeStatus.Draft));

        (await Names("previous.status:eq:Submitted")).Should().Equal("One");
        (await Names("previous.status:in:Draft|Submitted")).Should().Equal("One", "Two");
        (await Page(new GridQuery { Filter = ["status:eq:1"] })).Errors.Should().ContainKey("status");
    }

    [Fact]
    public async Task A_date_filter_compares_whole_utc_days()
    {
        await SeedAsync(
            Probe("Start", ProbeStatus.Draft, due: Day),
            Probe("End", ProbeStatus.Draft, due: Day.AddDays(1).AddTicks(-TimeSpan.TicksPerSecond)),
            Probe("Next", ProbeStatus.Draft, due: Day.AddDays(1)),
            Probe("None", ProbeStatus.Draft));

        (await Names("dueAt:lte:2027-03-14")).Should().Equal("End", "Start");
        (await Names("dueAt:gte:2027-03-15")).Should().Equal("Next");
        (await Names("dueAt:eq:2027-03-14")).Should().Equal("End", "Start");
        (await Names("dueAt:ne:2027-03-14")).Should().Equal("Next", "None");
        (await Page(new GridQuery { Filter = ["dueAt:gte:03/14/2027"] })).Errors.Should().ContainKey("dueAt");
    }

    [Fact]
    public async Task An_in_list_unescapes_pipes_and_backslashes()
    {
        await SeedAsync(Probe("a|b", ProbeStatus.Draft), Probe(@"c\d", ProbeStatus.Draft), Probe("a", ProbeStatus.Draft));

        (await Names(@"name:in:a\|b|c\\d")).Should().BeEquivalentTo("a|b", @"c\d");
        GridQueryBuilder.SplitList(@"x\|y|z\\|").Should().Equal("x|y", @"z\", string.Empty);
    }

    [Fact]
    public async Task A_value_may_hold_colons()
    {
        await SeedAsync(Probe("10:30 slot", ProbeStatus.Draft), Probe("Other", ProbeStatus.Draft));

        (await Names("name:eq:10:30 slot")).Should().Equal("10:30 slot");
    }

    [Theory]
    [InlineData("missing:eq:x", "missing")]
    [InlineData("status:contains:Dra", "status")]
    [InlineData("status:gte:Draft", "status")]
    [InlineData("status:eq:Unknown", "status")]
    [InlineData("nameLength:eq:abc", "nameLength")]
    [InlineData("nameLength:isnull", "nameLength")]
    [InlineData("name:like:x", "name")]
    [InlineData("hidden:eq:x", "hidden")]
    [InlineData("name", "filter")]
    public async Task An_invalid_filter_is_refused_naming_the_field(string filter, string field)
    {
        var result = await Page(new GridQuery { Filter = [filter] });

        result.Kind.Should().Be(ServiceResultKind.Invalid);
        result.Errors.Should().ContainKey(field);
    }

    [Fact]
    public async Task Invalid_sort_group_and_page_size_are_refused()
    {
        (await Page(new GridQuery { Sort = "nope:asc" })).Errors.Should().ContainKey("nope");
        (await Page(new GridQuery { Sort = "name:up" })).Errors.Should().ContainKey("sort");
        (await Page(new GridQuery { GroupBy = "hidden" })).Errors.Should().ContainKey("hidden");
        (await Page(new GridQuery { PageSize = GridQuery.MaxPageSize + 1 })).Errors.Should().ContainKey("pageSize");
        (await Page(new GridQuery { Page = 0 })).Errors.Should().ContainKey("page");
    }

    [Fact]
    public async Task Pages_never_overlap_because_the_key_is_the_last_sort_level()
    {
        await SeedAsync(Enumerable.Range(0, 23).Select(i => Probe("Same", i % 2 == 0 ? ProbeStatus.Draft : ProbeStatus.Submitted)).ToArray());

        var seen = new List<Guid>();
        for (var page = 1; page <= 3; page++)
        {
            var result = await Page(new GridQuery { Page = page, PageSize = 10, Sort = "name:desc" });
            result.Data!.TotalCount.Should().Be(23);
            seen.AddRange(result.Data.Items.Select(r => r.Id));
        }

        seen.Should().HaveCount(23).And.OnlyHaveUniqueItems();
        (await Page(new GridQuery { Page = 4, PageSize = 10 })).Data!.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Quick_search_is_case_insensitive()
    {
        await SeedAsync(Probe("Maya Santos", ProbeStatus.Draft), Probe("Ana SANTOS", ProbeStatus.Draft), Probe("Lin Chen", ProbeStatus.Draft));

        var result = await Page(new GridQuery { Q = " santos " });

        result.Data!.Items.Select(r => r.Name).Should().Equal("Ana SANTOS", "Maya Santos");
    }

    [Fact]
    public async Task Group_by_sorts_by_the_group_first_and_counts_every_group()
    {
        await SeedAsync(
            Probe("A", ProbeStatus.Submitted),
            Probe("B", ProbeStatus.Draft),
            Probe("C", ProbeStatus.Submitted),
            Probe("D", ProbeStatus.Draft, ProbeStatus.Submitted));

        var result = await Page(new GridQuery { GroupBy = "status", Sort = "status:desc,name:asc", PageSize = 2 });

        result.Data!.Items.Select(r => r.Name).Should().Equal("A", "C");
        result.Data.Groups.Should().Equal(
            new GridGroupDto("Submitted", "Submitted", 2),
            new GridGroupDto("Draft", "Draft", 2));

        var blanks = await Page(new GridQuery { GroupBy = "previous.status" });
        blanks.Data!.Groups.Should().Contain(new GridGroupDto(string.Empty, GridLabels.Blank, 3));
    }

    [Fact]
    public async Task Values_ignore_the_fields_own_filter_and_leave_blanks_out()
    {
        await SeedAsync(
            Probe("A", ProbeStatus.Submitted, ProbeStatus.Draft),
            Probe("B", ProbeStatus.Draft),
            Probe("C", ProbeStatus.Submitted, ProbeStatus.Draft),
            Probe("Zed", ProbeStatus.Draft, ProbeStatus.Submitted));

        var status = await Values(new GridValuesQuery { Field = "status", Filter = ["status:eq:Draft", "nameLength:eq:1"] });
        status.Data.Should().Equal(new ColumnValueDto("Draft", "Draft", 1), new ColumnValueDto("Submitted", "Submitted", 2));

        var previous = await Values(new GridValuesQuery { Field = "previous.status" });
        previous.Data.Should().Equal(new ColumnValueDto("Draft", "Draft", 2), new ColumnValueDto("Submitted", "Submitted", 1));

        var due = await Values(new GridValuesQuery { Field = "dueAt" });
        due.Data.Should().BeEmpty();

        (await Values(new GridValuesQuery { Field = "nope" })).Errors.Should().ContainKey("nope");
    }

    [Fact]
    public void Enum_labels_are_in_sentence_case()
    {
        GridLabels.LabelOf(LinkStatus.LinkedByVerification).Should().Be("Linked by verification");
        GridLabels.LabelOf(LinkStatus.NotLinked).Should().Be("Not linked");
        GridLabels.LabelOf(true).Should().Be("Yes");
        GridLabels.ValueOf(Day.AddHours(13)).Should().Be("2027-03-14");
    }

    [Fact]
    public async Task Export_writes_csv_with_display_names_and_an_audit_row()
    {
        await SeedAsync(Probe("Santos, Maya", ProbeStatus.Submitted), Probe("=cmd", ProbeStatus.Draft), Probe("Quote \"x\"", ProbeStatus.Draft));

        var result = await Export(new GridExportQuery { Format = "csv", Columns = "name,status", Sort = "name:asc" });

        result.Success.Should().BeTrue();
        result.Data!.FileName.Should().Be("probes-2027-03-14.csv");
        result.Data.ContentType.Should().Be(GridFileWriter.CsvContentType);
        result.Data.Content.Take(3).Should().Equal(0xEF, 0xBB, 0xBF);
        var text = Encoding.UTF8.GetString(result.Data.Content.AsSpan(3));
        text.Should().Be("Name,Status\r\n'=cmd,Draft\r\n\"Quote \"\"x\"\"\",Draft\r\n\"Santos, Maya\",Submitted\r\n");

        await using var db = _db.NewContext();
        var audit = await db.AuditLogs.AsNoTracking().SingleAsync(a => a.Action == GridService.ExportedAction);
        audit.FieldName.Should().Be("probes");
        audit.NewValue.Should().StartWith("3 rows; format=csv;").And.Contain("columns=name,status");
    }

    [Fact]
    public async Task Export_writes_xlsx()
    {
        await SeedAsync(Probe("Alpha", ProbeStatus.Draft, due: Day));

        var result = await Export(new GridExportQuery { Format = "xlsx" });

        result.Data!.FileName.Should().EndWith(".xlsx");
        result.Data.Content.Take(2).Should().Equal((byte)'P', (byte)'K');
        (await Export(new GridExportQuery { Format = "pdf" })).Errors.Should().ContainKey("format");
        (await Export(new GridExportQuery { Columns = "name,nope" })).Errors.Should().ContainKey("nope");
    }

    [Fact]
    public async Task Export_refuses_more_than_the_row_limit()
    {
        var rows = Enumerable.Range(0, GridService.ExportRowLimit + 1)
            .Select(i => new ProbeRow { Id = Guid.NewGuid(), Name = "Row", NameLength = 3, Status = ProbeStatus.Draft })
            .ToList();
        await using var db = _db.NewContext();

        var result = await Grid(db).ExportAsync(Probes, rows.AsQueryable(), new GridExportQuery(), default);

        result.Kind.Should().Be(ServiceResultKind.Invalid);
        result.ErrorCode.Should().Be(ErrorCodes.ExportTooLarge);
        (await db.AuditLogs.AnyAsync(a => a.Action == GridService.ExportedAction)).Should().BeFalse();
    }

    public void Dispose() => _db.Dispose();

    private static ProbeEntity Probe(string name, ProbeStatus status, ProbeStatus? previous = null, DateTime? due = null) =>
        new() { Id = Guid.NewGuid(), Name = name, Status = status, PreviousStatus = previous, DueAt = due };

    private static IQueryable<ProbeRow> Source(TestDbContext db) =>
        db.Probes.AsNoTracking().Select(p => new ProbeRow
        {
            Id = p.Id,
            Name = p.Name,
            NameLength = p.Name.Length,
            Status = p.Status,
            PreviousStatus = p.PreviousStatus,
            DueAt = p.DueAt,
        });

    private GridService Grid(TestDbContext db) => new(new EfGridQueryExecutor(), _db.AuditContext, new UnitOfWork(db), _db.Clock);

    private async Task SeedAsync(params ProbeEntity[] probes)
    {
        await using var db = _db.NewContext();
        db.Probes.AddRange(probes);
        await db.SaveChangesAsync();
        _db.AuditContext.Clear();
    }

    private async Task<IReadOnlyList<string>> Names(params string[] filters)
    {
        var result = await Page(new GridQuery { Filter = filters, PageSize = GridQuery.MaxPageSize });
        result.Success.Should().BeTrue(result.Message);
        return result.Data!.Items.Select(r => r.Name).ToList();
    }

    private async Task<ServiceResult<GridResult<ProbeRow>>> Page(GridQuery query)
    {
        await using var db = _db.NewContext();
        return await Grid(db).PageAsync(Probes, Source(db), query, default);
    }

    private async Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> Values(GridValuesQuery query)
    {
        await using var db = _db.NewContext();
        return await Grid(db).ValuesAsync(Probes, Source(db), query, default);
    }

    private async Task<ServiceResult<GridFile>> Export(GridExportQuery query)
    {
        await using var db = _db.NewContext();
        return await Grid(db).ExportAsync(Probes, Source(db), query, default);
    }

    private sealed class ProbeRow
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public int NameLength { get; init; }
        public ProbeStatus Status { get; init; }
        public ProbeStatus? PreviousStatus { get; init; }
        public DateTime? DueAt { get; init; }
    }
}
