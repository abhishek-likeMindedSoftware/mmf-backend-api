using System.Globalization;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Models.Merge;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.DocumentTemplates;

/// <summary>Document template codes (02-data-model.md section 9, DocumentTemplate).</summary>
public static class DocumentTemplateCodes
{
    public const string ClaimReceipt = "claim_receipt";
    public const string OfferLetter = "offer_letter";
    public const string WithdrawalConfirmation = "withdrawal_confirmation";

    public static readonly IReadOnlyList<string> All = [ClaimReceipt, OfferLetter, WithdrawalConfirmation];

    public static bool IsKnown(string? code) => code is not null && All.Contains(code, StringComparer.Ordinal);
}

/// <summary>
/// What a merge field reads: the student's data (null when there is none), the portal address, and the template's language,
/// which sets how dates and the fixed labels are written (English when the language has no labels of its own).
/// </summary>
public sealed record DocumentMergeContext(MergeSource? Source, string PortalUrl, string? Language = null);

/// <summary>
/// One allowed placeholder. <see cref="Value"/> reads it from the merge data and returns null when the data has none, for
/// example a claim number before the student has claimed; <see cref="Example"/> then shows the format instead.
/// </summary>
public sealed record DocumentMergeField(string Name, string Description, string Example, Func<DocumentMergeContext, string?> Value);

/// <summary>
/// The allowed <c>[placeholders]</c> of each template code (MASTER_PLAN.md section 10.1, "Documents and merge fields"), with
/// how each is filled. Before the student has a claim, the claim's college, program and term come from the offer the merge
/// data holds. Uploads are checked against these lists, and previews and the console's merge field panel use them.
/// </summary>
public static class DocumentMergeFields
{
    /// <summary>Money is always US dollars written the US way ("$10,000"); only its label follows the template's language.</summary>
    private static readonly CultureInfo MoneyCulture = CultureInfo.GetCultureInfo("en-US");

    /// <summary>The words and date format of one template language. Dates are always Eastern Time.</summary>
    private sealed record MergeLanguage(
        CultureInfo DateCulture,
        string DateTimeFormat,
        string Estimate,
        string SampleFigure,
        string NotOffered,
        string Undeclared,
        string Version,
        string OnCampus,
        string Commute,
        string Undecided,
        string DirectAdmission,
        string AdditionalStepRequired);

    private static readonly MergeLanguage English = new(
        CultureInfo.GetCultureInfo("en-US"), "MMMM d, yyyy 'at' h:mm tt 'ET'",
        Estimate: "estimate", SampleFigure: "sample figure", NotOffered: "Not offered", Undeclared: "Undeclared", Version: "version",
        OnCampus: "On campus", Commute: "Commute", Undecided: "Undecided",
        DirectAdmission: "Direct admission", AdditionalStepRequired: "Additional step required");

    private static readonly MergeLanguage Spanish = new(
        CultureInfo.GetCultureInfo("es-US"), "d 'de' MMMM 'de' yyyy, h:mm tt 'ET'",
        Estimate: "estimado", SampleFigure: "cifra de ejemplo", NotOffered: "No se ofrece", Undeclared: "Sin declarar", Version: "versión",
        OnCampus: "En el campus", Commute: "Desde casa", Undecided: "Sin decidir",
        DirectAdmission: "Admisión directa", AdditionalStepRequired: "Se requiere un paso adicional");

    /// <summary>The template languages with their own words; any other language uses English.</summary>
    private static readonly IReadOnlyDictionary<string, MergeLanguage> Languages =
        new Dictionary<string, MergeLanguage>(StringComparer.OrdinalIgnoreCase) { ["en"] = English, ["es"] = Spanish };

    private static readonly DocumentMergeField StudentFullName = new(
        "Student Full Name", "The student's full legal name from the DESE record.", "Alex Rivera", c => c.Source is { } s ? FullName(s) : null);

