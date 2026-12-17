using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.Reference;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs;
using MyMassFuture.Shared.DTOs.Common;
using MyMassFuture.Shared.DTOs.Content;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Content;

/// <inheritdoc cref="IContentService"/>
/// <remarks>
/// The version pattern of 02-data-model.md section 9: only a draft changes; one draft per key and language; publishing
/// retires the Published version of the same key and language in the same transaction. Claims keep the version each
/// student accepted (03-business-rules.md section 4), so publishing never touches past claims.
/// </remarks>
public sealed class ContentService : IContentService
{
    public const string ActionEdit = "Edit";
    public const string ActionNewVersion = "NewVersion";
    public const string ActionPublish = "Publish";
    public const string ActionTranslate = "Translate";
    public const string ActionRetire = "Retire";
    public const string AuditPublished = "Content.Published";
    public const string AuditCreated = "Content.Created";
    public const string AuditRetired = "Content.Retired";

    /// <summary>A new item's code: lowercase letters, digits and underscores, starting with a letter (the column holds 40).</summary>
    private static readonly Regex CodePattern = new("^[a-z][a-z0-9_]{2,39}$", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private const string NoEditor = "Only a Program Administrator can change content.";
    private const string DeadlineFormat = "MMMM d, yyyy";

    private static readonly IReadOnlyDictionary<string, IContentKind> Kinds = new IContentKind[]
    {
        new ContentBlockKind(), new AcknowledgmentKind(), new ConsentKind(), new EmailTemplateKind(),
    }.ToDictionary(k => k.Type, StringComparer.Ordinal);

    private readonly IReferenceDataRepository _data;
    private readonly IMergeSourceRepository _mergeSources;
    private readonly IGridQueryExecutor _query;
    private readonly IGridService _grid;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IAuditContext _auditContext;
    private readonly IClock _clock;
    private readonly AppLinkSettings _links;

    public ContentService(
        IReferenceDataRepository data,
        IMergeSourceRepository mergeSources,
        IGridQueryExecutor query,
        IGridService grid,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IAuditContext auditContext,
        IClock clock,
        IOptions<AppLinkSettings> links)
    {
        ArgumentNullException.ThrowIfNull(links);
        _data = data;
        _mergeSources = mergeSources;
        _query = query;
        _grid = grid;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _auditContext = auditContext;
        _clock = clock;
        _links = links.Value;
    }

    private ContentContext Context => new(_data, _query);

    public Task<ServiceResult<GridResult<ContentRowDto>>> GetPageAsync(string type, GridQuery query, CancellationToken cancellationToken) =>
        Read(type, out var kind) is { } failure
            ? Task.FromResult(ServiceResult<GridResult<ContentRowDto>>.FailedFrom(failure))
            : _grid.PageAsync(kind.Grid, kind.Rows(_data), query, cancellationToken);

    public Task<ServiceResult<IReadOnlyList<ColumnValueDto>>> GetValuesAsync(string type, GridValuesQuery query, CancellationToken cancellationToken) =>
        Read(type, out var kind) is { } failure
            ? Task.FromResult(ServiceResult<IReadOnlyList<ColumnValueDto>>.FailedFrom(failure))
            : _grid.ValuesAsync(kind.Grid, kind.Rows(_data), query, cancellationToken);

    public Task<ServiceResult<GridFile>> ExportAsync(string type, GridExportQuery query, CancellationToken cancellationToken) =>
        Read(type, out var kind) is { } failure
            ? Task.FromResult(ServiceResult<GridFile>.FailedFrom(failure))
            : _grid.ExportAsync(kind.Grid, kind.Rows(_data), query, cancellationToken);

    public async Task<ServiceResult<ContentDetailDto>> GetAsync(string type, Guid id, CancellationToken cancellationToken)
    {
        if (Read(type, out var kind) is { } failure)
        {
            return ServiceResult<ContentDetailDto>.FailedFrom(failure);
        }

        return await DetailAsync(kind, id, cancellationToken);
    }

    public async Task<ServiceResult<ContentDetailDto>> UpdateAsync(string type, Guid id, UpdateContentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Write(type, out var kind) is { } failure)
        {
            return ServiceResult<ContentDetailDto>.FailedFrom(failure);
        }

        var item = await kind.FindAsync(id, Context, cancellationToken);
        if (item is null)
        {
            return ServiceResult<ContentDetailDto>.NotFound();
        }

        if (item.Row.Status != PublishStatus.Draft)
        {
            return NotDraft("Only a draft can be changed. Create a new version first.");
        }

        var errors = kind.Validate(request);
        if (errors.Count > 0)
        {
            return ServiceResult<ContentDetailDto>.ValidationFailed(errors);
        }

        var proposed = new ContentFields(request.Body, request.Title, request.Subject, request.Page, request.IsRequired, request.AppliesTo, request.Under18Only, request.SortOrder);
        if (UnknownFields(kind, kind.Texts(proposed)) is { } unknown)
        {
            return ServiceResult<ContentDetailDto>.FailedFrom(unknown);
        }

        await kind.ApplyAsync(id, request, Context, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(kind, id, cancellationToken);
    }

    public async Task<ServiceResult<ContentDetailDto>> CreateAsync(string type, CreateContentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Write(type, out var kind) is { } failure)
        {
            return ServiceResult<ContentDetailDto>.FailedFrom(failure);
        }

        if (!kind.Creatable)
        {
            return ServiceResult<ContentDetailDto>.ValidationFailed(TypeError($"{kind.Plural} cannot be added here."));
        }

        var code = (request.Code ?? string.Empty).Trim();
        var body = request.Body ?? string.Empty;
        var errors = new Dictionary<string, string[]>(
            kind.Validate(new UpdateContentRequest(body, Subject: request.Subject, IsRequired: request.IsRequired ?? true, SortOrder: request.SortOrder)),
            StringComparer.Ordinal);
        if (kind.SystemCodes is { } systemCodes)
        {
            // Only a code the system sends: a template with any other code would never be used.
            if (!systemCodes.Any(c => string.Equals(c.Code, code, StringComparison.Ordinal)))
            {
                errors["code"] = ["Choose a template from the list."];
            }
        }
        else if (!CodePattern.IsMatch(code))
        {
            errors["code"] = ["Use 3 to 40 lowercase letters, digits or underscores, starting with a letter."];
        }

        var language = ContentLanguages.Default;
        if (kind.Translatable)
        {
            language = (request.Language ?? string.Empty).Trim().ToLowerInvariant();
            if (!(await LanguagesAsync(cancellationToken)).Contains(language, StringComparer.Ordinal))
            {
                errors["language"] = ["Choose a language from the list."];
            }
        }

        if (errors.Count > 0)
        {
            return ServiceResult<ContentDetailDto>.ValidationFailed(errors);
        }

        if (UnknownFields(kind, kind.Texts(new ContentFields(body, Subject: request.Subject))) is { } unknown)
        {
            return ServiceResult<ContentDetailDto>.FailedFrom(unknown);
        }

        if ((await kind.VersionsAsync(code, language, Context, cancellationToken)).Count > 0)
        {
            return ServiceResult<ContentDetailDto>.Conflict(
                ContentErrorCodes.KeyExists,
                kind.SystemCodes is null
                    ? "An item with this code already exists. Choose another code."
                    : "This template already exists in that language. Open it and create a new version instead.");
        }

        var id = await kind.CreateDraftAsync(request with { Code = code, Language = language }, Context, cancellationToken);
        var created = (await kind.TrackAsync(id, Context, cancellationToken))!;
        _auditContext.AddAction(AuditCreated, created.GetType().Name, id, "Code", newValue: kind.Translatable ? $"{code} ({language})" : code);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(kind, id, cancellationToken);
    }

