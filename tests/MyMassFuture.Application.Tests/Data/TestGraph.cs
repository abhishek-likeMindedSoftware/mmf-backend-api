using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Data;

/// <summary>The smallest valid set of related rows (school, student, college, term, offer file), for database tests.</summary>
public sealed class TestGraph
{
    public required HighSchool HighSchool { get; init; }
    public required Student Student { get; init; }
    public required Institution Institution { get; init; }
    public required Term Term { get; init; }
    public required OfferFile OfferFile { get; init; }

    public static async Task<TestGraph> CreateAsync(MyMassFutureDbContext context)
    {
        var highSchool = new HighSchool { DeseOrgCode = "DEMO0001", Name = "Lawrence High School", District = "Lawrence", City = "Lawrence" };
        var term = new Term
        {
            Code = "FA2027",
            Name = "Fall 2027",
            StartDate = new DateOnly(2027, 9, 1),
            ClaimWindowOpensAt = new DateTime(2027, 1, 15, 5, 0, 0, DateTimeKind.Utc),
            ClaimDeadlineAt = new DateTime(2027, 5, 2, 3, 59, 0, DateTimeKind.Utc),
            IsCurrent = true,
        };
        var graph = new TestGraph
        {
            HighSchool = highSchool,
            Term = term,
            Student = new Student
            {
                Sasid = "1012345678",
                FirstName = "Maya",
                LastName = "Santos",
                DateOfBirth = new DateOnly(2009, 6, 2),
                HighSchool = highSchool,
                GraduationYear = 2027,
                AddressLine1 = "12 Example St",
                City = "Lawrence",
                State = "MA",
                PostalCode = "01841",
            },
            Institution = new Institution
            {
                Code = "SSU",
                Name = "Salem State University",
                ShortName = "Salem State",
                Slug = "salem-state",
                Segment = InstitutionSegment.StateUniversity,
                Region = Region.Northeast,
                City = "Salem",
                Latitude = 42.502m,
                Longitude = -70.892m,
                HousingAvailable = true,
                IsParticipating = true,
            },
            OfferFile = new OfferFile { FileName = "offer_file_FA2027_v1.csv", Term = term, Version = 1, StorageKey = "offer-files/v1.csv", UploadedByUserName = "erin.walsh" },
        };

        context.AddRange(graph.Student, graph.Institution, graph.OfferFile);
        await context.SaveChangesAsync();
        return graph;
    }

    public Offer NewOffer(OfferStatus status = OfferStatus.Available) => new()
    {
        StudentId = Student.Id,
        InstitutionId = Institution.Id,
        TermId = Term.Id,
        OfferFileId = OfferFile.Id,
        OfferType = OfferType.DirectAdmission,
        Status = status,
        IssuedAt = new DateTime(2027, 1, 15, 5, 0, 0, DateTimeKind.Utc),
    };

    public Claim NewClaim(Offer offer, string claimNumber, ClaimStatus status = ClaimStatus.Draft) => new()
    {
        ClaimNumber = claimNumber,
        StudentId = Student.Id,
        OfferId = offer.Id,
        InstitutionId = Institution.Id,
        TermId = Term.Id,
        Status = status,
        LastSavedAt = new DateTime(2027, 3, 14, 15, 0, 0, DateTimeKind.Utc),
    };
}