    private static readonly DocumentMergeField StudentPreferredName = new(
        "Student Preferred Name", "The name the student asked us to use, or the first name.", "Alex",
        c => c.Source is { } s ? s.PreferredName ?? s.FirstName : null);

    private static readonly DocumentMergeField MailingAddress = new(
        "Mailing Address", "The student's mailing address from the record, one line each: street, then city, state and ZIP code.",
        "12 Main Street\nSalem, MA 01970", c => c.Source is { } s ? AddressText(s.Address) : null);

    private static readonly DocumentMergeField SasidLast4 = new(
        "SASID Last 4", "The last 4 digits of the student's SASID.", "1234",
        c => c.Source is { Sasid.Length: >= 4 } s ? s.Sasid[^4..] : null);

    private static readonly DocumentMergeField ClaimNumber = new(
        "Claim Number", "The claim number, such as DA-2027-000123.", "DA-2027-000123", c => c.Source?.Claim?.ClaimNumber);

    private static readonly DocumentMergeField ClaimInstitution = new(
        "Institution", "The college of the claim.", "Salem State University", c => c.Source?.Claim?.Institution ?? c.Source?.Offer?.Institution);

    private static readonly DocumentMergeField ClaimProgram = new(
        "Program", "The program of the claim, or \"Undeclared\".", "Biology", c => ProgramOf(c.Source?.Claim?.Program, c.Source?.Claim is not null, c.Source?.Offer, c.Language));

    private static readonly DocumentMergeField ClaimTerm = new(
        "Term", "The term the claim is for.", "Fall 2027", c => c.Source?.Claim?.Term ?? c.Source?.Offer?.Term);

    private static readonly DocumentMergeField PortalLink = new(
        "Portal Link", "The address of the student portal.", "https://portal.example.org", c => c.PortalUrl);

    private static readonly DocumentMergeField OfferInstitution = new(
        "Institution", "The college that made the offer.", "Salem State University", c => c.Source?.Offer?.Institution);

    private static readonly DocumentMergeField OfferProgram = new(
        "Program", "The program of the offer, or \"Undeclared\".", "Biology", c => ProgramOf(null, false, c.Source?.Offer, c.Language));

