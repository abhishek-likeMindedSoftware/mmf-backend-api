namespace MyMassFuture.Shared.Constants;

/// <summary>Reference data error codes (DHE_CONSOLE_PLAN.md section 8.5).</summary>
public static class ReferenceErrorCodes
{
    /// <summary>The code (or another unique value such as a slug, or an active channel for the college) is already used.</summary>
    public const string DuplicateCode = "REFERENCE_DUPLICATE_CODE";

    /// <summary>The change would break something that uses the item, such as making the current term not current.</summary>
    public const string InUse = "REFERENCE_IN_USE";
}
