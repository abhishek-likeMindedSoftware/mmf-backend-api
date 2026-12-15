namespace MyMassFuture.Application.Interfaces.Services;

/// <summary>Renders a Published email template with its merge fields.</summary>
public interface IEmailComposer
{
    /// <summary>
    /// The Published template <paramref name="code"/> in <paramref name="language"/> (English when that language has
    /// none) with each <c>{{field}}</c> replaced. A missing template is a configuration error and throws.
    /// </summary>
    Task<EmailMessage> ComposeAsync(string code, string language, string to, IReadOnlyDictionary<string, string> fields, CancellationToken cancellationToken);
}
