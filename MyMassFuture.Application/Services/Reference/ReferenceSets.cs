using System.Linq.Expressions;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Reference;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Reference;

// The seven Reference Data sets (DHE_CONSOLE_PLAN.md section 8.3). There is no delete: rows are deactivated.

/// <summary>Claims that still hold a spot (the statuses the active-claim index covers).</summary>
internal static class ActiveClaims
{
    public static readonly Expression<Func<Claim, bool>> Only = c =>
        c.Status == ClaimStatus.Draft || c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.Delivered || c.Status == ClaimStatus.Acknowledged;
}

internal sealed class InstitutionSet : ReferenceSet<Institution, InstitutionDto>
{
    public override string Key => "institutions";

    public override GridDefinition<InstitutionDto, InstitutionDto> Grid { get; } =
        new GridDefinition<InstitutionDto, InstitutionDto>("institutions", i => i.Id, i => i)
            .Field("code", "Code", i => i.Code)
            .Field("name", "Name", i => i.Name)
            .Field("shortName", "Short name", i => i.ShortName)
            .Field("segment", "Segment", i => i.Segment)
            .Field("region", "Region", i => i.Region)
            .Field("city", "City", i => i.City)
            .Field("housingAvailable", "Housing", i => i.HousingAvailable)
            .Field("isParticipating", "Participating", i => i.IsParticipating)
            .Field("isActive", "Active", i => i.IsActive)
            .Search(i => i.Code, i => i.Name, i => i.ShortName, i => i.City)
            .SortBy("name");

    protected override Expression<Func<Institution, InstitutionDto>> Projection => i => new InstitutionDto
    {
        Id = i.Id,
        Code = i.Code,
        Name = i.Name,
        ShortName = i.ShortName,
        Slug = i.Slug,
        Segment = i.Segment,
        Region = i.Region,
        City = i.City,
        Latitude = i.Latitude,
        Longitude = i.Longitude,
        HousingAvailable = i.HousingAvailable,
        IsParticipating = i.IsParticipating,
        IsActive = i.IsActive,
        WebsiteUrl = i.WebsiteUrl,
        AdmissionsEmail = i.AdmissionsEmail,
        AdmissionsPhone = i.AdmissionsPhone,
        Overview = i.Overview,
        Highlights = i.Highlights,
        UndergraduateEnrollment = i.UndergraduateEnrollment,
    };

    protected override async Task<ServiceResult?> ApplyAsync(
        Institution entity, InstitutionDto item, bool isNew, ReferenceSaveContext context, CancellationToken cancellationToken)
    {
        var code = item.Code.Trim();
        var slug = item.Slug.Trim();
        if (!isNew && code != entity.Code)
        {
            return Field("code", CodeFixedMessage);
        }

        if (isNew && await TakenAsync(context, entity.Id, i => i.Code == code, cancellationToken))
        {
            return Duplicate("Another college already uses that code.");
        }

        if (await TakenAsync(context, entity.Id, i => i.Slug == slug, cancellationToken))
        {
            return Duplicate("Another college already uses that web address name.");
        }

        if (!isNew && entity.IsActive && !item.IsActive &&
            await context.Query.CountAsync(context.Data.Query<Claim>().Where(ActiveClaims.Only).Where(c => c.InstitutionId == entity.Id), cancellationToken) > 0)
        {
            return InUse("Students have claimed a spot at this college. It stays active until those claims are withdrawn.");
        }

        entity.Code = code;
        entity.Name = item.Name.Trim();
        entity.ShortName = item.ShortName.Trim();
        entity.Slug = slug;
        entity.Segment = item.Segment;
        entity.Region = item.Region;
        entity.City = item.City.Trim();
        entity.Latitude = item.Latitude;
        entity.Longitude = item.Longitude;
        entity.HousingAvailable = item.HousingAvailable;
        entity.IsParticipating = item.IsParticipating;
        entity.IsActive = item.IsActive;
        entity.WebsiteUrl = Clean(item.WebsiteUrl);
        entity.AdmissionsEmail = Clean(item.AdmissionsEmail);
        entity.AdmissionsPhone = Clean(item.AdmissionsPhone);
        entity.Overview = Clean(item.Overview);
        entity.Highlights = Clean(item.Highlights);
        entity.UndergraduateEnrollment = item.UndergraduateEnrollment;
        return null;
    }
}

internal sealed class ProgramSet : ReferenceSet<Program, ProgramRefDto>
{
    public override string Key => "programs";

