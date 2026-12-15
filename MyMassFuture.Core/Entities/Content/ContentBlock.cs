namespace MyMassFuture.Core.Entities;

/// <summary>A versioned block of page text in one language. Unique on (Key, Language, Version).</summary>
public class ContentBlock : VersionedContent
{
    /// <summary><c>landing_faq</c>, <c>welcome_intro</c>, <c>claim_next_steps</c>, <c>planner_disclaimer</c>, <c>help_faq</c>.</summary>
    public string Key { get; set; } = string.Empty;

    public string Page { get; set; } = string.Empty;
    public string Language { get; set; } = "en";
    public string? Title { get; set; }
    public string BodyMarkdown { get; set; } = string.Empty;
}
