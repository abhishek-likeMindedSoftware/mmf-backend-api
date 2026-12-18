using System.Globalization;
using MyMassFuture.Application.Common;
using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Services.Claims;

/// <summary>
/// The wording of a claim acknowledgment or consent with the claim's merge fields filled in. One place, so the student's claim,
/// the guardian's consent page, the console and the claim letters all show the same sentence. A field with no value stays as written.
/// </summary>
internal static class AgreementText
{
    private const string GraduationYear = "graduation_year";

    /// <param name="text">The template wording.</param>
    /// <param name="claim">The claim; its <see cref="Claim.Term"/> must be loaded.</param>
    /// <param name="student">The claim's student.</param>
    /// <param name="institution">The college name to show (full or short, as the screen uses it).</param>
    public static string Merge(string text, Claim claim, Student student, string institution) =>
        Merge(text, student.PreferredName ?? student.FirstName, institution, claim.Term.Name, claim.ClaimNumber, student.GraduationYear);

    /// <summary>The same, from values already read (the letter merge source).</summary>
    public static string Merge(string text, string preferredName, string institution, string term, string claimNumber, int? graduationYear = null)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [EmailMergeFields.PreferredName] = preferredName,
            [EmailMergeFields.Institution] = institution,
            [EmailMergeFields.ClaimNumber] = claimNumber,
            [MergeFields.Term] = term,
        };
        if (graduationYear is { } year) values[GraduationYear] = year.ToString(CultureInfo.InvariantCulture);
        return MergeFields.Render(text, values, htmlEncode: false, missing: name => $"{{{{{name}}}}}");
    }
}