    public override GridDefinition<ProgramRefDto, ProgramRefDto> Grid { get; } =
        new GridDefinition<ProgramRefDto, ProgramRefDto>("programs", p => p.Id, p => p)
            .Field("institutionCode", "College", p => p.InstitutionCode)
            .Field("code", "Code", p => p.Code)
            .Field("name", "Name", p => p.Name)
            .Field("credential", "Credential", p => p.Credential)
            .Field("interestAreaCode", "Interest area", p => p.InterestAreaCode)
            .Field("directAdmissionEligible", "Direct admission", p => p.DirectAdmissionEligible)
            .Field("isActive", "Active", p => p.IsActive)
            .Search(p => p.InstitutionCode, p => p.Code, p => p.Name)
            .SortBy("institutionCode")
            .SortBy("name");

    protected override Expression<Func<Program, ProgramRefDto>> Projection => p => new ProgramRefDto
    {
        Id = p.Id,
        InstitutionCode = p.Institution.Code,
        Code = p.Code,
        Name = p.Name,
        Credential = p.Credential,
        InterestAreaCode = p.InterestArea.Code,
        DirectAdmissionEligible = p.DirectAdmissionEligible,
        IsActive = p.IsActive,
    };

    protected override async Task<ServiceResult?> ApplyAsync(
        Program entity, ProgramRefDto item, bool isNew, ReferenceSaveContext context, CancellationToken cancellationToken)
    {
        var code = item.Code.Trim();
        var institutionCode = item.InstitutionCode.Trim();
        var institutionId = await FindIdAsync<Institution>(context, i => i.Code == institutionCode, cancellationToken);
        if (institutionId is null)
        {
            return Field("institutionCode", "Choose a college from the list.");
        }

        if (!isNew && (code != entity.Code || institutionId != entity.InstitutionId))
        {
            return Field("code", "The college and code cannot change once the program is created. Add a new program instead.");
        }

        var interestAreaCode = item.InterestAreaCode.Trim();
        var interestAreaId = await FindIdAsync<InterestArea>(context, a => a.Code == interestAreaCode, cancellationToken);
        if (interestAreaId is null)
        {
            return Field("interestAreaCode", "Choose an interest area from the list.");
        }

        if (isNew && await TakenAsync(context, entity.Id, p => p.InstitutionId == institutionId && p.Code == code, cancellationToken))
        {
            return Duplicate("This college already has a program with that code.");
        }

        if (!isNew && entity.IsActive && !item.IsActive &&
            await context.Query.CountAsync(context.Data.Query<Claim>().Where(ActiveClaims.Only).Where(c => c.ProgramId == entity.Id), cancellationToken) > 0)
        {
            return InUse("Students have claimed a spot in this program. It stays active until those claims are withdrawn.");
        }

        entity.InstitutionId = institutionId.Value;
        entity.Code = code;
        entity.Name = item.Name.Trim();
        entity.Credential = item.Credential;
        entity.InterestAreaId = interestAreaId.Value;
        entity.DirectAdmissionEligible = item.DirectAdmissionEligible;
        entity.IsActive = item.IsActive;
        return null;
    }
}

internal sealed class TermSet : ReferenceSet<Term, TermDetailDto>
{
    public override string Key => "terms";

    public override GridDefinition<TermDetailDto, TermDetailDto> Grid { get; } =
        new GridDefinition<TermDetailDto, TermDetailDto>("terms", t => t.Id, t => t)
            .Field("code", "Code", t => t.Code)
            .Field("name", "Name", t => t.Name)
            .Field("startDate", "Starts", t => t.StartDate)
            .Field("claimWindowOpensAt", "Claims open", t => t.ClaimWindowOpensAt)
            .Field("claimDeadlineAt", "Claim deadline", t => t.ClaimDeadlineAt)
            .Field("changeSelectionDeadlineAt", "Change deadline", t => t.ChangeSelectionDeadlineAt)
            .Field("isCurrent", "Current", t => t.IsCurrent)
            .Search(t => t.Code, t => t.Name)
            .SortBy("startDate", descending: true);

    protected override Expression<Func<Term, TermDetailDto>> Projection => t => new TermDetailDto
    {
        Id = t.Id,
        Code = t.Code,
        Name = t.Name,
        StartDate = t.StartDate,
        ClaimWindowOpensAt = t.ClaimWindowOpensAt,
        ClaimDeadlineAt = t.ClaimDeadlineAt,
        ChangeSelectionDeadlineAt = t.ChangeSelectionDeadlineAt,
        IsCurrent = t.IsCurrent,
    };

