namespace MyMassFuture.Core.Entities;

/// <summary>A versioned statement the student accepts in claim step 6. Unique on (Code, Version).</summary>
public class AcknowledgmentTemplate : VersionedContent
{
    public string Code { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public bool IsRequired { get; set; } = true;
    public int SortOrder { get; set; }
}
