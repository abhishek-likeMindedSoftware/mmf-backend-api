using System.Linq.Expressions;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Core.Entities;
using MyMassFuture.Core.Models;
using MyMassFuture.Shared.DTOs.Content;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Content;

// The four console content types (DHE_CONSOLE_PLAN.md section 8.3 "Content and rules", 02-data-model.md section 9). Each
// kind knows its entity, grid, fields and format; the rules (draft only, one draft, translations, merge fields,
// publish) live in ContentService.

/// <summary>What a kind needs to read and write: queries run through <see cref="Query"/>, so EF Core stays out of this layer.</summary>
internal sealed record ContentContext(IReferenceDataRepository Data, IGridQueryExecutor Query);

/// <summary>The editable fields of one version; null where the type does not have the field.</summary>
internal sealed record ContentFields(
    string Body,
    string? Title = null,
    string? Subject = null,
    string? Page = null,
    bool? IsRequired = null,
    ConsentParty? AppliesTo = null,
    bool? Under18Only = null,
    int? SortOrder = null);

/// <summary>One version, read without tracking.</summary>
internal sealed record ContentSnapshot(ContentRowDto Row, ContentFields Fields);

/// <summary>A version's number and status, for the one-draft and publish rules.</summary>
internal sealed record ContentVersionState(Guid Id, int Version, PublishStatus Status);

/// <summary>One content type as the service sees it.</summary>
internal interface IContentKind
{
    /// <summary>The route segment (<see cref="ContentTypes"/>).</summary>
    string Type { get; }

    /// <summary><see cref="ContentFormats"/>.</summary>
    string Format { get; }

    /// <summary>Whether the type has a language, so a version can be translated (content blocks and email templates).</summary>
    bool Translatable { get; }

    /// <summary>"Acknowledgments", for messages.</summary>
    string Plural { get; }

    /// <summary>Whether DHE can add a new item of the type (acknowledgments and email templates).</summary>
    bool Creatable { get; }

    /// <summary>
    /// The only codes a new item may use, because the system sends them (email templates); null when DHE chooses the code
    /// (acknowledgments).
    /// </summary>
    IReadOnlyList<SystemTemplateCode>? SystemCodes { get; }

    /// <summary>Whether DHE can take the Published version out of use without a replacement (acknowledgments only).</summary>
    bool Retirable { get; }

    /// <summary>Adds the first Draft (version 1) of a new item; the caller has checked the code and fields and saves.</summary>
    Task<Guid> CreateDraftAsync(CreateContentRequest request, ContentContext context, CancellationToken cancellationToken);

    IReadOnlyList<string> AllowedFields { get; }

    GridDefinition<ContentRowDto, ContentRowDto> Grid { get; }

    IQueryable<ContentRowDto> Rows(IReferenceDataRepository data);

    Task<ContentSnapshot?> FindAsync(Guid id, ContentContext context, CancellationToken cancellationToken);

    /// <summary>Every version of the key in the language (acknowledgments and consents: every version of the code).</summary>
    Task<IReadOnlyList<ContentVersionState>> VersionsAsync(string key, string language, ContentContext context, CancellationToken cancellationToken);

    /// <summary>The distinct languages the key has a version in.</summary>
    Task<IReadOnlyList<string>> LanguagesAsync(string key, ContentContext context, CancellationToken cancellationToken);

    /// <summary>The field errors of a draft change, keyed by request field; empty when it is valid.</summary>
    IReadOnlyDictionary<string, string[]> Validate(UpdateContentRequest request);

    /// <summary>The texts that may hold merge fields.</summary>
    IReadOnlyList<string?> Texts(ContentFields fields);

    /// <summary>Copies a valid change onto the tracked version; false when it no longer exists.</summary>
    Task<bool> ApplyAsync(Guid id, UpdateContentRequest request, ContentContext context, CancellationToken cancellationToken);

    /// <summary>Adds a Draft copy of <paramref name="sourceId"/> as <paramref name="version"/> in <paramref name="language"/>; the caller saves.</summary>
    Task<Guid?> AddDraftAsync(Guid sourceId, string language, int version, ContentContext context, CancellationToken cancellationToken);

