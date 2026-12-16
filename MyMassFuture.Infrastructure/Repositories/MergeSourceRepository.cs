using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Common;
using MyMassFuture.Application.Interfaces.Repositories;
using MyMassFuture.Application.Models.Merge;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Repositories;

/// <inheritdoc cref="IMergeSourceRepository"/>
/// <remarks>Three projected, untracked reads: the student, the latest claim (acknowledgments and consents split), and one offer.</remarks>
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
        var student = await _db.Students.AsNoTracking()
            .Where(s => s.User != null && s.User.Email == email)
            .Select(s => new { s.Id, s.FirstName, s.MiddleName, s.LastName, s.Suffix, s.PreferredName, s.Sasid })
            .FirstOrDefaultAsync(cancellationToken);
        if (student is null)
        {
            return null;
        }

        var claim = await _db.Claims.AsNoTracking()
            .Where(c => c.StudentId == student.Id)
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new
            {
                c.OfferId,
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
        offers = claim is not null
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

        return new MergeSource(
            student.FirstName, student.MiddleName, student.LastName, student.Suffix, student.PreferredName, student.Sasid, offer, claim?.Merge);
    }
}