    protected override async Task<ServiceResult?> ApplyAsync(
        Term entity, TermDetailDto item, bool isNew, ReferenceSaveContext context, CancellationToken cancellationToken)
    {
        var code = item.Code.Trim();
        if (!isNew && code != entity.Code)
        {
            return Field("code", CodeFixedMessage);
        }

        if (isNew && await TakenAsync(context, entity.Id, t => t.Code == code, cancellationToken))
        {
            return Duplicate("Another term already uses that code.");
        }

        var opens = Utc(item.ClaimWindowOpensAt);
        var deadline = Utc(item.ClaimDeadlineAt);
        DateTime? change = item.ChangeSelectionDeadlineAt is { } value ? Utc(value) : null;
        if (deadline <= opens)
        {
            return Field("claimDeadlineAt", "The claim deadline must be after claims open.");
        }

        if (change is not null && change <= opens)
        {
            return Field("changeSelectionDeadlineAt", "The change deadline must be after claims open.");
        }

        if (!isNew && entity.IsCurrent && !item.IsCurrent)
        {
            return InUse("This is the current term. Make another term current instead.");
        }

        if (item.IsCurrent && !entity.IsCurrent)
        {
            // Only one current term (filtered unique index UX_Terms_Current): the old one is cleared and saved first.
            var currentId = await FindIdAsync<Term>(context, t => t.IsCurrent, cancellationToken);
            if (currentId is { } previousId && await context.Data.FindAsync<Term>(previousId, cancellationToken) is { } previous)
            {
                previous.IsCurrent = false;
                await context.SaveAsync(cancellationToken);
            }
        }

        entity.Code = code;
        entity.Name = item.Name.Trim();
        entity.StartDate = item.StartDate;
        entity.ClaimWindowOpensAt = opens;
        entity.ClaimDeadlineAt = deadline;
        entity.ChangeSelectionDeadlineAt = change;
        entity.IsCurrent = item.IsCurrent;
        return null;
    }
}

internal sealed class HighSchoolSet : ReferenceSet<HighSchool, HighSchoolDto>
{
    public override string Key => "high-schools";

    public override GridDefinition<HighSchoolDto, HighSchoolDto> Grid { get; } =
        new GridDefinition<HighSchoolDto, HighSchoolDto>("high-schools", h => h.Id, h => h)
            .Field("deseOrgCode", "DESE code", h => h.DeseOrgCode)
            .Field("name", "Name", h => h.Name)
            .Field("district", "District", h => h.District)
            .Field("city", "City", h => h.City)
            .Field("isActive", "Active", h => h.IsActive)
            .Search(h => h.DeseOrgCode, h => h.Name, h => h.District, h => h.City)
            .SortBy("name");

    protected override Expression<Func<HighSchool, HighSchoolDto>> Projection => h => new HighSchoolDto
    {
        Id = h.Id,
        DeseOrgCode = h.DeseOrgCode,
        Name = h.Name,
        District = h.District,
        City = h.City,
        IsActive = h.IsActive,
    };

    protected override async Task<ServiceResult?> ApplyAsync(
        HighSchool entity, HighSchoolDto item, bool isNew, ReferenceSaveContext context, CancellationToken cancellationToken)
    {
        var code = item.DeseOrgCode.Trim();
        if (!isNew && code != entity.DeseOrgCode)
        {
            return Field("deseOrgCode", CodeFixedMessage);
        }

        if (isNew && await TakenAsync(context, entity.Id, h => h.DeseOrgCode == code, cancellationToken))
        {
            return Duplicate("Another high school already uses that DESE code.");
        }

        entity.DeseOrgCode = code;
        entity.Name = item.Name.Trim();
        entity.District = item.District.Trim();
        entity.City = item.City.Trim();
        entity.IsActive = item.IsActive;
        return null;
    }
}

internal sealed class InterestAreaSet : ReferenceSet<InterestArea, InterestAreaDto>
{
    public override string Key => "interest-areas";

    public override GridDefinition<InterestAreaDto, InterestAreaDto> Grid { get; } =
        new GridDefinition<InterestAreaDto, InterestAreaDto>("interest-areas", a => a.Id, a => a)
            .Field("code", "Code", a => a.Code)
            .Field("name", "Name", a => a.Name)
            .Field("sortOrder", "Order", a => a.SortOrder)
            .Search(a => a.Code, a => a.Name)
            .SortBy("sortOrder")
            .SortBy("name");

    protected override Expression<Func<InterestArea, InterestAreaDto>> Projection => a => new InterestAreaDto
    {
        Id = a.Id,
        Code = a.Code,
        Name = a.Name,
        SortOrder = a.SortOrder,
    };

    protected override async Task<ServiceResult?> ApplyAsync(
        InterestArea entity, InterestAreaDto item, bool isNew, ReferenceSaveContext context, CancellationToken cancellationToken)
    {
        var code = item.Code.Trim();
        if (!isNew && code != entity.Code)
        {
            return Field("code", CodeFixedMessage);
        }

        if (isNew && await TakenAsync(context, entity.Id, a => a.Code == code, cancellationToken))
        {
            return Duplicate("Another interest area already uses that code.");
        }

        entity.Code = code;
        entity.Name = item.Name.Trim();
        entity.SortOrder = item.SortOrder;
        return null;
    }
}