    /// <summary>Loads the tracked version for a status change; null when it no longer exists.</summary>
    Task<VersionedContent?> TrackAsync(Guid id, ContentContext context, CancellationToken cancellationToken);
}

/// <summary>The shared reads and writes; a kind supplies its projection, matching and fields.</summary>
internal abstract class ContentKind<TEntity> : IContentKind
    where TEntity : VersionedContent, new()
{
    public const int TitleMaxLength = 150;
    public const int SubjectMaxLength = 200;
    public const int PageMaxLength = 40;
    public const int BodyMaxLength = 20_000;

    public abstract string Type { get; }

    public abstract string Format { get; }

    public virtual bool Translatable => false;

    public virtual bool Creatable => false;

    public virtual IReadOnlyList<SystemTemplateCode>? SystemCodes => null;

    public virtual bool Retirable => false;

    public abstract string Plural { get; }

    public virtual Task<Guid> CreateDraftAsync(CreateContentRequest request, ContentContext context, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"{Plural} cannot be created in the console.");

    public virtual IReadOnlyList<string> AllowedFields => MergeFields.Student;

    public GridDefinition<ContentRowDto, ContentRowDto> Grid => _grid ??= ContentGrid.For(Type);

    private GridDefinition<ContentRowDto, ContentRowDto>? _grid;

    /// <summary>The entity as a grid row, in one SQL projection the grid composes on.</summary>
    protected abstract Expression<Func<TEntity, ContentRowDto>> Projection { get; }

    /// <summary>The versions of the key (and, for translatable kinds, the language).</summary>
    protected abstract IQueryable<TEntity> SameItem(IQueryable<TEntity> query, string key, string language);

    /// <summary>The languages the key has; acknowledgments and consents have English only.</summary>
    protected virtual IQueryable<string>? Languages(IQueryable<TEntity> query, string key) => null;

    protected abstract Expression<Func<TEntity, ContentFields>> FieldsProjection { get; }

    protected abstract void Apply(TEntity entity, UpdateContentRequest request);

    /// <summary>Copies the item's identity and fields (not the version state) onto a new draft.</summary>
    protected abstract void CopyTo(TEntity source, TEntity draft, string language);

    public IQueryable<ContentRowDto> Rows(IReferenceDataRepository data) => data.Query<TEntity>().Select(Projection);

    public async Task<ContentSnapshot?> FindAsync(Guid id, ContentContext context, CancellationToken cancellationToken)
    {
        var query = context.Data.Query<TEntity>().Where(e => e.Id == id);
        var rows = await context.Query.ToListAsync(query.Select(Projection).Take(1), cancellationToken);
        if (rows.Count == 0)
        {
            return null;
        }

        var fields = await context.Query.ToListAsync(query.Select(FieldsProjection).Take(1), cancellationToken);
        return new ContentSnapshot(rows[0], fields[0]);
    }

    public async Task<IReadOnlyList<ContentVersionState>> VersionsAsync(
        string key, string language, ContentContext context, CancellationToken cancellationToken) =>
        await context.Query.ToListAsync(
            SameItem(context.Data.Query<TEntity>(), key, language).Select(e => new ContentVersionState(e.Id, e.Version, e.Status)),
            cancellationToken);

    public async Task<IReadOnlyList<string>> LanguagesAsync(string key, ContentContext context, CancellationToken cancellationToken) =>
        Languages(context.Data.Query<TEntity>(), key) is { } languages
            ? await context.Query.ToListAsync(languages.Distinct(), cancellationToken)
            : [ContentLanguages.Default];

    public virtual IReadOnlyDictionary<string, string[]> Validate(UpdateContentRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var body = request.Body?.Trim() ?? string.Empty;
        if (body.Length == 0 || body.Length > BodyMaxLength)
        {
            errors["body"] = [$"Enter the text, {BodyMaxLength:N0} characters or fewer."];
        }

        ValidateFields(request, errors);
        return errors;
    }

    /// <summary>The type's own field checks.</summary>
    protected virtual void ValidateFields(UpdateContentRequest request, Dictionary<string, string[]> errors)
    {
    }

    public virtual IReadOnlyList<string?> Texts(ContentFields fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return [fields.Title, fields.Subject, fields.Body];
    }

    public async Task<bool> ApplyAsync(Guid id, UpdateContentRequest request, ContentContext context, CancellationToken cancellationToken)
    {
        var entity = await context.Data.FindAsync<TEntity>(id, cancellationToken);
        if (entity is null)
        {
            return false;
        }

        Apply(entity, request);
        return true;
    }

    public async Task<Guid?> AddDraftAsync(Guid sourceId, string language, int version, ContentContext context, CancellationToken cancellationToken)
    {
        var source = await context.Data.FindAsync<TEntity>(sourceId, cancellationToken);
        if (source is null)
        {
            return null;
        }

        var draft = new TEntity { Id = Guid.NewGuid(), Version = version, Status = PublishStatus.Draft };
        CopyTo(source, draft, language);
        context.Data.Add(draft);
        return draft.Id;
    }

    public async Task<VersionedContent?> TrackAsync(Guid id, ContentContext context, CancellationToken cancellationToken) =>
        await context.Data.FindAsync<TEntity>(id, cancellationToken);

    protected static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    protected static void Required(Dictionary<string, string[]> errors, string field, string? value, int maxLength, string label)
    {
        var text = value?.Trim() ?? string.Empty;
        if (text.Length == 0 || text.Length > maxLength)
        {
            errors[field] = [$"Enter the {label}, {maxLength} characters or fewer."];
        }
    }
}

