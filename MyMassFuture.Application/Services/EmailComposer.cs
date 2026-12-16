using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Interfaces.Services;

namespace MyMassFuture.Application.Services;

/// <inheritdoc cref="IEmailComposer"/>
public sealed class EmailComposer : IEmailComposer
{
    public const string DefaultLanguage = "en";

    private readonly IContentRepository _content;

    public EmailComposer(IContentRepository content)
    {
        _content = content;
    }

    public async Task<EmailMessage> ComposeAsync(
        string code, string language, string to, IReadOnlyDictionary<string, string> fields, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(to);
        ArgumentNullException.ThrowIfNull(fields);

        var template = await _content.GetPublishedEmailTemplateAsync(code, language, cancellationToken)
            ?? (language == DefaultLanguage ? null : await _content.GetPublishedEmailTemplateAsync(code, DefaultLanguage, cancellationToken))
            ?? throw new InvalidOperationException($"No Published email template '{code}' in '{language}' or '{DefaultLanguage}'.");

        // The body is HTML, so values are encoded there; the subject is plain text.
        var subject = MergeFields.Render(template.Subject, fields, htmlEncode: false);
        var body = MergeFields.Render(template.BodyHtml, fields, htmlEncode: true);

        return new EmailMessage(to, subject, body, code);
    }
}
