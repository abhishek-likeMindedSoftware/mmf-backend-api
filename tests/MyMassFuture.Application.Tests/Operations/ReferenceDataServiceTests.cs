using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Reference;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>Reference Data in the console (DHE_CONSOLE_PLAN.md section 8.3): reads for staff, saves for administrators.</summary>
public sealed class ReferenceDataServiceTests : IDisposable
{
    private const string Reason = "Adding reference data for the new school year.";

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Staff_read_every_set_and_others_are_refused()
    {
        await _host.SeedAsync();
        var readOnly = await _host.ReadOnlyAsync();

        (await _host.Reference(readOnly, s => s.GetPageAsync<InstitutionDto>(new GridQuery(), default))).Data!.TotalCount.Should().Be(28);
        (await _host.Reference(readOnly, s => s.GetPageAsync<HighSchoolDto>(new GridQuery(), default))).Data!.TotalCount.Should().Be(8);
        (await _host.Reference(readOnly, s => s.GetPageAsync<ProgramRefDto>(new GridQuery(), default))).Data!.TotalCount.Should().BePositive();
        (await _host.Reference(readOnly, s => s.GetPageAsync<TermDetailDto>(new GridQuery(), default))).Data!.Items.Should().ContainSingle(t => t.IsCurrent);
        (await _host.Reference(readOnly, s => s.GetPageAsync<InterestAreaDto>(new GridQuery(), default))).Success.Should().BeTrue();
        (await _host.Reference(readOnly, s => s.GetPageAsync<ChannelDto>(new GridQuery(), default))).Success.Should().BeTrue();
        var lookups = (await _host.Reference(readOnly, s => s.GetPageAsync<LookupValueDto>(
            new GridQuery { Filter = [$"category:eq:{LookupCategories.Relationship}"] }, default))).Data!;
        lookups.Items.Should().Contain(v => v.Code == "Mother");

        var college = FakeCurrentUser.Staff("dana", RoleConstants.InstitutionUser);
        college.InstitutionId = Guid.NewGuid();
        (await _host.Reference(college, s => s.GetPageAsync<InstitutionDto>(new GridQuery(), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Reference(readOnly, s => s.GetAsync<InstitutionDto>(Guid.NewGuid(), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task An_administrator_adds_a_high_school_with_a_reason_and_codes_stay_unique()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var school = new HighSchoolDto { DeseOrgCode = "DEMO0100", Name = "Lowell High School", District = "Lowell", City = "Lowell" };

        var created = await _host.Reference(erin, s => s.CreateAsync(Save(school), default));

        created.Success.Should().BeTrue(created.Message);
        created.Data!.Id.Should().NotBeEmpty();
        created.Data.IsActive.Should().BeTrue();
        var audit = await _host.Query(db => db.AuditLogs.Where(a => a.EntityId == created.Data.Id).Select(a => a.Reason).ToListAsync());
        audit.Should().NotBeEmpty().And.OnlyContain(reason => reason == Reason);

        (await _host.Reference(erin, s => s.CreateAsync(Save(school), default))).ErrorCode.Should().Be(ReferenceErrorCodes.DuplicateCode);
        (await _host.Reference(await _host.LuisAsync(), s => s.CreateAsync(Save(school), default))).Kind.Should().Be(ServiceResultKind.Forbidden);
        (await _host.Reference(erin, s => s.CreateAsync(new SaveReferenceRequest<HighSchoolDto> { Item = school, Reason = "short" }, default)))
            .ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
    }

    [Fact]
    public async Task Editing_keeps_the_code_and_deactivates_instead_of_deleting()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var school = (await _host.Reference(erin, s => s.GetPageAsync<HighSchoolDto>(new GridQuery(), default))).Data!.Items[0];

        var renamed = Copy(school, name: "Renamed High School", active: false);
        var saved = await _host.Reference(erin, s => s.UpdateAsync(school.Id, Save(renamed), default));
        saved.Data!.Name.Should().Be("Renamed High School");
        saved.Data.IsActive.Should().BeFalse();

        var recoded = Copy(school, name: school.Name, active: true);
        recoded.DeseOrgCode = "DEMO9999";
        var refused = await _host.Reference(erin, s => s.UpdateAsync(school.Id, Save(recoded), default));
        refused.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        refused.Errors.Should().ContainKey("deseOrgCode");

        (await _host.Reference(erin, s => s.UpdateAsync(Guid.NewGuid(), Save(renamed), default))).Kind.Should().Be(ServiceResultKind.NotFound);
    }

    [Fact]
    public async Task A_program_needs_a_known_college_and_interest_area()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var area = (await _host.Reference(erin, s => s.GetPageAsync<InterestAreaDto>(new GridQuery(), default))).Data!.Items[0];
        var program = new ProgramRefDto
        {
            InstitutionCode = "SSU", Code = "NEWPROG", Name = "Data Science", Credential = Credential.Bachelor, InterestAreaCode = area.Code,
        };

        var created = await _host.Reference(erin, s => s.CreateAsync(Save(program), default));
        created.Success.Should().BeTrue(created.Message);
        created.Data!.InstitutionCode.Should().Be("SSU");

        program.InstitutionCode = "NOPE";
        (await _host.Reference(erin, s => s.CreateAsync(Save(program), default))).Errors.Should().ContainKey("institutionCode");
    }

    [Fact]
    public async Task Making_a_term_current_clears_the_old_one_and_the_current_term_cannot_be_unset()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var current = (await _host.Reference(erin, s => s.GetPageAsync<TermDetailDto>(new GridQuery(), default))).Data!.Items.Single(t => t.IsCurrent);
        var next = new TermDetailDto
        {
            Code = "FA2028",
            Name = "Fall 2028",
            StartDate = new DateOnly(2028, 9, 1),
            ClaimWindowOpensAt = new DateTime(2027, 12, 1, 14, 0, 0, DateTimeKind.Utc),
            ClaimDeadlineAt = new DateTime(2028, 5, 2, 3, 59, 0, DateTimeKind.Utc),
            IsCurrent = true,
        };

        var created = await _host.Reference(erin, s => s.CreateAsync(Save(next), default));

        created.Success.Should().BeTrue(created.Message);
        (await _host.Query(db => db.Terms.Where(t => t.IsCurrent).Select(t => t.Code).ToListAsync())).Should().Equal("FA2028");

        var unset = created.Data!;
        unset.IsCurrent = false;
        (await _host.Reference(erin, s => s.UpdateAsync(unset.Id, Save(unset), default))).ErrorCode.Should().Be(ReferenceErrorCodes.InUse);

        var backwards = (await _host.Reference(erin, s => s.GetAsync<TermDetailDto>(current.Id, default))).Data!;
        backwards.ClaimDeadlineAt = backwards.ClaimWindowOpensAt.AddDays(-1);
        (await _host.Reference(erin, s => s.UpdateAsync(current.Id, Save(backwards), default))).Errors.Should().ContainKey("claimDeadlineAt");
    }

    [Fact]
    public async Task Lookup_values_belong_to_a_known_list_and_keep_their_code()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var value = new LookupValueDto { Category = LookupCategories.Relationship, Code = "Aunt", Label = "Aunt", SortOrder = 9 };

        var created = await _host.Reference(erin, s => s.CreateAsync(Save(value), default));
        created.Success.Should().BeTrue(created.Message);

        value.Category = "NotAList";
        (await _host.Reference(erin, s => s.CreateAsync(Save(value), default))).Errors.Should().ContainKey("category");

        var edited = created.Data!;
        edited.Code = "Uncle";
        (await _host.Reference(erin, s => s.UpdateAsync(edited.Id, Save(edited), default))).Errors.Should().ContainKey("code");
    }

    [Fact]
    public async Task A_college_has_one_active_channel_with_a_secure_address()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var channel = new ChannelDto
        {
            InstitutionCode = "SSU", ChannelType = ChannelType.RestApi, EndpointUrl = "http://example.org/claims", SecretName = "ssu-api-key",
        };

        (await _host.Reference(erin, s => s.CreateAsync(Save(channel), default))).Errors.Should().ContainKey("endpointUrl");

        channel.EndpointUrl = "https://example.org/claims";
        var first = await _host.Reference(erin, s => s.CreateAsync(Save(channel), default));
        first.Success.Should().BeTrue(first.Message);
        (await _host.Reference(erin, s => s.CreateAsync(Save(channel), default))).ErrorCode.Should().Be(ReferenceErrorCodes.DuplicateCode);

        channel.IsActive = false;
        (await _host.Reference(erin, s => s.CreateAsync(Save(channel), default))).Success.Should().BeTrue();
    }

    private static SaveReferenceRequest<T> Save<T>(T item)
        where T : class =>
        new() { Item = item, Reason = Reason };

    private static HighSchoolDto Copy(HighSchoolDto school, string name, bool active) => new()
    {
        Id = school.Id,
        DeseOrgCode = school.DeseOrgCode,
        Name = name,
        District = school.District,
        City = school.City,
        IsActive = active,
    };
}