    public async Task<ServiceResult<IReadOnlyList<ContentCodeDto>>> GetCodesAsync(string type, CancellationToken cancellationToken)
    {
        if (Read(type, out var kind) is { } failure)
        {
            return ServiceResult<IReadOnlyList<ContentCodeDto>>.FailedFrom(failure);
        }

        if (kind.SystemCodes is not { } codes)
        {
            return ServiceResult<IReadOnlyList<ContentCodeDto>>.ValidationFailed(TypeError($"{kind.Plural} have no fixed codes."));
        }

        // Every code and language that has a version, in one query.
        var existing = await _query.ToListAsync(kind.Rows(_data).Select(r => new { r.Key, r.Language }).Distinct(), cancellationToken);
        var languages = existing.ToLookup(e => e.Key, e => e.Language, StringComparer.Ordinal);
        return ServiceResult<IReadOnlyList<ContentCodeDto>>.Ok(codes
            .Select(c => new ContentCodeDto(c.Code, c.Description, languages[c.Code].Order(StringComparer.Ordinal).ToList()))
            .ToList());
    }

    public async Task<ServiceResult<ContentDetailDto>> RetireAsync(string type, Guid id, CancellationToken cancellationToken)
    {
        if (Write(type, out var kind) is { } failure)
        {
            return ServiceResult<ContentDetailDto>.FailedFrom(failure);
        }

        var item = await kind.FindAsync(id, Context, cancellationToken);
        if (item is null)
        {
            return ServiceResult<ContentDetailDto>.NotFound();
        }

        if (!kind.Retirable)
        {
            return ServiceResult<ContentDetailDto>.ValidationFailed(TypeError($"{kind.Plural} cannot be retired."));
        }

        if (item.Row.Status != PublishStatus.Published)
        {
            return ServiceResult<ContentDetailDto>.Conflict(ContentErrorCodes.NotPublished, "Only the live version can be retired.");
        }

        var entity = (await kind.TrackAsync(id, Context, cancellationToken))!;
        entity.Status = PublishStatus.Retired;
        _auditContext.AddAction(AuditRetired, entity.GetType().Name, entity.Id, nameof(VersionedContent.Version), newValue: entity.Version.ToString(CultureInfo.InvariantCulture));
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(kind, id, cancellationToken);
    }

