namespace MyMassFuture.Core.Auditing;

/// <summary>
/// Keeps a property, or a whole entity, out of the automatic <c>AuditLog</c> rows that
/// <c>MyMassFutureDbContext</c> writes for every change (03-business-rules.md section 11).
/// Use it for secrets and hashes (password hashes, token hashes, IP hashes) and for rows that carry no business change.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Class, Inherited = true)]
public sealed class NotAuditedAttribute : Attribute;

/// <summary>How an audited value is masked before it is written to <c>AuditLog.OldValue</c> and <c>NewValue</c>.</summary>
public enum AuditMaskKind
{
    /// <summary>Only the last four characters are kept: <c>******5678</c>. SASID.</summary>
    LastFour,

    /// <summary>Only the year of a date is kept: <c>2009</c>. Date of birth.</summary>
    YearOnly,
}

/// <summary>Masks a sensitive value in <c>AuditLog</c> (SASID last four, date of birth year only).</summary>
[AttributeUsage(AttributeTargets.Property, Inherited = true)]
public sealed class AuditMaskAttribute(AuditMaskKind kind) : Attribute
{
    public AuditMaskKind Kind { get; } = kind;
}