/// <summary>Languages of content. A language with no Published version falls back to English (02-data-model.md section 9).</summary>
internal static class ContentLanguages
{
    public const string Default = "en";
}

/// <summary>The content grid: the same columns for every type, one grid name per type for exports and audit rows.</summary>
internal static class ContentGrid
{
    public static GridDefinition<ContentRowDto, ContentRowDto> For(string type) =>
        new GridDefinition<ContentRowDto, ContentRowDto>($"content-{type}", r => r.Id, r => r)
            .Field("key", "Key", r => r.Key)
            .Field("language", "Language", r => r.Language)
            .Field("version", "Version", r => r.Version)
            .Field("status", "Status", r => r.Status)
            .Field("title", "Title", r => r.Title)
            .Field("publishedAt", "Published", r => r.PublishedAt)
            .Field("publishedBy", "Published by", r => r.PublishedBy)
            .Field("updatedAt", "Updated", r => r.UpdatedAt)
            .Search(r => r.Key, r => r.Title)
            .SortBy("key")
            .SortBy("language")
            .SortBy("version", descending: true);
}

internal sealed class ContentBlockKind : ContentKind<ContentBlock>
{
    public override string Type => ContentTypes.Blocks;

    public override string Format => ContentFormats.Markdown;

    public override bool Translatable => true;

    public override string Plural => "Content blocks";

    protected override Expression<Func<ContentBlock, ContentRowDto>> Projection => b => new ContentRowDto
    {
        Id = b.Id,
        Key = b.Key,
        Language = b.Language,
        Version = b.Version,
        Status = b.Status,
        Title = b.Title,
        PublishedAt = b.PublishedAt,
        PublishedBy = b.PublishedByUserName,
        UpdatedAt = b.UpdatedAt ?? b.CreatedAt,
    };

    protected override Expression<Func<ContentBlock, ContentFields>> FieldsProjection =>
        b => new ContentFields(b.BodyMarkdown, b.Title, null, b.Page, null, null, null, null);

    protected override IQueryable<ContentBlock> SameItem(IQueryable<ContentBlock> query, string key, string language) =>
        query.Where(b => b.Key == key && b.Language == language);

    protected override IQueryable<string> Languages(IQueryable<ContentBlock> query, string key) =>
        query.Where(b => b.Key == key).Select(b => b.Language);

    protected override void ValidateFields(UpdateContentRequest request, Dictionary<string, string[]> errors)
    {
        if (request.Title?.Trim().Length > TitleMaxLength)
        {
            errors["title"] = [$"Use {TitleMaxLength} characters or fewer for the title."];
        }

        Required(errors, "page", request.Page, PageMaxLength, "page");
    }

    protected override void Apply(ContentBlock entity, UpdateContentRequest request)
    {
        entity.Title = Clean(request.Title);
        entity.Page = request.Page!.Trim();
        entity.BodyMarkdown = request.Body.Trim();
    }