    public async Task<ServiceResult<ContentDetailDto>> NewVersionAsync(string type, Guid id, CancellationToken cancellationToken)
    {
        if (Write(type, out var kind) is { } failure)
        {
            return ServiceResult<ContentDetailDto>.FailedFrom(failure);
        }

        var item = await kind.FindAsync(id, Context, cancellationToken);
        if (item is null)
        {
            return ServiceResult<ContentDetailDto>.NotFound();
        }

        var versions = await kind.VersionsAsync(item.Row.Key, item.Row.Language, Context, cancellationToken);
        if (versions.FirstOrDefault(v => v.Status == PublishStatus.Draft) is { } draft)
        {
            return ServiceResult<ContentDetailDto>.Conflict(
                ContentErrorCodes.DraftExists, $"A draft of this item already exists (version {draft.Version}).");
        }

        var created = await kind.AddDraftAsync(id, item.Row.Language, versions.Max(v => v.Version) + 1, Context, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(kind, created!.Value, cancellationToken);
    }

    public async Task<ServiceResult<ContentDetailDto>> PublishAsync(string type, Guid id, CancellationToken cancellationToken)
    {
        if (Write(type, out var kind) is { } failure)
        {
            return ServiceResult<ContentDetailDto>.FailedFrom(failure);
        }

        var item = await kind.FindAsync(id, Context, cancellationToken);
        if (item is null)
        {
            return ServiceResult<ContentDetailDto>.NotFound();
        }

        if (item.Row.Status != PublishStatus.Draft)
        {
            return NotDraft("Only a draft can be published.");
        }

        if (UnknownFields(kind, kind.Texts(item.Fields)) is { } unknown)
        {
            return ServiceResult<ContentDetailDto>.FailedFrom(unknown);
        }

        var versions = await kind.VersionsAsync(item.Row.Key, item.Row.Language, Context, cancellationToken);
        var previous = versions.Where(v => v.Status == PublishStatus.Published).Select(v => v.Id).ToList();
        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // The filtered unique index allows one Published version per key and language, so the old one is retired first.
            if (previous.Count > 0)
            {
                foreach (var previousId in previous)
                {
                    (await kind.TrackAsync(previousId, Context, ct))!.Status = PublishStatus.Retired;
                }

                await _unitOfWork.SaveChangesAsync(ct);
            }

            var entity = (await kind.TrackAsync(id, Context, ct))!;
            entity.Status = PublishStatus.Published;
            entity.PublishedAt = _clock.UtcNow;
            entity.PublishedByUserName = _currentUser.UserName;
            _auditContext.AddAction(AuditPublished, entity.GetType().Name, entity.Id, nameof(VersionedContent.Version), newValue: entity.Version.ToString(CultureInfo.InvariantCulture));
            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);
        return await DetailAsync(kind, id, cancellationToken);
    }

    public async Task<ServiceResult<ContentDetailDto>> TranslateAsync(
        string type, Guid id, TranslateContentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Write(type, out var kind) is { } failure)
        {
            return ServiceResult<ContentDetailDto>.FailedFrom(failure);
        }

        var item = await kind.FindAsync(id, Context, cancellationToken);
        if (item is null)
        {
            return ServiceResult<ContentDetailDto>.NotFound();
        }

        if (!kind.Translatable)
        {
            return ServiceResult<ContentDetailDto>.ValidationFailed(LanguageError(NotTranslatable(kind)));
        }

