using MyMassFuture.Application.Common;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// The lookup lists (LookupCategory, 06-seed-data.md), added in the base stage before any lookup value, which points at
/// its list by id. A database that had lookup values before the lists existed gets its lists from the
/// <c>AddLookupCategoryId</c> migration (Documents/docs/mymassfuture/migrations/AddLookupCategoryId.md), not from the seed.
/// </summary>
internal static class LookupCategorySeed
{
    /// <summary>The lists the code knows, in display order; the first five are system lists the code depends on.</summary>
    private static readonly (string Code, string Name, bool IsSystem)[] Known =
    [
        (LookupCategories.Priority, "Priorities", true),
        (LookupCategories.Relationship, "Relationships", true),
        (LookupCategories.Language, "Languages", true),
        (LookupCategories.WithdrawReason, "Withdraw reasons", true),
        (LookupCategories.CorrectionReason, "Correction reasons", true),
        (LookupCategories.SupportNeeds, "Support needs", false),
        (LookupCategories.ContactTime, "Contact times", false),
        (LookupCategories.InterestArea, "Interest areas", false),
        (LookupCategories.UmlOrientation, "UMass Lowell orientation dates", false),
        (LookupCategories.CollegePriority, "College priorities", false),
    ];

    /// <summary>Adds every known list (the caller saves) and returns them by code, for the values that point at them.</summary>
    public static IReadOnlyDictionary<string, LookupCategory> Add(MyMassFutureDbContext db)
    {
        var lists = Known
            .Select((c, i) => new LookupCategory { Code = c.Code, Name = c.Name, IsSystem = c.IsSystem, SortOrder = i + 1 })
            .ToDictionary(c => c.Code, StringComparer.Ordinal);
        db.LookupCategories.AddRange(lists.Values);
        return lists;
    }
}
