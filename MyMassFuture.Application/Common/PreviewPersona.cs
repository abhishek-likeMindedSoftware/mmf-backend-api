using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Merge;

namespace MyMassFuture.Application.Common;

/// <summary>
/// The persona whose data fills every console preview: content (DHE_CONSOLE_PLAN.md section 8.3) and document templates
/// (MASTER_PLAN.md section 10.1). Maya Santos is seeded in Development and Demo (06-seed-data.md).
/// </summary>
public static class PreviewPersona
{
    public const string Key = "maya";

    /// <summary>Maya's merge data, or null when her account or record does not exist.</summary>
    public static Task<MergeSource?> GetPreviewSourceAsync(this IMergeSourceRepository repository, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);
        var persona = DemoPersonas.Find(Key);
        return persona is null ? Task.FromResult<MergeSource?>(null) : repository.GetByEmailAsync(persona.Email, cancellationToken);
    }
}