internal sealed class LookupValueSet : ReferenceSet<LookupValue, LookupValueDto>
{
    public override string Key => "lookups";

    public override GridDefinition<LookupValueDto, LookupValueDto> Grid { get; } =
        new GridDefinition<LookupValueDto, LookupValueDto>("lookups", v => v.Id, v => v)
            .Field("category", "List", v => v.Category)
            .Field("code", "Code", v => v.Code)
            .Field("label", "Label", v => v.Label)
            .Field("sortOrder", "Order", v => v.SortOrder)
            .Field("isActive", "Active", v => v.IsActive)
            .Search(v => v.Category, v => v.Code, v => v.Label)
            .SortBy("category")
            .SortBy("sortOrder");

    protected override Expression<Func<LookupValue, LookupValueDto>> Projection => v => new LookupValueDto
    {
        Id = v.Id,
        Category = v.Category,
        Code = v.Code,
        Label = v.Label,
        SortOrder = v.SortOrder,
        IsActive = v.IsActive,
    };

    protected override async Task<ServiceResult?> ApplyAsync(
        LookupValue entity, LookupValueDto item, bool isNew, ReferenceSaveContext context, CancellationToken cancellationToken)
    {
        var category = item.Category.Trim();
        var code = item.Code.Trim();
        if (!LookupCategories.IsKnown(category))
        {
            return Field("category", "Choose a list from the list of lists.");
        }

        if (!isNew && (category != entity.Category || code != entity.Code))
        {
            return Field("code", "The list and code cannot change once the value is created, because answers keep the code. Add a new value instead.");
        }

        if (isNew && await TakenAsync(context, entity.Id, v => v.Category == category && v.Code == code, cancellationToken))
        {
            return Duplicate("This list already has a value with that code.");
        }

        entity.Category = category;
        entity.Code = code;
        entity.Label = item.Label.Trim();
        entity.SortOrder = item.SortOrder;
        entity.IsActive = item.IsActive;
        return null;
    }
}

internal sealed class ChannelSet : ReferenceSet<InstitutionChannel, ChannelDto>
{
    private const string Https = "https";
    private const string Sftp = "sftp";

    public override string Key => "channels";

    public override GridDefinition<ChannelDto, ChannelDto> Grid { get; } =
        new GridDefinition<ChannelDto, ChannelDto>("channels", c => c.Id, c => c)
            .Field("institutionCode", "College", c => c.InstitutionCode)
            .Field("channelType", "Type", c => c.ChannelType)
            .Field("endpointUrl", "Endpoint", c => c.EndpointUrl)
            .Field("secretName", "Secret name", c => c.SecretName)
            .Field("payloadVersion", "Payload version", c => c.PayloadVersion)
            .Field("isActive", "Active", c => c.IsActive)
            .Search(c => c.InstitutionCode, c => c.EndpointUrl, c => c.SecretName)
            .SortBy("institutionCode");

    protected override Expression<Func<InstitutionChannel, ChannelDto>> Projection => c => new ChannelDto
    {
        Id = c.Id,
        InstitutionCode = c.Institution.Code,
        ChannelType = c.ChannelType,
        EndpointUrl = c.EndpointUrl,
        SecretName = c.SecretName,
        PayloadVersion = c.PayloadVersion,
        IsActive = c.IsActive,
    };

    protected override async Task<ServiceResult?> ApplyAsync(
        InstitutionChannel entity, ChannelDto item, bool isNew, ReferenceSaveContext context, CancellationToken cancellationToken)
    {
        var institutionCode = item.InstitutionCode.Trim();
        var institutionId = await FindIdAsync<Institution>(context, i => i.Code == institutionCode, cancellationToken);
        if (institutionId is null)
        {
            return Field("institutionCode", "Choose a college from the list.");
        }

        if (!isNew && institutionId != entity.InstitutionId)
        {
            return Field("institutionCode", "The college cannot change. Add a channel for the other college instead.");
        }

        var endpoint = Clean(item.EndpointUrl);
        var scheme = item.ChannelType == ChannelType.Sftp ? Sftp : Https;
        if (endpoint is null || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != scheme)
        {
            return Field("endpointUrl", $"Enter the full {scheme}:// address.");
        }

        if (item.IsActive && await TakenAsync(context, entity.Id, c => c.InstitutionId == institutionId && c.IsActive, cancellationToken))
        {
            return Duplicate("This college already has an active channel. Deactivate it first.");
        }

        entity.InstitutionId = institutionId.Value;
        entity.ChannelType = item.ChannelType;
        entity.EndpointUrl = endpoint;
        entity.SecretName = Clean(item.SecretName);
        entity.PayloadVersion = item.PayloadVersion.Trim();
        entity.IsActive = item.IsActive;
        return null;
    }
}
