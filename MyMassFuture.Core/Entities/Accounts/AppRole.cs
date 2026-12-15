namespace MyMassFuture.Core.Entities;

/// <summary>Student, Guardian, ProgramAdministrator, OperationsAnalyst, ReadOnly, InstitutionUser. Seeded; not editable in the UI.</summary>
public class AppRole : BaseEntity
{
    /// <summary>Unique. One of <c>RoleConstants</c>.</summary>
    public string Name { get; set; } = string.Empty;
}