    private static readonly DocumentMergeField OfferTerm = new(
        "Term", "The term the offer is for.", "Fall 2027", c => c.Source?.Offer?.Term);

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<DocumentMergeField>> ByCode =
        new Dictionary<string, IReadOnlyList<DocumentMergeField>>(StringComparer.Ordinal)
        {
            [DocumentTemplateCodes.ClaimReceipt] =
            [
                StudentFullName,
                MailingAddress,
                StudentPreferredName,
                SasidLast4,
                ClaimNumber,
                ClaimInstitution,
                ClaimProgram,
                ClaimTerm,
                new("Housing Interest", "On campus, Commute or Undecided, as chosen in the claim.", "On campus",
                    c => c.Source?.Claim?.HousingInterest is { } housing ? HousingText(housing, c.Language) : null),
                new("Submitted At ET", "When the claim was submitted, in Eastern Time.", "May 1, 2027 at 3:15 PM ET",
                    c => c.Source?.Claim?.SubmittedAt is { } at ? EasternText(at, c.Language) : null),
                new("Acknowledgments", "Each acknowledgment the student accepted, with its version, one per line.", "I plan to enroll. (version 1)",
                    c => c.Source is { Claim.Acknowledgments.Count: > 0 } s ? Lines(s, s.Claim!.Acknowledgments, c.Language) : null),
                new("Consents", "Each consent given, with its version, one per line.", "Share my profile with the college. (version 1)",
                    c => c.Source is { Claim.Consents.Count: > 0 } s ? Lines(s, s.Claim!.Consents, c.Language) : null),
                PortalLink,
            ],
            [DocumentTemplateCodes.OfferLetter] =
            [
                StudentFullName,
                MailingAddress,
                OfferInstitution,
                OfferProgram,
                OfferTerm,
                new("Offer Type", "Direct admission, or Additional step required.", "Direct admission",
                    c => c.Source?.Offer is { } offer ? OfferTypeText(offer.OfferType, c.Language) : null),
                new("Additional Step Note", "What the student still has to do, when the offer needs an additional step.", "Submit your final transcript.",
                    c => c.Source?.Offer is { } offer ? offer.AdditionalStepNote ?? string.Empty : null),
                Cost("Tuition", "Tuition", "$10,000 (estimate)", cost => cost.Tuition),
                Cost("Mandatory Fees", "Mandatory fees", "$1,500 (estimate)", cost => cost.MandatoryFees),
                Cost("Housing", "Housing, when the college offers it", "$9,000 (estimate)", cost => cost.Housing),
                Cost("Meals", "Meals, when the college offers them", "$5,000 (estimate)", cost => cost.Meals),
                Cost("Books and Supplies", "Books and supplies", "$1,200 (estimate)", cost => cost.BooksAndSupplies),
                Cost("Transportation", "Transportation", "$1,000 (estimate)", cost => cost.Transportation),
                Cost("Personal", "Personal expenses", "$1,500 (estimate)", cost => cost.Personal),
                Cost("Total Cost", "The total cost of attendance", "$29,200 (estimate)", cost => cost.TotalCost),
                Cost("Total Grants", "The total of grants and scholarships", "$12,000 (estimate)", cost => cost.TotalGrants),
                Cost("Estimated Net Cost", "The total cost minus grants and scholarships", "$17,200 (estimate)", cost => cost.EstimatedNetCost),
                new("Aid Lines", "Each grant, scholarship or loan with its amount, one per line.", "Federal Pell Grant: $7,000 (estimate)",
                    c => c.Source?.Offer is { Aid.Count: > 0 } offer ? AidLines(offer, c.Language) : null),
                new("Claim Deadline ET", "The last day to claim a spot for the term, in Eastern Time.", "May 1, 2027 at 11:59 PM ET",
                    c => c.Source?.Offer is { } offer ? EasternText(offer.ClaimDeadlineAt, c.Language) : null),
            ],
            [DocumentTemplateCodes.WithdrawalConfirmation] =
            [
                StudentFullName,
                MailingAddress,
                ClaimNumber,
                ClaimInstitution,
                new("Withdrawn At ET", "When the claim was withdrawn, in Eastern Time.", "May 20, 2027 at 10:00 AM ET",
                    c => c.Source?.Claim?.WithdrawnAt is { } at ? EasternText(at, c.Language) : null),
                new("Reason", "The reason given for withdrawing.", "Changed my plans", c => c.Source?.Claim?.WithdrawReason),
            ],
        };

    /// <summary>The allowed fields of a template code; empty for an unknown code.</summary>
    public static IReadOnlyList<DocumentMergeField> For(string code) => ByCode.TryGetValue(code, out var fields) ? fields : [];