    protected override void CopyTo(ContentBlock source, ContentBlock draft, string language)
    {
        draft.Key = source.Key;
        draft.Language = language;
        draft.Page = source.Page;
        draft.Title = source.Title;
        draft.BodyMarkdown = source.BodyMarkdown;
    }
}

internal sealed class AcknowledgmentKind : ContentKind<AcknowledgmentTemplate>
{
    public const int SortOrderMax = 1000;

    public override string Type => ContentTypes.Acknowledgments;

    public override string Format => ContentFormats.Text;

    public override string Plural => "Acknowledgments";

    protected override Expression<Func<AcknowledgmentTemplate, ContentRowDto>> Projection => a => new ContentRowDto
    {
        Id = a.Id,
        Key = a.Code,
        Language = ContentLanguages.Default,
        Version = a.Version,
        Status = a.Status,
        Title = a.Text,
        PublishedAt = a.PublishedAt,
        PublishedBy = a.PublishedByUserName,
        UpdatedAt = a.UpdatedAt ?? a.CreatedAt,
    };

    protected override Expression<Func<AcknowledgmentTemplate, ContentFields>> FieldsProjection =>
        a => new ContentFields(a.Text, null, null, null, a.IsRequired, null, null, a.SortOrder);

    public override bool Creatable => true;

    public override bool Retirable => true;

    public override async Task<Guid> CreateDraftAsync(CreateContentRequest request, ContentContext context, CancellationToken cancellationToken)
    {
        var draft = new AcknowledgmentTemplate
        {
            Id = Guid.NewGuid(),
            Version = 1,
            Status = PublishStatus.Draft,
            Code = request.Code,
            Text = request.Body.Trim(),
            IsRequired = request.IsRequired ?? true,
            SortOrder = request.SortOrder ?? await NextSortOrderAsync(context, cancellationToken),
        };
        context.Data.Add(draft);
        return draft.Id;
    }

    /// <summary>One after the highest position in use, so a new acknowledgment comes last until DHE moves it.</summary>
    private static async Task<int> NextSortOrderAsync(ContentContext context, CancellationToken cancellationToken)
    {
        var highest = await context.Query.ToListAsync(
            context.Data.Query<AcknowledgmentTemplate>().OrderByDescending(a => a.SortOrder).Select(a => a.SortOrder).Take(1),
            cancellationToken);
        return highest.Count == 0 ? 1 : highest[0] + 1;
    }

    protected override IQueryable<AcknowledgmentTemplate> SameItem(IQueryable<AcknowledgmentTemplate> query, string key, string language) =>
        query.Where(a => a.Code == key);

    protected override void ValidateFields(UpdateContentRequest request, Dictionary<string, string[]> errors)
    {
        if (request.IsRequired is null)
        {
            errors["isRequired"] = ["Choose whether students must accept it."];
        }

        if (request.SortOrder is < 0 or > SortOrderMax)
        {
            errors["sortOrder"] = [$"Enter a position from 0 to {SortOrderMax:N0}."];
        }
    }

    public override IReadOnlyList<string?> Texts(ContentFields fields) => [fields.Body];

    protected override void Apply(AcknowledgmentTemplate entity, UpdateContentRequest request)
    {
        entity.Text = request.Body.Trim();
        entity.IsRequired = request.IsRequired!.Value;
        if (request.SortOrder is { } sortOrder)
        {
            entity.SortOrder = sortOrder;
        }
    }

    protected override void CopyTo(AcknowledgmentTemplate source, AcknowledgmentTemplate draft, string language)
    {
        draft.Code = source.Code;
        draft.Text = source.Text;
        draft.IsRequired = source.IsRequired;
        draft.SortOrder = source.SortOrder;
    }
}

internal sealed class ConsentKind : ContentKind<ConsentTemplate>
{
    public override string Type => ContentTypes.Consents;

    public override string Format => ContentFormats.Text;

    public override string Plural => "Consents";

    protected override Expression<Func<ConsentTemplate, ContentRowDto>> Projection => c => new ContentRowDto
    {
        Id = c.Id,
        Key = c.Code,
        Language = ContentLanguages.Default,
        Version = c.Version,
        Status = c.Status,
        Title = c.Text,
        PublishedAt = c.PublishedAt,
        PublishedBy = c.PublishedByUserName,
        UpdatedAt = c.UpdatedAt ?? c.CreatedAt,
    };

