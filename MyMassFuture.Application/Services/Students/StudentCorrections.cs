using System.Globalization;
using System.Text.RegularExpressions;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.Constants;

namespace MyMassFuture.Application.Services.Students;

/// <summary>
/// The school record fields a student may ask DHE to correct (03-business-rules.md section 2): their names and labels, the
/// value the request snapshots, and writing an approved value back to the record. One place for the portal request
/// (<c>ProfileService</c>) and the console review (<c>CorrectionService</c>).
/// </summary>
public static partial class StudentCorrections
{
    public const string FirstName = nameof(Student.FirstName);
    public const string MiddleName = nameof(Student.MiddleName);
    public const string LastName = nameof(Student.LastName);
    public const string DateOfBirth = nameof(Student.DateOfBirth);
    public const string HighSchool = nameof(Student.HighSchool);
    public const string GraduationYear = nameof(Student.GraduationYear);
    public const string Address = "Address";

    /// <summary>Column limits (StudentConfiguration).</summary>
    public const int NameMax = 60;
    public const int AddressLineMax = 120;
    public const int CityMax = 80;

    /// <summary>How far a corrected graduation year may be from this year.</summary>
    public const int GraduationYearsBack = 5;
    public const int GraduationYearsAhead = 6;

    private const string DateFormat = "yyyy-MM-dd";
    private static readonly string[] DateFormats = [DateFormat, "M/d/yyyy", "MM/dd/yyyy"];

    public static readonly IReadOnlyList<string> Fields = [FirstName, MiddleName, LastName, DateOfBirth, HighSchool, GraduationYear, Address];

    /// <summary>The field's stored name for <paramref name="name"/> in any letter case, or null when it cannot be corrected.</summary>
    public static string? Find(string? name) => Fields.FirstOrDefault(f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The field as staff and students read it, such as "Legal last name"; an unknown field shows as stored.</summary>
    public static string Label(string field) => field switch
    {
        FirstName => "Legal first name",
        MiddleName => "Middle name",
        LastName => "Legal last name",
        DateOfBirth => "Date of birth",
        HighSchool => "High school",
        GraduationYear => "Graduation year",
        Address => "Address",
        _ => field,
    };

    /// <summary>The label inside a sentence ("your legal last name").</summary>
    public static string Words(string field) => Label(field).ToLowerInvariant();

    /// <summary>The value on the record now, as the request keeps it (the high school needs <see cref="Student.HighSchool"/> loaded).</summary>
    public static string CurrentValue(Student student, string field) => field switch
    {
        FirstName => student.FirstName,
        MiddleName => student.MiddleName ?? string.Empty,
        LastName => student.LastName,
        DateOfBirth => student.DateOfBirth.ToString(DateFormat, CultureInfo.InvariantCulture),
        HighSchool => student.HighSchool?.Name ?? string.Empty,
        GraduationYear => student.GraduationYear.ToString(CultureInfo.InvariantCulture),
        Address => FormatAddress(student.AddressLine1, student.AddressLine2, student.City, student.State, student.PostalCode),
        _ => string.Empty,
    };

    /// <summary>"12 Elm St, Apt 2, Salem, MA 01970": the parts that are filled in, comma separated, state and ZIP last.</summary>
    public static string FormatAddress(string? line1, string? line2, string? city, string? state, string? postalCode) =>
        string.Join(", ", new[] { line1?.Trim(), line2?.Trim(), city?.Trim(), $"{state?.Trim()} {postalCode?.Trim()}".Trim() }
            .Where(p => !string.IsNullOrEmpty(p)));

    /// <summary>
    /// Writes an approved value to the record. <paramref name="highSchoolId"/> is the school the service found for a
    /// HighSchool request. Returns null when the value was written, otherwise what is wrong with it (nothing is changed).
    /// </summary>
    public static string? Apply(Student student, string field, string requested, Guid? highSchoolId, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(student);
        var value = requested.Trim();
        switch (field)
        {
            case FirstName or MiddleName or LastName:
                if (value.Length is 0 or > NameMax)
                {
                    return $"A name must be 1 to {NameMax} characters.";
                }

                if (field == FirstName) student.FirstName = value;
                else if (field == LastName) student.LastName = value;
                else student.MiddleName = value;
                return null;

            case DateOfBirth:
                if (!DateOnly.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var birth) || birth >= today)
                {
                    return "The requested date of birth is not a date in the past (use yyyy-mm-dd or mm/dd/yyyy).";
                }

                student.DateOfBirth = birth;
                return null;

            case GraduationYear:
                if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var year)
                    || year < today.Year - GraduationYearsBack || year > today.Year + GraduationYearsAhead)
                {
                    return $"The requested graduation year must be a year from {today.Year - GraduationYearsBack} to {today.Year + GraduationYearsAhead}.";
                }

                student.GraduationYear = year;
                return null;

            case HighSchool:
                if (highSchoolId is not { } schoolId)
                {
                    return "No active high school has that name or DESE code. Add it in Reference Data first, or reject the request.";
                }

                student.HighSchoolId = schoolId;
                return null;

            case Address:
                return ApplyAddress(student, value);

            default:
                return "This field cannot be corrected.";
        }
    }

    /// <summary>Reads the <see cref="FormatAddress"/> form back: line 1, an optional line 2, city, then "ST 12345".</summary>
    private static string? ApplyAddress(Student student, string value)
    {
        const string Unreadable = "The requested address must read \"street, city, ST 12345\", with an optional second line after the street.";
        var parts = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 3)
        {
            return Unreadable;
        }

        var stateZip = StateAndZip().Match(parts[^1]);
        if (!stateZip.Success || !UsStates.All.Contains(stateZip.Groups["state"].Value.ToUpperInvariant()))
        {
            return Unreadable;
        }

        var line1 = parts[0];
        var line2 = parts.Length > 3 ? string.Join(", ", parts[1..^2]) : null;
        var city = parts[^2];
        if (line1.Length > AddressLineMax || (line2?.Length ?? 0) > AddressLineMax || city.Length > CityMax)
        {
            return $"Address lines must be at most {AddressLineMax} characters and the city at most {CityMax}.";
        }

        student.AddressLine1 = line1;
        student.AddressLine2 = line2;
        student.City = city;
        student.State = stateZip.Groups["state"].Value.ToUpperInvariant();
        student.PostalCode = stateZip.Groups["zip"].Value;
        return null;
    }

    [GeneratedRegex(@"^(?<state>[A-Za-z]{2})\s+(?<zip>\d{5}(-\d{4})?)$", RegexOptions.CultureInvariant)]
    private static partial Regex StateAndZip();
}
