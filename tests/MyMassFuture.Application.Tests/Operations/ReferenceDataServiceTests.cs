using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Infrastructure.Repositories;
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
        lookups.Items.Should().Contain(v => v.Code == "Mother").And.OnlyContain(v => v.CategoryName == "Relationships");
        var relationshipId = await ListIdAsync(LookupCategories.Relationship);
        var byId = (await _host.Reference(readOnly, s => s.GetPageAsync<LookupValueDto>(
            new GridQuery { Filter = [$"lookupCategoryId:eq:{relationshipId}"] }, default))).Data!;
        byId.Items.Select(v => v.Code).Should().BeEquivalentTo(["Mother", "Father", "Guardian", "Grandparent", "Other"]);
        byId.Items.Should().OnlyContain(v => v.LookupCategoryId == relationshipId && v.Category == LookupCategories.Relationship);
        var categories = (await _host.Reference(readOnly, s => s.GetPageAsync<LookupCategoryDto>(new GridQuery(), default))).Data!;
        categories.TotalCount.Should().Be(10);
        categories.Items.Count(c => c.IsSystem).Should().Be(5);
        var supportNeeds = categories.Items.Single(c => c.Code == LookupCategories.SupportNeeds);
        supportNeeds.Name.Should().Be("Support needs");
        supportNeeds.ValueCount.Should().Be(5);
        supportNeeds.QuestionCount.Should().BePositive();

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
    public async Task A_college_is_saved_with_a_full_address_and_a_known_state_and_zip()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var id = await _host.Query(db => db.Institutions.Where(i => i.Code == "SSU").Select(i => i.Id).SingleAsync());
        var college = (await _host.Reference(erin, s => s.GetAsync<InstitutionDto>(id, default))).Data!;

        college.AddressLine1 = " 352 Lafayette Street ";
        college.AddressLine2 = "  ";
        college.State = "ma";
        college.PostalCode = "01970";
        var saved = await _host.Reference(erin, s => s.UpdateAsync(college.Id, Save(college), default));

        saved.Success.Should().BeTrue(saved.Message);
        saved.Data!.AddressLine1.Should().Be("352 Lafayette Street");
        saved.Data.AddressLine2.Should().BeNull();
        saved.Data.State.Should().Be("MA");
        saved.Data.PostalCode.Should().Be("01970");

        college.AddressLine1 = null;
        (await _host.Reference(erin, s => s.UpdateAsync(college.Id, Save(college), default))).Errors.Should().ContainKey("addressLine1");

        college.AddressLine1 = "352 Lafayette Street";
        college.State = "XX";
        (await _host.Reference(erin, s => s.UpdateAsync(college.Id, Save(college), default))).Errors.Should().ContainKey("state");

        college.State = "MA";
        college.PostalCode = "1970";
        (await _host.Reference(erin, s => s.UpdateAsync(college.Id, Save(college), default))).Errors.Should().ContainKey("postalCode");

        college.PostalCode = "01970";
        college.Latitude = 42.5048123m;
        (await _host.Reference(erin, s => s.UpdateAsync(college.Id, Save(college), default))).Errors.Should().ContainKey("latitude");

        college.Latitude = 42.504812m;
        college.Longitude = -70.891536m;
        var precise = await _host.Reference(erin, s => s.UpdateAsync(college.Id, Save(college), default));
        precise.Data!.Latitude.Should().Be(42.504812m);
        precise.Data.Longitude.Should().Be(-70.891536m);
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
    public async Task Lookup_values_belong_to_an_active_list_and_keep_their_list_and_code()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var relationshipId = await ListIdAsync(LookupCategories.Relationship);
        var value = new LookupValueDto { LookupCategoryId = relationshipId, Code = "Aunt", Label = "Aunt", SortOrder = 9 };

        var created = await _host.Reference(erin, s => s.CreateAsync(Save(value), default));
        created.Success.Should().BeTrue(created.Message);
        created.Data!.Category.Should().Be(LookupCategories.Relationship);
        created.Data.CategoryName.Should().Be("Relationships");
        (await _host.Query(db => db.LookupValues.Where(v => v.Id == created.Data.Id).Select(v => v.LookupCategoryId).SingleAsync()))
            .Should().Be(relationshipId);

        value.LookupCategoryId = Guid.NewGuid();
        (await _host.Reference(erin, s => s.CreateAsync(Save(value), default))).Errors.Should().ContainKey("lookupCategoryId");

        var list = (await _host.Reference(erin, s => s.CreateAsync(Save(Category("FavoriteColor", "Favorite colors")), default))).Data!;
        list.IsActive = false;
        (await _host.Reference(erin, s => s.UpdateAsync(list.Id, Save(list), default))).Success.Should().BeTrue();
        value.LookupCategoryId = list.Id;
        (await _host.Reference(erin, s => s.CreateAsync(Save(value), default))).Errors.Should().ContainKey("lookupCategoryId");

        var moved = created.Data!;
        moved.LookupCategoryId = await ListIdAsync(LookupCategories.CorrectionReason);
        (await _host.Reference(erin, s => s.UpdateAsync(moved.Id, Save(moved), default))).Errors.Should().ContainKey("lookupCategoryId");

        var recoded = (await _host.Reference(erin, s => s.GetAsync<LookupValueDto>(created.Data.Id, default))).Data!;
        recoded.Code = "Uncle";
        (await _host.Reference(erin, s => s.UpdateAsync(recoded.Id, Save(recoded), default))).Errors.Should().ContainKey("code");
    }

    [Fact]
    public async Task A_list_an_active_question_uses_keeps_its_last_active_value()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var values = (await _host.Reference(erin, s => s.GetPageAsync<LookupValueDto>(
            new GridQuery { Filter = [$"category:eq:{LookupCategories.UmlOrientation}"] }, default))).Data!.Items;
        values.Should().HaveCount(3);

        foreach (var value in values.Take(2))
        {
            value.IsActive = false;
            var saved = await _host.Reference(erin, s => s.UpdateAsync(value.Id, Save(value), default));
            saved.Success.Should().BeTrue(saved.Message);
        }

        var last = values[2];
        last.IsActive = false;
        (await _host.Reference(erin, s => s.UpdateAsync(last.Id, Save(last), default))).ErrorCode.Should().Be(ReferenceErrorCodes.InUse);
    }

    [Fact]
    public async Task An_administrator_adds_a_lookup_category_with_a_unique_code_that_stays_fixed()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();

        var created = await _host.Reference(erin, s => s.CreateAsync(Save(Category("FavoriteColor", "Favorite colors")), default));

        created.Success.Should().BeTrue(created.Message);
        created.Data!.IsSystem.Should().BeFalse();
        created.Data.IsActive.Should().BeTrue();
        created.Data.ValueCount.Should().Be(0);
        var listed = await _host.Query(db => new ReferenceRepository(db).GetChoiceCategoriesAsync(default));
        listed.Single(c => c.Code == "FavoriteColor").Name.Should().Be("Favorite colors");

        (await _host.Reference(erin, s => s.CreateAsync(Save(Category("FavoriteColor", "Again")), default)))
            .ErrorCode.Should().Be(ReferenceErrorCodes.DuplicateCode);
        (await _host.Reference(erin, s => s.CreateAsync(Save(Category("favorite color", "Bad code")), default)))
            .Errors.Should().ContainKey("code");
        (await _host.Reference(await _host.LuisAsync(), s => s.CreateAsync(Save(Category("OtherList", "Other")), default)))
            .Kind.Should().Be(ServiceResultKind.Forbidden);

        var recoded = created.Data!;
        recoded.Code = "FavoriteColour";
        var refused = await _host.Reference(erin, s => s.UpdateAsync(recoded.Id, Save(recoded), default));
        refused.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        refused.Errors.Should().ContainKey("code");

        // A system flag in the body is ignored: lists added here are never system lists.
        var flagged = Category("Pronouns", "Pronouns");
        flagged.IsSystem = true;
        (await _host.Reference(erin, s => s.CreateAsync(Save(flagged), default))).Data!.IsSystem.Should().BeFalse();
    }

    [Fact]
    public async Task A_system_list_or_a_list_active_questions_use_stays_active()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var lists = (await _host.Reference(erin, s => s.GetPageAsync<LookupCategoryDto>(new GridQuery(), default))).Data!.Items;

        var relationship = lists.Single(c => c.Code == LookupCategories.Relationship);
        relationship.IsActive = false;
        (await _host.Reference(erin, s => s.UpdateAsync(relationship.Id, Save(relationship), default))).ErrorCode.Should().Be(ReferenceErrorCodes.InUse);

        var supportNeeds = lists.Single(c => c.Code == LookupCategories.SupportNeeds);
        supportNeeds.IsActive = false;
        (await _host.Reference(erin, s => s.UpdateAsync(supportNeeds.Id, Save(supportNeeds), default))).ErrorCode.Should().Be(ReferenceErrorCodes.InUse);

        // Renaming is fine, and a system list keeps its flag.
        relationship.IsActive = true;
        relationship.Name = "Family relationships";
        var renamed = await _host.Reference(erin, s => s.UpdateAsync(relationship.Id, Save(relationship), default));
        renamed.Success.Should().BeTrue(renamed.Message);
        renamed.Data!.IsSystem.Should().BeTrue();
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

    [Fact]
    public async Task A_portal_channel_needs_no_address_and_keeps_no_address_or_secret()
    {
        await _host.SeedAsync();
        var erin = await _host.ErinAsync();
        var bare = new ChannelDto { InstitutionCode = "SSU", ChannelType = ChannelType.Portal };
        var typed = new ChannelDto
        {
            InstitutionCode = "SSU", ChannelType = ChannelType.Portal, EndpointUrl = "http://example.org/claims", SecretName = "ssu-api-key", IsActive = false,
        };

        var first = await _host.Reference(erin, s => s.CreateAsync(Save(bare), default));
        var second = await _host.Reference(erin, s => s.CreateAsync(Save(typed), default));

        first.Success.Should().BeTrue(first.Message);
        first.Data!.EndpointUrl.Should().BeNull();
        second.Success.Should().BeTrue(second.Message);
        second.Data!.EndpointUrl.Should().BeNull();
        second.Data.SecretName.Should().BeNull();
    }

    private static SaveReferenceRequest<T> Save<T>(T item)
        where T : class =>
        new() { Item = item, Reason = Reason };

    private Task<Guid> ListIdAsync(string code) =>
        _host.Query(db => db.LookupCategories.Where(c => c.Code == code).Select(c => c.Id).SingleAsync());

    private static LookupCategoryDto Category(string code, string name) => new() { Code = code, Name = name, SortOrder = 50 };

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
