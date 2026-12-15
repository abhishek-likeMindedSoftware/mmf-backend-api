using Microsoft.EntityFrameworkCore;
using MyMassFuture.Infrastructure.Data;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// Campus photos for the demo: the portal ships one JPG per college in <c>public/campus</c>, named after the college's slug. This gives those
/// colleges the address of their photo. A college without one keeps no image and the portal draws a campus picture. DHE replaces these with
/// approved photos later (see the CREDITS file next to them); a photo address set by hand is never overwritten.
/// </summary>
internal static class InstitutionImageSeed
{
    private static readonly string[] Slugs =
    [
        "bridgewater-state", "holyoke", "massart", "massbay", "middlesex", "mount-wachusett", "quinsigamond", "salem-state",
        "springfield-tech", "umass-amherst", "umass-dartmouth", "worcester-state",
    ];

    public static Task<bool> IsNeededAsync(MyMassFutureDbContext db, CancellationToken cancellationToken) =>
        db.Institutions.IgnoreQueryFilters().AnyAsync(i => i.ImageUrl == null && Slugs.Contains(i.Slug), cancellationToken);

    public static async Task AddAsync(MyMassFutureDbContext db, CancellationToken cancellationToken)
    {
        var institutions = await db.Institutions.IgnoreQueryFilters().Where(i => i.ImageUrl == null && Slugs.Contains(i.Slug)).ToListAsync(cancellationToken);
        foreach (var institution in institutions) institution.ImageUrl = $"/campus/{institution.Slug}.jpg";
    }
}
