namespace MyMassFuture.Shared.Constants;

/// <summary>
/// <c>errorCode</c> values of record linking: the portal's Find your record and identity questions
/// (STUDENT_GUARDIAN_PORTAL_PLAN.md section 8.5) and the console's staff linking actions (DHE_CONSOLE_PLAN.md section 8.5).
/// </summary>
public static class LinkErrorCodes
{
    /// <summary>The signed-in account is already linked to a record.</summary>
    public const string AlreadyLinked = "LINK_ALREADY_LINKED";

    /// <summary>No matched record to ask identity questions about, or the question set is unknown or expired.</summary>
    public const string NoCandidate = "LINK_NO_CANDIDATE";

    /// <summary>The date of birth entered with an invitation link does not match the record.</summary>
    public const string DateOfBirthMismatch = "LINK_DOB_MISMATCH";

    /// <summary>The record is locked after too many failed identity question sets.</summary>
    public const string Locked = "LINK_LOCKED";

    /// <summary>Unlock on a record that is not locked.</summary>
    public const string StudentNotLocked = "STUDENT_NOT_LOCKED";

    /// <summary>Link on a record that already has an account.</summary>
    public const string StudentAlreadyLinked = "STUDENT_ALREADY_LINKED";

    /// <summary>Unlink on a record with no account.</summary>
    public const string StudentNotLinked = "STUDENT_NOT_LINKED";

    /// <summary>The attempt's account is already linked to another record.</summary>
    public const string AccountAlreadyLinked = "ACCOUNT_ALREADY_LINKED";

    /// <summary>The chosen sign-in attempt does not belong to this student, or is not a student's attempt.</summary>
    public const string AttemptInvalid = "LINK_ATTEMPT_INVALID";

    /// <summary>Add student with a SASID, email address or DESE record id another student already has.</summary>
    public const string StudentExists = "STUDENT_EXISTS";

    /// <summary>Delete a student whose record is linked to an account: unlink it first.</summary>
    public const string StudentLinked = "STUDENT_LINKED";

    /// <summary>Delete a student who has a claim that is not withdrawn: withdraw the claim first.</summary>
    public const string StudentHasClaim = "STUDENT_HAS_CLAIM";
}
