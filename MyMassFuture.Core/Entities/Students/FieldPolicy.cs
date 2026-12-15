namespace MyMassFuture.Core.Entities;

/// <summary>
/// Read-only or editable, the source label and help text, for one typed field (<c>Student</c>,
/// <c>StudentPreference</c> or <c>Guardian</c>). Profile templates show these fields through bound questions.
/// </summary>
public class FieldPolicy : BaseEntity
{
    public string EntityName { get; set; } = string.Empty;

    /// <summary>Unique with <see cref="EntityName"/>.</summary>
    public string FieldName { get; set; } = string.Empty;

    /// <summary>Identity, School, Contact, Preferences.</summary>
    public string Section { get; set; } = string.Empty;

    public string DisplayLabel { get; set; } = string.Empty;

    /// <summary>"From DESE", "From your account", "You added this".</summary>
    public string SourceLabel { get; set; } = string.Empty;

    public bool StudentEditable { get; set; }

    /// <summary>An edit creates a <see cref="ProfileChangeRequest"/> instead of saving.</summary>
    public bool RequiresDheReview { get; set; }

    public string? HelpText { get; set; }
    public int SortOrder { get; set; }
}