    protected override Expression<Func<ConsentTemplate, ContentFields>> FieldsProjection =>
        c => new ContentFields(c.Text, null, null, null, null, c.AppliesTo, c.Under18Only, null);

    protected override IQueryable<ConsentTemplate> SameItem(IQueryable<ConsentTemplate> query, string key, string language) =>
        query.Where(c => c.Code == key);

    protected override void ValidateFields(UpdateContentRequest request, Dictionary<string, string[]> errors)
    {
        if (request.AppliesTo is not { } party || !Enum.IsDefined(party))
        {
            errors["appliesTo"] = ["Choose who gives the consent."];
        }

        if (request.Under18Only is null)
        {
            errors["under18Only"] = ["Choose whether it is only for students under 18."];
        }
    }

    public override IReadOnlyList<string?> Texts(ContentFields fields) => [fields.Body];

    protected override void Apply(ConsentTemplate entity, UpdateContentRequest request)
    {
        entity.Text = request.Body.Trim();
        entity.AppliesTo = request.AppliesTo!.Value;
        entity.Under18Only = request.Under18Only!.Value;
    }

    protected override void CopyTo(ConsentTemplate source, ConsentTemplate draft, string language)
    {
        draft.Code = source.Code;
        draft.Text = source.Text;
        draft.AppliesTo = source.AppliesTo;
        draft.Under18Only = source.Under18Only;
    }
}

internal sealed class EmailTemplateKind : ContentKind<EmailTemplate>
{
    public override string Type => ContentTypes.EmailTemplates;

    public override string Format => ContentFormats.Html;

    public override bool Translatable => true;

    public override string Plural => "Email templates";

    public override IReadOnlyList<string> AllowedFields => MergeFields.Email;

    public override bool Creatable => true;

    public override IReadOnlyList<SystemTemplateCode> SystemCodes => EmailTemplateCodes.All;

    public override Task<Guid> CreateDraftAsync(CreateContentRequest request, ContentContext context, CancellationToken cancellationToken)
    {
        var draft = new EmailTemplate
        {
            Id = Guid.NewGuid(),
            Version = 1,
            Status = PublishStatus.Draft,
            Code = request.Code,
            Language = request.Language!,
            Subject = request.Subject!.Trim(),
            BodyHtml = request.Body.Trim(),
        };
        context.Data.Add(draft);
        return Task.FromResult(draft.Id);
    }

    protected override Expression<Func<EmailTemplate, ContentRowDto>> Projection => e => new ContentRowDto
    {
        Id = e.Id,
        Key = e.Code,
        Language = e.Language,
        Version = e.Version,
        Status = e.Status,
        Title = e.Subject,
        PublishedAt = e.PublishedAt,
        PublishedBy = e.PublishedByUserName,
        UpdatedAt = e.UpdatedAt ?? e.CreatedAt,
    };

    protected override Expression<Func<EmailTemplate, ContentFields>> FieldsProjection =>
        e => new ContentFields(e.BodyHtml, null, e.Subject, null, null, null, null, null);

    protected override IQueryable<EmailTemplate> SameItem(IQueryable<EmailTemplate> query, string key, string language) =>
        query.Where(e => e.Code == key && e.Language == language);

    protected override IQueryable<string> Languages(IQueryable<EmailTemplate> query, string key) =>
        query.Where(e => e.Code == key).Select(e => e.Language);

    protected override void ValidateFields(UpdateContentRequest request, Dictionary<string, string[]> errors) =>
        Required(errors, "subject", request.Subject, SubjectMaxLength, "subject");

    protected override void Apply(EmailTemplate entity, UpdateContentRequest request)
    {
        entity.Subject = request.Subject!.Trim();
        entity.BodyHtml = request.Body.Trim();
    }

    protected override void CopyTo(EmailTemplate source, EmailTemplate draft, string language)
    {
        draft.Code = source.Code;
        draft.Language = language;
        draft.Subject = source.Subject;
        draft.BodyHtml = source.BodyHtml;
    }
}
