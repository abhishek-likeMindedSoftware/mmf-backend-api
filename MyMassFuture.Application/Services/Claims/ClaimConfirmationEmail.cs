using System.Globalization;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Services.Claims;

/// <summary>
/// The claim confirmation email (<see cref="EmailTemplateCodes.ClaimConfirmation"/>), the same for the student's Confirmation page and
/// for staff who resend it from Student 360. Needs the claim's college, program and term loaded.
/// </summary>
internal static class ClaimConfirmationEmail
{
    private const string UndecidedProgram = "Undecided";
    private const string DateFormat = "MMMM d, yyyy";

    /// <summary>Added to the email's link so the portal knows the student came from the email (ticks the welcome-email task).</summary>
    public const string EmailLinkQuery = "from=email";

    /// <summary>The address it goes to: the claim's contact email, else the student's.</summary>
    public static string To(Claim claim, Student student) => claim.ContactEmail ?? student.Email ?? string.Empty;

    public static async Task<EmailMessage> ComposeAsync(IEmailComposer composer, Claim claim, Student student, string portalUrl, CancellationToken cancellationToken)
    {
        var fields = new Dictionary<string, string>
        {
            [EmailMergeFields.PreferredName] = student.PreferredName ?? student.FirstName,
            [EmailMergeFields.Institution] = claim.Institution.Name,
            [EmailMergeFields.Program] = ClaimPrograms.Names(claim) ?? UndecidedProgram,
            [EmailMergeFields.ClaimNumber] = claim.ClaimNumber,
            [EmailMergeFields.PortalLink] = $"{portalUrl.TrimEnd('/')}/portal/claim/{claim.ClaimNumber}/confirmation?{EmailLinkQuery}",
            [EmailMergeFields.Deadline] = claim.Term.ClaimDeadlineAt.ToString(DateFormat, CultureInfo.InvariantCulture),
        };
        var message = await composer.ComposeAsync(EmailTemplateCodes.ClaimConfirmation, student.PreferredLanguage, To(claim, student), fields, cancellationToken);
        return message with { StudentId = student.Id };
    }
}