    /// <summary>
    /// The value of every allowed placeholder of <paramref name="code"/>: from the merge data, or the field's example when the
    /// data has none. Keys are the placeholder names.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Values(string code, DocumentMergeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return For(code).ToDictionary(f => f.Name, f => f.Value(context) ?? f.Example, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The values for a real letter: a field the data has nothing for is left empty, never filled with its example.</summary>
    public static IReadOnlyDictionary<string, string> LetterValues(string code, DocumentMergeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return For(code).ToDictionary(f => f.Name, f => f.Value(context) ?? string.Empty, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The names in <paramref name="found"/> that <paramref name="code"/> does not allow, in alphabetical order.</summary>
    public static IReadOnlyList<string> Unknown(string code, IEnumerable<string> found)
    {
        var allowed = For(code).Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return found.Where(n => !allowed.Contains(n)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Whole dollars with the "estimate" or "sample figure" label every cost carries, in the template's language.</summary>
    public static string MoneyText(int dollars, bool isSampleFigure, string? language = null)
    {
        var words = LanguageOf(language);
        return $"{dollars.ToString("C0", MoneyCulture)} ({(isSampleFigure ? words.SampleFigure : words.Estimate)})";
    }

    /// <summary>
    /// A UTC instant as Eastern Time in the template's language: "May 1, 2027 at 3:15 PM ET", or in Spanish
    /// "1 de mayo de 2027, 3:15 p. m. ET".
    /// </summary>
    public static string EasternText(DateTime utc, string? language = null)
    {
        var words = LanguageOf(language);
        return EasternTime.FromUtc(utc).ToString(words.DateTimeFormat, words.DateCulture);
    }

    private static MergeLanguage LanguageOf(string? language) =>
        language is not null && Languages.TryGetValue(language, out var words) ? words : English;

    private static DocumentMergeField Cost(string name, string what, string example, Func<MergeCost, int?> amount) =>
        new(name, $"{what}, in whole dollars, labeled estimate or sample figure.", example,
            c => c.Source?.Offer?.Cost is { } cost
                ? (amount(cost) is { } dollars ? MoneyText(dollars, cost.IsSampleFigure, c.Language) : LanguageOf(c.Language).NotOffered)
                : null);

    /// <summary>The claim's program when there is a claim, otherwise the offer's; "Undeclared" when it has none.</summary>
    private static string? ProgramOf(string? claimProgram, bool hasClaim, MergeOffer? offer, string? language) =>
        hasClaim ? claimProgram ?? LanguageOf(language).Undeclared : offer is null ? null : offer.Program ?? LanguageOf(language).Undeclared;

    private static string FullName(MergeSource s) =>
        string.Join(' ', new[] { s.FirstName, s.MiddleName, s.LastName, s.Suffix }.Where(p => !string.IsNullOrWhiteSpace(p)));

    /// <summary>
    /// The address as it goes on an envelope: street lines, then "City, ST 01970". Blank parts are left out; null when the
    /// record has no address at all, so the letter shows nothing rather than a stray comma.
    /// </summary>
    internal static string? AddressText(MergeAddress address)
    {
        var place = string.Join(' ', new[] { address.State, address.PostalCode }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()));
        var lastLine = string.IsNullOrWhiteSpace(address.City) ? place : string.IsNullOrEmpty(place) ? address.City.Trim() : $"{address.City.Trim()}, {place}";
        var lines = new[] { address.Line1, address.Line2, lastLine }.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!.Trim()).ToList();
        return lines.Count == 0 ? null : string.Join('\n', lines);
    }

    /// <summary>The accepted wording with the claim's fields filled in, as the student read it.</summary>
    private static string Lines(MergeSource source, IEnumerable<MergeAcceptance> accepted, string? language)
    {
        var version = LanguageOf(language).Version;
        var claim = source.Claim!;
        var name = source.PreferredName ?? source.FirstName;
        return string.Join('\n', accepted.Select(a => $"{AgreementText.Merge(a.Text, name, claim.Institution, claim.Term, claim.ClaimNumber)} ({version} {a.Version})"));
    }

    /// <summary>Aid amounts carry the same label as the offer's costs.</summary>
    private static string AidLines(MergeOffer offer, string? language) =>
        string.Join('\n', offer.Aid.Select(a => $"{a.Name}: {MoneyText(a.Amount, offer.Cost?.IsSampleFigure ?? false, language)}"));

    private static string HousingText(HousingInterest housing, string? language)
    {
        var words = LanguageOf(language);
        return housing switch
        {
            HousingInterest.OnCampus => words.OnCampus,
            HousingInterest.Commute => words.Commute,
            _ => words.Undecided,
        };
    }

    private static string OfferTypeText(OfferType type, string? language)
    {
        var words = LanguageOf(language);
        return type == OfferType.AdditionalStepRequired ? words.AdditionalStepRequired : words.DirectAdmission;
    }
}
