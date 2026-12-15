namespace MyMassFuture.Shared.Constants;

/// <summary>
/// The error codes of answer validation (profile-question-types.md section 3), per question in <c>data.errors</c>. The
/// front ends show a message for each.
/// </summary>
public static class ProfileAnswerCodes
{
    public const string Required = "required";
    public const string Type = "type";
    public const string MustBeChecked = "mustBeChecked";
    public const string TooShort = "tooShort";
    public const string TooLong = "tooLong";
    public const string Pattern = "pattern";
    public const string Email = "email";
    public const string Phone = "phone";
    public const string WholeNumber = "wholeNumber";
    public const string Min = "min";
    public const string Max = "max";
    public const string Step = "step";
    public const string Decimals = "decimals";
    public const string WholeDollars = "wholeDollars";
    public const string Year = "year";
    public const string Date = "date";
    public const string DatePast = "datePast";
    public const string DateFuture = "dateFuture";
    public const string Choice = "choice";
    public const string MinSelections = "minSelections";
    public const string MaxSelections = "maxSelections";
    public const string MaxItems = "maxItems";
    public const string Signature = "signature";
    public const string AddressLine1 = "address.line1";
    public const string AddressCity = "address.city";
    public const string AddressState = "address.state";
    public const string AddressPostalCode = "address.postalCode";
    public const string MatrixCell = "matrix.cell";
    public const string MatrixLocked = "matrix.locked";
    public const string MatrixRow = "matrix.row";
}