        var language = (request.Language ?? string.Empty).Trim().ToLowerInvariant();
        if (!(await LanguagesAsync(cancellationToken)).Contains(language, StringComparer.Ordinal))
        {
            return ServiceResult<ContentDetailDto>.ValidationFailed(LanguageError("Choose a language from the list."));
        }

        if ((await kind.LanguagesAsync(item.Row.Key, Context, cancellationToken)).Contains(language, StringComparer.Ordinal))
        {
            return ServiceResult<ContentDetailDto>.Conflict(ContentErrorCodes.TranslationExists, "This item already exists in that language.");
        }

        var created = await kind.AddDraftAsync(id, language, 1, Context, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return await DetailAsync(kind, created!.Value, cancellationToken);
    }

    public async Task<ServiceResult<ContentPreviewDto>> PreviewAsync(ContentPreviewRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Read(request.Type ?? string.Empty, out var kind) is { } failure)
        {
            return ServiceResult<ContentPreviewDto>.FailedFrom(failure);
        }

        var body = request.Body ?? string.Empty;
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (body.Length > ContentKind<ContentBlock>.BodyMaxLength)
        {
            errors["body"] = [$"Use {ContentKind<ContentBlock>.BodyMaxLength:N0} characters or fewer."];
        }

        var language = (request.Language ?? string.Empty).Trim().ToLowerInvariant();
        if (!(await LanguagesAsync(cancellationToken)).Contains(language, StringComparer.Ordinal))
        {
            errors["language"] = ["Choose a language from the list."];
        }

        if (errors.Count > 0)
        {
            return ServiceResult<ContentPreviewDto>.ValidationFailed(errors);
        }

        var subject = kind.Format == ContentFormats.Html ? request.Subject ?? string.Empty : null;
        if (UnknownFields(kind, [subject, body]) is { } unknown)
        {
            return ServiceResult<ContentPreviewDto>.FailedFrom(unknown);
        }

