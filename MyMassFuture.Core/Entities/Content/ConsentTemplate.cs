using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Core.Entities;

/// <summary>A versioned consent given by the student or a guardian. Unique on (Code, Version).</summary>
public class ConsentTemplate : VersionedContent
{
    public string Code { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public ConsentParty AppliesTo { get; set; }
    public bool Under18Only { get; set; }
}
