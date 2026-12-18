using MyMassFuture.Core.Entities;

namespace MyMassFuture.Application.Services.Claims;

/// <summary>
/// The programs a claim names (step 2). <see cref="Claim.ProgramChoices"/> keeps every choice in order and
/// <see cref="Claim.ProgramId"/> the first one, so screens that show one program per claim (grids, reports) keep working.
/// Claims saved before choices were kept have only <see cref="Claim.ProgramId"/>; the readers here fall back to it.
/// </summary>
public static class ClaimPrograms
{
    /// <summary>What lists and letters show between the program names.</summary>
    public const string Separator = ", ";

    /// <summary>The chosen programs in the order chosen; empty when the student is not sure yet. Needs the choices and their programs loaded.</summary>
    public static IReadOnlyList<Program> Chosen(Claim claim)
    {
        ArgumentNullException.ThrowIfNull(claim);
        if (claim.ProgramUndecided) return [];

        var choices = claim.ProgramChoices.Where(c => !c.IsDeleted).OrderBy(c => c.SortOrder).Select(c => c.Program).ToList();
        return choices.Count > 0 ? choices : claim.Program is { } single ? [single] : [];
    }

    /// <summary>"Biology, Nursing"; null when no program is chosen.</summary>
    public static string? Names(Claim claim)
    {
        var chosen = Chosen(claim);
        return chosen.Count == 0 ? null : string.Join(Separator, chosen.Select(p => p.Name));
    }

    /// <summary>
    /// Makes <paramref name="programs"/> the claim's choices, in that order: a choice kept keeps its row and a new one is added.
    /// The first program becomes <see cref="Claim.ProgramId"/>. Returns the dropped rows: the caller removes them through the
    /// repository (a soft delete on save). They stay in <see cref="Claim.ProgramChoices"/>, because taking a row out of the
    /// collection severs a required relationship whose delete is Restrict, and EF Core refuses to save that.
    /// </summary>
    public static IReadOnlyList<ClaimProgram> Set(Claim claim, IReadOnlyList<Program> programs)
    {
        ArgumentNullException.ThrowIfNull(claim);
        ArgumentNullException.ThrowIfNull(programs);
        if (programs.Count == 0) throw new ArgumentException("Choose at least one program, or use Clear for not sure yet.", nameof(programs));

        var wanted = programs.Select(p => p.Id).ToHashSet();
        var dropped = claim.ProgramChoices.Where(c => !c.IsDeleted && !wanted.Contains(c.ProgramId)).ToList();

        for (var i = 0; i < programs.Count; i++)
        {
            var program = programs[i];
            var row = claim.ProgramChoices.FirstOrDefault(c => !c.IsDeleted && c.ProgramId == program.Id);
            if (row is null)
            {
                claim.ProgramChoices.Add(new ClaimProgram { Claim = claim, ClaimId = claim.Id, ProgramId = program.Id, Program = program, SortOrder = i + 1 });
            }
            else
            {
                row.SortOrder = i + 1;
            }
        }

        claim.ProgramId = programs[0].Id;
        claim.Program = programs[0];
        claim.ProgramUndecided = false;
        return dropped;
    }

    /// <summary>"Not sure yet": no program. Returns every choice for the caller to remove, as <see cref="Set"/> does.</summary>
    public static IReadOnlyList<ClaimProgram> Clear(Claim claim)
    {
        ArgumentNullException.ThrowIfNull(claim);
        claim.ProgramId = null;
        claim.Program = null;
        claim.ProgramUndecided = true;
        return claim.ProgramChoices.Where(c => !c.IsDeleted).ToList();
    }
}
