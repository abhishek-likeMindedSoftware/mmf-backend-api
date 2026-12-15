using FluentAssertions;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Tests.Data;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Application.Tests.Profiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Grid;

/// <summary>The Students grid on SQLite: the row columns, quick search, claim filters, values and staff-only access.</summary>
public sealed class StudentGridServiceTests : IDisposable
{
    private static readonly DateTime LinkedAt = new(2027, 2, 1, 14, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime EventAt = new(2027, 3, 10, 18, 30, 0, DateTimeKind.Utc);

    private readonly ProfileTestHost _host = new();

    [Fact]
    public async Task A_page_has_the_row_columns()
    {
        await SeedAsync();

        var page = (await Page(new GridQuery())).Data!;

        page.TotalCount.Should().Be(2);
        page.Items.Select(r => r.LastName).Should().Equal("Chen", "Santos");
        var maya = page.Items[1];
        maya.SasidLast4.Should().Be("5678");
        maya.HighSchool.Should().Be("Lawrence High School");
        maya.District.Should().Be("Lawrence");
        maya.ClassYear.Should().Be(2027);
        maya.LinkStatus.Should().Be(LinkStatus.LinkedByVerification);
        maya.OfferCount.Should().Be(2);
        maya.Claim.Should().NotBeNull();
        maya.Claim!.ClaimNumber.Should().Be("MMF-0002");
        maya.Claim.Status.Should().Be(ClaimStatus.Draft);
        maya.LastActivityAt.Should().Be(EventAt);

        var lin = page.Items[0];
        lin.Claim.Should().BeNull();
        lin.OfferCount.Should().Be(0);
        lin.LastActivityAt.Should().Be(LinkedAt);
    }

    [Theory]
    [InlineData("5678")]
    [InlineData("1012345678")]
    [InlineData("mmf-0002")]
    [InlineData("MAYA")]
    [InlineData("maya@example.org")]
    public async Task Quick_search_finds_name_sasid_email_and_claim_number(string q)
    {
        await SeedAsync();

        (await Page(new GridQuery { Q = q })).Data!.Items.Select(r => r.FirstName).Should().Equal("Maya");
    }

    [Fact]
    public async Task Claim_and_activity_columns_filter_sort_and_group_in_sql()
    {
        await SeedAsync();

        (await Names(new GridQuery { Filter = ["claim.status:isnull"] })).Should().Equal("Chen");
        (await Names(new GridQuery { Filter = ["claim.status:in:Draft|Submitted"] })).Should().Equal("Santos");
        (await Names(new GridQuery { Filter = ["lastActivityAt:gte:2027-03-10"] })).Should().Equal("Santos");
        (await Names(new GridQuery { Filter = ["offerCount:gte:1", "linkStatus:eq:LinkedByVerification"] })).Should().Equal("Santos");
        (await Names(new GridQuery { Sort = "lastActivityAt:desc" })).Should().Equal("Santos", "Chen");
        (await Names(new GridQuery { Sort = "claim.claimNumber:asc" })).Should().Equal("Chen", "Santos");

        var grouped = (await Page(new GridQuery { GroupBy = "claim.status" })).Data!;
        grouped.Groups.Should().BeEquivalentTo([new GridGroupDto(string.Empty, "(Blank)", 1), new GridGroupDto("Draft", "Draft", 1)]);
    }

    [Fact]
    public async Task Values_list_labels_in_sentence_case()
    {
        await SeedAsync();

        var result = await _host.Students(ProfileTestHost.Analyst(), s => s.GetValuesAsync(new GridValuesQuery { Field = "linkStatus" }, default));

        result.Data.Should().Equal(
            new ColumnValueDto("LinkedByDhe", "Linked by dhe", 1),
            new ColumnValueDto("LinkedByVerification", "Linked by verification", 1));
    }

    [Fact]
    public async Task Institution_users_cannot_open_the_grid()
    {
        await SeedAsync();
        var college = ProfileTestHost.College(Guid.NewGuid());

        (await _host.Students(college, s => s.GetPageAsync(new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Students(college, s => s.GetValuesAsync(new GridValuesQuery { Field = "linkStatus" }, default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Students(college, s => s.ExportAsync(new GridExportQuery(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
    }

    [Fact]
    public async Task Staff_export_the_grid()
    {
        await SeedAsync();

        var result = await _host.Students(FakeCurrentUser.Staff("erin.walsh@example.org", RoleConstants.ProgramAdministrator),
            s => s.ExportAsync(new GridExportQuery { Columns = "lastName,claim.status" }, default));

        result.Data!.FileName.Should().Be("students-2027-03-14.csv");
        System.Text.Encoding.UTF8.GetString(result.Data.Content.AsSpan(3)).Should().Be("Last name,Claim status\r\nChen,\r\nSantos,Draft\r\n");
    }

    public void Dispose() => _host.Dispose();

    private Task<ServiceResult<GridResult<Shared.DTOs.Students.StudentRowDto>>> Page(GridQuery query) =>
        _host.Students(ProfileTestHost.Analyst(), s => s.GetPageAsync(query, default));

    private async Task<IReadOnlyList<string>> Names(GridQuery query)
    {
        var result = await Page(query);
        result.Success.Should().BeTrue(result.Message);
        return result.Data!.Items.Select(r => r.LastName).ToList();
    }

    /// <summary>Maya: two offers, a withdrawn claim and a newer draft, linked and with a later claim event. Lin: linked by DHE, nothing else.</summary>
    private async Task SeedAsync()
    {
        await using var db = _host.Db.NewContext();
        var graph = await TestGraph.CreateAsync(db);
        graph.Student.Email = "maya@example.org";
        graph.Student.LinkStatus = LinkStatus.LinkedByVerification;
        graph.Student.LinkedAt = LinkedAt;

        var second = new Institution
        {
            Code = "UML",
            Name = "University of Massachusetts Lowell",
            ShortName = "UMass Lowell",
            Slug = "umass-lowell",
            Segment = graph.Institution.Segment,
            Region = graph.Institution.Region,
            City = "Lowell",
            IsParticipating = true,
        };
        var firstOffer = graph.NewOffer();
        var secondOffer = graph.NewOffer();
        secondOffer.Institution = second;
        secondOffer.InstitutionId = Guid.Empty;
        db.AddRange(firstOffer, secondOffer);
        await db.SaveChangesAsync();

        var withdrawn = graph.NewClaim(firstOffer, "MMF-0001", ClaimStatus.Withdrawn);
        db.Add(withdrawn);
        await db.SaveChangesAsync();
        var draft = graph.NewClaim(secondOffer, "MMF-0002");
        draft.InstitutionId = second.Id;
        db.Add(draft);
        db.Add(new ClaimEvent
        {
            StudentId = graph.Student.Id,
            ClaimId = draft.Id,
            EventType = ClaimEventType.ClaimStarted,
            Summary = "Claim started",
            ActorType = ActorType.Student,
            OccurredAt = EventAt,
        });
        db.Add(new Student
        {
            Sasid = "1099990001",
            FirstName = "Lin",
            LastName = "Chen",
            DateOfBirth = new DateOnly(2009, 1, 9),
            HighSchoolId = graph.HighSchool.Id,
            GraduationYear = 2027,
            AddressLine1 = "1 Main St",
            City = "Lawrence",
            State = "MA",
            PostalCode = "01841",
            LinkStatus = LinkStatus.LinkedByDhe,
            LinkedAt = LinkedAt,
        });
        await db.SaveChangesAsync();
    }
}
