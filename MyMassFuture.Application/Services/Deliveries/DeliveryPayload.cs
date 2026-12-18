using System.Collections;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyMassFuture.Application.Models.Deliveries;
using MyMassFuture.Application.Services.Profiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Deliveries;

/// <summary>
/// The enrollment intent record, payload version 1.0 (03-business-rules.md section 6): what DHE sends a college for a
/// claim or its withdrawal. Built once when the delivery is queued; every attempt sends the same JSON.
/// </summary>
public static class DeliveryPayload
{
    public const string Version = "1.0";
    public const string ClaimAction = "claim";
    public const string WithdrawAction = "withdraw";

    /// <summary>The <c>type</c> of a repeatable section in <c>profileAnswers</c> and <c>claimAnswers</c>.</summary>
    public const string SectionType = "Section";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary><c>claim</c> or <c>withdraw</c>, as the payload and the console write it.</summary>
    public static string ActionName(DeliveryAction action) => action == DeliveryAction.Withdraw ? WithdrawAction : ClaimAction;

    public static string Serialize(DeliveryPayloadModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return JsonSerializer.Serialize(model, Json);
    }

    /// <summary>The student columns of the record, from the student's row.</summary>
    public static DeliveryPayloadStudent Student(DeliveryStudentView s, string? claimEmail, string? claimMobilePhone) => new(
        s.Sasid, s.FirstName, s.LastName, s.PreferredName, s.DateOfBirth, claimEmail ?? s.Email, claimMobilePhone ?? s.MobilePhone,
        new DeliveryPayloadAddress(s.AddressLine1, s.AddressLine2, s.City, s.State, s.PostalCode),
        new DeliveryPayloadHighSchool(s.HighSchoolCode, s.HighSchoolName),
        s.GraduationYear);

    /// <summary>
    /// The dynamic answers of a built form (bound fields are already in <c>student</c>): questions delivered to colleges,
    /// visible under the current rules and answered, with English labels and the choices' display text; repeatable sections
    /// as <c>entries</c>. A snapshot: later profile edits never change what the college received.
    /// </summary>
    internal static IReadOnlyList<DeliveryPayloadAnswer> Answers(ProfileFormModel model)
    {
        var answers = new List<DeliveryPayloadAnswer>();
        foreach (var top in model.Sections)
        {
            if (!ProfileRuleEvaluator.IsVisible(top.Rules, model.Facts)) continue;
            foreach (var section in top.SubSections.Where(s => ProfileRuleEvaluator.IsVisible(s.Rules, model.Facts)).Prepend(top))
            {
                if (section.Section.IsRepeatable)
                {
                    var entries = (section.Entries ?? [])
                        .Select(entry => section.Questions
                            .Where(q => Deliverable(q) && ProfileRuleEvaluator.IsVisible(q.Rules, entry.Facts))
                            .Select(q => Answer(q, entry.Values.GetValueOrDefault(q.ValueKey)))
                            .OfType<DeliveryPayloadAnswer>()
                            .ToList())
                        .Where(entry => entry.Count > 0)
                        .Select(entry => (IReadOnlyList<DeliveryPayloadAnswer>)entry)
                        .ToList();
                    if (entries.Count > 0)
                    {
                        answers.Add(new DeliveryPayloadAnswer(section.Section.SectionKey, section.Section.Title, SectionType, null, null, entries));
                    }

                    continue;
                }

                answers.AddRange(section.Questions
                    .Where(q => Deliverable(q) && ProfileRuleEvaluator.IsVisible(q.Rules, model.Facts))
                    .Select(q => Answer(q, q.Value))
                    .OfType<DeliveryPayloadAnswer>());
            }
        }

        return answers;
    }

    /// <summary>Answered by a person, not bound to a DESE or system column, and meant for the college.</summary>
    private static bool Deliverable(ProfileFormQuestion q) =>
        q.Question.IncludeInDelivery && q.Source.IncludeInDelivery && q.Source.BoundFieldPolicyId is null
        && ProfileTemplateProblems.IsAnswerable(q.FieldType);

    private static DeliveryPayloadAnswer? Answer(ProfileFormQuestion q, object? value)
    {
        if (!ProfileRuleEvaluator.IsFilled(value)) return null;
        return new DeliveryPayloadAnswer(q.Question.QuestionKey, q.Question.Label, q.FieldType.ToString(), value, DisplayValue(q, value), null);
    }

    /// <summary>The choices' labels for choice answers; null for everything else (the value speaks for itself).</summary>
    private static string? DisplayValue(ProfileFormQuestion q, object? value)
    {
        if (q.Choices is not { Count: > 0 } choices) return null;
        string Label(string code) => choices.FirstOrDefault(c => string.Equals(c.Code, code, StringComparison.Ordinal))?.Label ?? code;
        return value switch
        {
            string code => Label(code),
            IEnumerable list => string.Join(", ", list.Cast<object?>().Select(item => Label(Convert.ToString(item, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty))),
            _ => null,
        };
    }
}

/// <summary>Payload v1.0, serialized in camelCase with enums as text.</summary>
public sealed record DeliveryPayloadModel(
    string PayloadVersion,
    string Action,
    string ClaimNumber,
    DateTime? SubmittedAt,
    string Term,
    string InstitutionCode,
    string? ProgramCode,
    IReadOnlyList<string> ProgramCodes,
    DeliveryPayloadStudent Student,
    HousingInterest? HousingInterest,
    string? CommunicationLanguage,
    IReadOnlyList<DeliveryPayloadAcknowledgment> Acknowledgments,
    IReadOnlyList<DeliveryPayloadConsent> Consents,
    IReadOnlyList<DeliveryPayloadAnswer> ProfileAnswers,
    IReadOnlyList<DeliveryPayloadAnswer> ClaimAnswers);

public sealed record DeliveryPayloadStudent(
    string Sasid,
    string FirstName,
    string LastName,
    string? PreferredName,
    DateOnly DateOfBirth,
    string? Email,
    string? MobilePhone,
    DeliveryPayloadAddress Address,
    DeliveryPayloadHighSchool HighSchool,
    int GraduationYear);

public sealed record DeliveryPayloadAddress(string Line1, string? Line2, string City, string State, string PostalCode);

public sealed record DeliveryPayloadHighSchool(string DeseOrgCode, string Name);

public sealed record DeliveryPayloadAcknowledgment(string Code, int Version);

public sealed record DeliveryPayloadConsent(string Code, int Version, ConsentParty GrantedBy);

/// <summary>One dynamic answer, or a repeatable section (<c>type</c> Section) with its <c>entries</c>.</summary>
public sealed record DeliveryPayloadAnswer(
    string Key,
    string Label,
    string Type,
    object? Value,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DisplayValue,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<IReadOnlyList<DeliveryPayloadAnswer>>? Entries);
