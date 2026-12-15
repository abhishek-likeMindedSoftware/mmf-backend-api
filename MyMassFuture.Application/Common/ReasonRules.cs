namespace MyMassFuture.Application.Common;

/// <summary>A staff reason for an audited change: 10 to 500 characters after trimming (DHE_CONSOLE_PLAN.md section 8.1).</summary>
public static class ReasonRules
{
    public const int MinLength = 10;
    public const int MaxLength = 500;

    public static bool IsValid(string? reason) =>
        reason is not null && reason.Trim().Length is >= MinLength and <= MaxLength;
}
