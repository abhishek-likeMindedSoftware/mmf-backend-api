using MyMassFuture.Application.Models.OfferFiles;
using MyMassFuture.Application.Services.OfferFiles;
using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.Common;

namespace MyMassFuture.Application.Interfaces.Repositories;

/// <summary>Offer files, their rows and the offers they load (03-business-rules.md section 5).</summary>
public interface IOfferFileRepository
{
    /// <summary>The Offer files grid source (no tracking).</summary>
    IQueryable<OfferFileGridSource> GridRows();

    /// <summary>The rows of one file, with the matched student's name (no tracking).</summary>
    IQueryable<OfferFileRecordGridSource> RecordGridRows(Guid offerFileId);

    /// <summary>Every offer with its student, college, program, term and file version (no tracking).</summary>
    IQueryable<ConsoleOfferGridSource> OfferGridRows();

    /// <summary>One file as its grid row, or null.</summary>
    Task<OfferFileGridSource?> GetRowAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>One file's row with its student name, or null.</summary>
    Task<OfferFileRecordGridSource?> GetRecordRowAsync(Guid recordId, CancellationToken cancellationToken);

    /// <summary>The file, tracked, without its rows; null when unknown.</summary>
    Task<OfferFile?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Every row of the file, tracked.</summary>
    Task<IReadOnlyList<OfferFileRecord>> GetRecordsAsync(Guid offerFileId, CancellationToken cancellationToken);

    /// <summary>The row with its file, tracked; null when unknown.</summary>
    Task<OfferFileRecord?> FindRecordAsync(Guid recordId, CancellationToken cancellationToken);

    /// <summary>The current (published) file of the term, tracked; null when there is none.</summary>
    Task<OfferFile?> FindCurrentAsync(Guid termId, CancellationToken cancellationToken);

    /// <summary>The next version number for the term: 1 more than the highest so far.</summary>
    Task<int> NextVersionAsync(Guid termId, CancellationToken cancellationToken);

    /// <summary>The code of a term.</summary>
    Task<string?> GetTermCodeAsync(Guid termId, CancellationToken cancellationToken);

    /// <summary>The students by SASID, the active participating colleges and their active programs.</summary>
    Task<OfferFileLookups> GetLookupsAsync(string termCode, CancellationToken cancellationToken);

    /// <summary>The SASID of an active student, or null when the student is unknown or inactive.</summary>
    Task<string?> GetStudentSasidAsync(Guid studentId, CancellationToken cancellationToken);

    /// <summary>
    /// What one offer typed in by hand is checked against: the one student, the college with this code when it is active and
    /// participating, and that college's active programs. Unknown ones are left out, so the row check names the problem.
    /// </summary>
    Task<OfferFileLookups> GetOfferLookupsAsync(string termCode, Guid studentId, string institutionCode, CancellationToken cancellationToken);

    /// <summary>Whether the student already has an offer from the college for the term that is not superseded.</summary>
    Task<bool> LiveOfferExistsAsync(Guid termId, Guid studentId, Guid institutionId, CancellationToken cancellationToken);

    /// <summary>The term's offers that are not superseded, as keys (no tracking).</summary>
    Task<IReadOnlyList<LiveOffer>> GetLiveOffersAsync(Guid termId, CancellationToken cancellationToken);

    /// <summary>The term's offers that are not superseded, tracked, with their cost and aid.</summary>
    Task<IReadOnlyList<Offer>> GetLiveOffersForUpdateAsync(Guid termId, CancellationToken cancellationToken);

    /// <summary>Who moved the file to each status, newest last: the status and the actor's display name, from the audit log.</summary>
    Task<IReadOnlyList<(string Status, DateTime At, string By)>> GetStatusChangesAsync(Guid offerFileId, CancellationToken cancellationToken);

    /// <summary>The audit entries of the file and the changes to its rows, newest first.</summary>
    Task<IReadOnlyList<AuditEntryDto>> GetHistoryAsync(Guid offerFileId, int max, CancellationToken cancellationToken);

    /// <summary>The offer with its cost and aid items (console Offer detail and Withdraw), tracked when <paramref name="forUpdate"/>; null when unknown.</summary>
    Task<Offer?> FindOfferAsync(Guid offerId, bool forUpdate, CancellationToken cancellationToken);

    /// <summary>The number of the newest claim on the offer that is not withdrawn, or null.</summary>
    Task<string?> GetActiveClaimNumberAsync(Guid offerId, CancellationToken cancellationToken);

    void Add(OfferFile file);

    void AddRecords(IEnumerable<OfferFileRecord> records);

    void AddOffers(IEnumerable<Offer> offers);

    /// <summary>Removes the offer with its cost and aid lines (a soft delete on save). The offer is loaded with them.</summary>
    void RemoveOffer(Offer offer);

    /// <summary>Removes aid lines (a soft delete on save).</summary>
    void RemoveAidItems(IEnumerable<AidItem> items);
}
