using MyMassFuture.Application.Models.Content;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Published content: email templates now; content blocks and document templates join in B13.</summary>
public interface IContentRepository
{
    /// <summary>The Published version of the email template <paramref name="code"/> in <paramref name="language"/>, if any.</summary>
    Task<EmailTemplateView?> GetPublishedEmailTemplateAsync(string code, string language, CancellationToken cancellationToken);
}