        var values = await SampleValuesAsync(cancellationToken);
        return ServiceResult<ContentPreviewDto>.Ok(ContentRenderer.Render(kind.Format, body, subject, values));
    }

    /// <summary>
    /// The preview persona's merge field values (<see cref="PreviewPersona"/>): her active claim, or else her offer, gives the
    /// college, program, term and deadline. A value she does not have stays out, and the preview shows the field's name instead.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, string>> SampleValuesAsync(CancellationToken cancellationToken)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [EmailMergeFields.PortalLink] = _links.PortalUrl,
            [EmailMergeFields.ActionLink] = _links.PortalUrl,
        };

        var source = await _mergeSources.GetPreviewSourceAsync(cancellationToken);
        if (source is null)
        {
            return values;
        }

        values[EmailMergeFields.PreferredName] = source.PreferredName ?? source.FirstName;
        values[EmailMergeFields.DisplayName] = $"{source.FirstName} {source.LastName}";

        var claim = source.Claim is { IsActive: true } active ? active : null;
        var institution = claim?.Institution ?? source.Offer?.Institution;
        if (institution is null)
        {
            return values;
        }

        values[EmailMergeFields.Institution] = institution;
        values[MergeFields.Term] = claim?.Term ?? source.Offer!.Term;
        if ((claim is null ? source.Offer!.Program : claim.Program) is { } program)
        {
            values[EmailMergeFields.Program] = program;
        }

        if (claim is not null)
        {
            values[EmailMergeFields.ClaimNumber] = claim.ClaimNumber;
        }

        // The offer is the claimed one when there is a claim, so its term deadline is the claim's.
        if (source.Offer is { } offer)
        {
            values[EmailMergeFields.Deadline] = EasternTime.FromUtc(offer.ClaimDeadlineAt).ToString(DeadlineFormat, CultureInfo.InvariantCulture);
        }

        return values;
    }

    private async Task<ServiceResult<ContentDetailDto>> DetailAsync(IContentKind kind, Guid id, CancellationToken cancellationToken)
    {
        var item = await kind.FindAsync(id, Context, cancellationToken);
        if (item is null)
        {
            return ServiceResult<ContentDetailDto>.NotFound();
        }

        var row = item.Row;
        var versions = await kind.VersionsAsync(row.Key, row.Language, Context, cancellationToken);
        var itemLanguages = await kind.LanguagesAsync(row.Key, Context, cancellationToken);
        IReadOnlyList<string> allLanguages = kind.Translatable ? await LanguagesAsync(cancellationToken) : [];
        var fields = item.Fields;
        return ServiceResult<ContentDetailDto>.Ok(new ContentDetailDto
        {
            Id = row.Id,
            Key = row.Key,
            Language = row.Language,
            Version = row.Version,
            Status = row.Status,
            Title = row.Title,
            PublishedAt = row.PublishedAt,
            PublishedBy = row.PublishedBy,
            UpdatedAt = row.UpdatedAt,
            Format = kind.Format,
            Body = fields.Body,
            Subject = fields.Subject,
            Page = fields.Page,
            IsRequired = fields.IsRequired,
            SortOrder = fields.SortOrder,
            AppliesTo = fields.AppliesTo,
            Under18Only = fields.Under18Only,
            MergeFields = kind.AllowedFields,
            OtherLanguages = kind.Translatable ? itemLanguages.Where(l => l != row.Language).Order(StringComparer.Ordinal).ToList() : [],
            Actions = Actions(kind, row, versions, allLanguages.Except(itemLanguages, StringComparer.Ordinal).Any()),
        });
    }

    private IReadOnlyList<ActionStateDto> Actions(IContentKind kind, ContentRowDto row, IReadOnlyList<ContentVersionState> versions, bool languageLeft)
    {
        var editor = ConsoleCaller.IsAdministrator(_currentUser);
        var isDraft = row.Status == PublishStatus.Draft;
        var draft = versions.FirstOrDefault(v => v.Status == PublishStatus.Draft);
        string? Why(string? otherwise) => editor ? otherwise : NoEditor;
        var translateWhy = !kind.Translatable ? NotTranslatable(kind) : languageLeft ? null : "This item already exists in every language.";
        var retireWhy = !kind.Retirable ? $"{kind.Plural} cannot be retired." : row.Status == PublishStatus.Published ? null : "Only the live version can be retired.";
        return
        [
            new(ActionEdit, editor && isDraft, Why(isDraft ? null : "Only a draft can be changed. Create a new version first.")),
            new(ActionNewVersion, editor && draft is null, Why(draft is null ? null : $"Version {draft.Version} is already a draft.")),
            new(ActionPublish, editor && isDraft, Why(isDraft ? null : "Only a draft can be published.")),
            new(ActionTranslate, editor && translateWhy is null, Why(translateWhy)),
            new(ActionRetire, editor && retireWhy is null, Why(retireWhy)),
        ];
    }

    /// <summary>The active codes of the Language lookup list (the five portal languages).</summary>
    private async Task<IReadOnlyList<string>> LanguagesAsync(CancellationToken cancellationToken) =>
        await _query.ToListAsync(
            _data.Query<LookupValue>()
                .Where(v => v.LookupCategory.Code == LookupCategories.Language && v.IsActive)
                .OrderBy(v => v.SortOrder)
                .Select(v => v.Code),
            cancellationToken);

    private static ServiceResult? UnknownFields(IContentKind kind, IReadOnlyList<string?> texts)
    {
        var unknown = MergeFields.Unknown(kind.AllowedFields, [.. texts]);
        return unknown.Count == 0
            ? null
            : ServiceResult<object>.Invalid(
                ContentErrorCodes.MergeFieldUnknown,
                $"The text uses a merge field that does not exist: {string.Join(", ", unknown.Select(f => $"{{{{{f}}}}}"))}.",
                new { fields = unknown });
    }

    private static string NotTranslatable(IContentKind kind) => $"{kind.Plural} have one language. Students see them in English.";

    private static Dictionary<string, string[]> TypeError(string message) => new(StringComparer.Ordinal) { ["type"] = [message] };

    private static Dictionary<string, string[]> LanguageError(string message) => new(StringComparer.Ordinal) { ["language"] = [message] };

    private static ServiceResult<ContentDetailDto> NotDraft(string message) => ServiceResult<ContentDetailDto>.Conflict(ContentErrorCodes.NotDraft, message);

    /// <summary>The kind for a read: any DHE staff (403 otherwise); an unknown type is 404.</summary>
    private ServiceResult? Read(string type, out IContentKind kind) =>
        Resolve(type, out kind) ?? (ConsoleCaller.IsStaff(_currentUser) ? null : ServiceResult.Forbidden());

    /// <summary>The kind for a change: Program and Super Administrators only.</summary>
    private ServiceResult? Write(string type, out IContentKind kind) =>
        Resolve(type, out kind) ?? (ConsoleCaller.IsAdministrator(_currentUser) ? null : ServiceResult.Forbidden());

    private static ServiceResult? Resolve(string type, out IContentKind kind)
    {
        if (Kinds.TryGetValue(type ?? string.Empty, out var found))
        {
            kind = found;
            return null;
        }

        kind = null!;
        return ServiceResult.NotFound();
    }
}
