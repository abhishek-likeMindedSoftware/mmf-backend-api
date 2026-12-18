using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Merge;
using MyMassFuture.Application.Services.Claims;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IMergeSourceRepository"/>
/// <remarks>Projected, untracked reads: the student, one claim (acknowledgments and consents split), and one offer.</remarks>
public sealed class MergeSourceRepository : IMergeSourceRepository
{
    private readonly MyMassFutureDbContext _db;

    public MergeSourceRepository(MyMassFutureDbContext db)
    {
        _db = db;
    }

    public async Task<MergeSource?> GetByEmailAsync(string email, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        var studentId = await _db.Students.AsNoTracking()
            .Where(s => s.User != null && s.User.Email == email)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return studentId is { } id ? await ReadAsync(id, null, null, cancellationToken) : null;
    }

    public Task<MergeSource?> GetForStudentAsync(Guid studentId, Guid? claimId, Guid? offerId, CancellationToken cancellationToken) =>
        ReadAsync(studentId, claimId, offerId, cancellationToken);

    public async Task<LetterSubjects> GetLetterSubjectsAsync(Guid studentId, CancellationToken cancellationToken)
    {
        var language = await _db.Students.AsNoTracking().Where(s => s.Id == studentId)
            .Select(s => s.PreferredLanguage).FirstOrDefaultAsync(cancellationToken);
        var claims = await _db.Claims.AsNoTracking()
            .Where(c => c.StudentId == studentId && c.SubmittedAt != null)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new LetterClaim(c.Id, c.ClaimNumber, c.Institution.Name, c.Status))
            .ToListAsync(cancellationToken);
        var offers = await _db.Offers.AsNoTracking()
            .Where(o => o.StudentId == studentId && (o.Status == OfferStatus.Available || o.Status == OfferStatus.Claimed))
            .OrderBy(o => o.Institution.Name).ThenBy(o => o.Id)
            .Select(o => new LetterOffer(o.Id, o.Institution.Name, o.Program != null ? o.Program.Name : null))
            .ToListAsync(cancellationToken);
        return new LetterSubjects(language ?? "en", claims, offers);
    }

    /// <summary>With neither id: the latest claim and its offer, else the first live offer by college name.</summary>
    private async Task<MergeSource?> ReadAsync(Guid studentId, Guid? claimId, Guid? offerId, CancellationToken cancellationToken)
    {
        var student = await _db.Students.AsNoTracking()
            .Where(s => s.Id == studentId)
            .Select(s => new
            {
                s.Id, s.FirstName, s.MiddleName, s.LastName, s.Suffix, s.PreferredName, s.Sasid,
                Address = new MergeAddress(s.AddressLine1, s.AddressLine2, s.City, s.State, s.PostalCode),
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (student is null)
        {
            return null;
        }

        var claims = _db.Claims.AsNoTracking().Where(c => c.StudentId == student.Id);
        claims = claimId is { } wanted ? claims.Where(c => c.Id == wanted) : claims;
        var claim = offerId is not null ? null : await claims
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new
            {
                c.OfferId,
                Programs = c.ProgramChoices.OrderBy(p => p.SortOrder).Select(p => p.Program.Name).ToList(),
                Merge = new MergeClaim(
                    c.ClaimNumber,
                    // Every status but Withdrawn is an active claim (ActiveClaims in the Application layer).
                    c.Status != ClaimStatus.Withdrawn,
                    c.Institution.Name,
                    c.Program != null ? c.Program.Name : null,
                    c.Term.Name,
                    c.HousingInterest,
                    c.SubmittedAt,
                    c.WithdrawnAt,
                    _db.LookupValues
                        .Where(l => l.LookupCategory.Code == LookupCategories.WithdrawReason && l.Code == c.WithdrawReasonCode)
                        .Select(l => l.Label)
                        .FirstOrDefault() ?? c.WithdrawReasonCode,
                    c.Acknowledgments.OrderBy(a => a.AcceptedAt)
                        .Select(a => new MergeAcceptance(a.AcknowledgmentTemplate.Text, a.TemplateVersion)).ToList(),
                    c.Consents.OrderBy(a => a.GrantedAt)
                        .Select(a => new MergeAcceptance(a.ConsentTemplate.Text, a.TemplateVersion)).ToList()),
            })
            .AsSplitQuery()
            .FirstOrDefaultAsync(cancellationToken);

        // The offer of the latest claim, otherwise the student's first live offer by college name.
        var offers = _db.Offers.AsNoTracking().Where(o => o.StudentId == student.Id);
        if (claimId is not null && claim is null)
        {
            return null;
        }

        offers = offerId is { } chosen
            ? offers.Where(o => o.Id == chosen)
            : claim is not null
            ? offers.Where(o => o.Id == claim.OfferId)
            : offers.Where(o => o.Status != OfferStatus.Superseded).OrderBy(o => o.Institution.Name).ThenBy(o => o.Id);
        var offer = await offers
            .Select(o => new MergeOffer(
                o.Institution.Name,
                o.Program != null ? o.Program.Name : null,
                o.Term.Name,
                o.Term.ClaimDeadlineAt,
                o.OfferType,
                o.AdditionalStepNote,
                o.Cost == null
                    ? null
                    : new MergeCost(
                        o.Cost.Tuition,
                        o.Cost.MandatoryFees,
                        o.Cost.Housing,
                        o.Cost.Meals,
                        o.Cost.BooksAndSupplies,
                        o.Cost.Transportation,
                        o.Cost.Personal,
                        o.Cost.TotalCost,
                        o.Cost.TotalGrants,
                        o.Cost.EstimatedNetCost,
                        o.Cost.IsSampleFigure),
                o.AidItems.OrderByDescending(a => a.Amount).ThenBy(a => a.Name).Select(a => new MergeAid(a.Name, a.Amount)).ToList()))
            .FirstOrDefaultAsync(cancellationToken);
        if (offerId is not null && offer is null)
        {
            return null;
        }

        // Every program chosen, in order; claims saved before choices were kept name the one program on the claim.
        var merge = claim is { Programs.Count: > 0 } ? claim.Merge with { Program = string.Join(ClaimPrograms.Separator, claim.Programs) } : claim?.Merge;
        return new MergeSource(
            student.FirstName, student.MiddleName, student.LastName, student.Suffix, student.PreferredName, student.Sasid, student.Address, offer, merge);
    }
}
