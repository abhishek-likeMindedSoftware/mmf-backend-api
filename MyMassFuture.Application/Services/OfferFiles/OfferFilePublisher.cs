using MyMassFuture.Core.Entities;
using MyMassFuture.Shared.DTOs.OfferFiles;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.OfferFiles;

/// <summary>An offer of the term that is not superseded, as the publish plan sees it.</summary>
public sealed record LiveOffer(Guid OfferId, Guid StudentId, Guid InstitutionId, OfferStatus Status);

/// <summary>A row that loads, with its checked values.</summary>
public sealed record PlannedRow(OfferFileRecord Record, CheckedOfferRow Row);

/// <summary>A row that matches an existing offer.</summary>
public sealed record PlannedUpdate(OfferFileRecord Record, CheckedOfferRow Row, Guid OfferId);

/// <summary>What publishing a file does, worked out before anything changes (03-business-rules.md section 5 step 4).</summary>
public sealed class OfferPublishPlan
{
    public List<PlannedRow> ToCreate { get; } = [];
    public List<PlannedUpdate> ToUpdate { get; } = [];

    /// <summary>Rows for offers that are claimed: never changed.</summary>
    public List<PlannedUpdate> ClaimedUnchanged { get; } = [];

    /// <summary>Rows for offers DHE withdrew or that expired: left as they are.</summary>
    public List<PlannedUpdate> Skipped { get; } = [];

    /// <summary>Available offers of the term that the file no longer has.</summary>
    public List<Guid> ToSupersede { get; } = [];

    /// <summary>Rows still in Error or Duplicate; they do not load.</summary>
    public List<OfferFileRecord> FailedRows { get; } = [];

    public PublishPreviewDto ToPreview(int? supersedesVersion) =>
        new(ToCreate.Count, ToUpdate.Count, ToSupersede.Count, ClaimedUnchanged.Count, FailedRows.Count, supersedesVersion);
}

/// <summary>What <see cref="OfferFilePublisher.Apply"/> changed that the caller still has to save or follow up.</summary>
public sealed class OfferPublishResult
{
    /// <summary>New offers (with their cost and aid) for the caller to add.</summary>
    public List<Offer> Created { get; } = [];

    /// <summary>Aid lines no longer in the file, for the caller to remove (soft delete).</summary>
    public List<AidItem> RemovedAid { get; } = [];

    /// <summary>Claimed offers whose figures in the new file differ from the claimed ones.</summary>
    public int ClaimedThatDiffer { get; set; }
}

/// <summary>
/// Publishes an offer file into offers (03-business-rules.md section 5 step 4). Pure: the caller loads the records, the live offers
/// and the lookups, and saves. A claimed offer is never changed or superseded. The console service and the demo seed both publish
/// through here.
/// </summary>
public static class OfferFilePublisher
{
    public const string PellName = "Federal Pell Grant";
    public const string MassGrantPlusName = "MASSGrant Plus";

    /// <summary>Works out what publishing would do. The same plan feeds the preview and the publish.</summary>
    public static OfferPublishPlan Plan(IReadOnlyList<OfferFileRecord> records, IReadOnlyList<LiveOffer> liveOffers, OfferFileLookups lookups)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(liveOffers);
        var plan = new OfferPublishPlan();
        var live = liveOffers.ToDictionary(o => (o.StudentId, o.InstitutionId));
        var inFile = new HashSet<(Guid, Guid)>();

        foreach (var record in records.OrderBy(r => r.RowNumber))
        {
            var row = OfferFileValidator.Check(OfferFileValidator.ReadRaw(record), lookups);
            if (row.Key is { } key)
            {
                // A row in error still names the offer, so its offer is not superseded because of a typo elsewhere in the row.
                inFile.Add(key);
            }

            if (!OfferFileValidator.IsLoadable(record.Status) || !row.IsValid || row.Key is not { } loadKey)
            {
                if (OfferFileValidator.IsFailed(record.Status) || !row.IsValid)
                {
                    plan.FailedRows.Add(record);
                }

                continue;
            }

            if (!live.TryGetValue(loadKey, out var existing))
            {
                plan.ToCreate.Add(new PlannedRow(record, row));
                continue;
            }

            var update = new PlannedUpdate(record, row, existing.OfferId);
            switch (existing.Status)
            {
                case OfferStatus.Available:
                    plan.ToUpdate.Add(update);
                    break;
                case OfferStatus.Claimed:
                    plan.ClaimedUnchanged.Add(update);
                    break;
                default:
                    plan.Skipped.Add(update);
                    break;
            }
        }

        plan.ToSupersede.AddRange(liveOffers
            .Where(o => o.Status == OfferStatus.Available && !inFile.Contains((o.StudentId, o.InstitutionId)))
            .Select(o => o.OfferId));
        return plan;
    }

    /// <summary>
    /// Carries out <paramref name="plan"/>: creates and updates offers with their costs and aid, supersedes the missing ones, marks the
    /// loaded rows and records the counts on the file. <paramref name="offers"/> holds the tracked offers the plan updates,
    /// supersedes or leaves claimed, with their cost and aid. The caller has already superseded the previous current file.
    /// </summary>
    public static OfferPublishResult Apply(OfferPublishPlan plan, OfferFile file, IReadOnlyDictionary<Guid, Offer> offers, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(offers);
        var result = new OfferPublishResult();

        foreach (var (record, row) in plan.ToCreate)
        {
            var offer = CreateOffer(row, file, record, now, result);
            result.Created.Add(offer);
            record.OfferId = offer.Id;
            record.Status = RecordStatus.Loaded;
        }

        foreach (var (record, row, offerId) in plan.ToUpdate)
        {
            var offer = offers[offerId];
            Fill(offer, row, file, record, result);
            record.OfferId = offer.Id;
            record.Status = RecordStatus.Loaded;
        }

        foreach (var (record, row, offerId) in plan.ClaimedUnchanged)
        {
            var offer = offers[offerId];
            if (Differs(offer, row))
            {
                result.ClaimedThatDiffer++;
            }

            record.OfferId = offer.Id;
        }

        foreach (var offerId in plan.ToSupersede)
        {
            offers[offerId].Status = OfferStatus.Superseded;
        }

        file.Status = OfferFileStatus.Published;
        file.IsCurrent = true;
        file.PublishedAt = now;
        file.OffersCreated = plan.ToCreate.Count;
        file.OffersUpdated = plan.ToUpdate.Count;
        file.OffersSuperseded = plan.ToSupersede.Count;
        return result;
    }

    /// <summary>
    /// A new Available offer with its cost and aid from a valid <paramref name="row"/>, in <paramref name="file"/>'s term. Add offer
    /// in the console passes no <paramref name="record"/>: the offer joins the published file without a row of its own.
    /// </summary>
    public static Offer CreateOffer(CheckedOfferRow row, OfferFile file, OfferFileRecord? record, DateTime now, OfferPublishResult? result = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(file);
        var offer = new Offer
        {
            Id = Guid.NewGuid(),
            StudentId = row.Student!.Id,
            InstitutionId = row.Institution!.Id,
            TermId = file.TermId,
            Status = OfferStatus.Available,
            IssuedAt = now,
        };
        Fill(offer, row, file, record, result ?? new OfferPublishResult());
        return offer;
    }

    /// <summary>The offer's file, row, program, type and money from <paramref name="row"/>; aid lines are matched by type.</summary>
    private static void Fill(Offer offer, CheckedOfferRow row, OfferFile file, OfferFileRecord? record, OfferPublishResult result)
    {
        offer.ProgramId = row.Program?.Id;
        offer.OfferType = row.OfferType!.Value;
        offer.AdditionalStepNote = row.AdditionalStepNote;
        offer.OfferFileId = file.Id;
        offer.OfferFileRecordId = record?.Id;

        var aid = AidLines(row);
        foreach (var existing in offer.AidItems.ToList())
        {
            var line = aid.FirstOrDefault(a => a.Type == existing.AidType);
            if (line is null)
            {
                offer.AidItems.Remove(existing);
                result.RemovedAid.Add(existing);
                continue;
            }

            existing.Name = line.Name;
            existing.Amount = line.Amount;
            aid.Remove(line);
        }

        foreach (var line in aid)
        {
            offer.AidItems.Add(new AidItem { OfferId = offer.Id, AidType = line.Type, Name = line.Name, Amount = line.Amount, IsGrant = true, IsEstimate = true });
        }

        var cost = offer.Cost ??= new OfferCost { OfferId = offer.Id };
        cost.Tuition = row.Tuition;
        cost.MandatoryFees = row.MandatoryFees;
        cost.Housing = row.Housing;
        cost.Meals = row.Meals;
        cost.BooksAndSupplies = row.BooksAndSupplies;
        cost.Transportation = row.Transportation;
        cost.Personal = row.Personal;
        cost.TotalCost = TotalCost(row);
        cost.TotalGrants = offer.AidItems.Where(a => a.IsGrant).Sum(a => a.Amount);
        cost.EstimatedNetCost = cost.TotalCost - cost.TotalGrants;
        cost.IsSampleFigure = true;
    }

    private static bool Differs(Offer offer, CheckedOfferRow row) =>
        offer.ProgramId != row.Program?.Id
        || offer.OfferType != row.OfferType
        || !string.Equals(offer.AdditionalStepNote, row.AdditionalStepNote, StringComparison.Ordinal)
        || offer.Cost is null
        || offer.Cost.EstimatedNetCost != TotalCost(row) - AidLines(row).Sum(a => a.Amount);

    private static int TotalCost(CheckedOfferRow row) =>
        row.Tuition + row.MandatoryFees + (row.Housing ?? 0) + (row.Meals ?? 0) + row.BooksAndSupplies + row.Transportation + row.Personal;

    private static List<AidLine> AidLines(CheckedOfferRow row)
    {
        var lines = new List<AidLine>();
        if (row.Pell > 0)
        {
            lines.Add(new AidLine(AidType.FederalPell, PellName, row.Pell));
        }

        if (row.MassGrantPlus > 0)
        {
            lines.Add(new AidLine(AidType.MassGrantPlus, MassGrantPlusName, row.MassGrantPlus));
        }

        if (row.InstitutionalGrant > 0)
        {
            lines.Add(new AidLine(AidType.Institutional, $"{row.Institution!.ShortName} grant", row.InstitutionalGrant));
        }

        if (row.OtherGrantAmount > 0 && row.OtherGrantName is { } name)
        {
            lines.Add(new AidLine(AidType.Other, name, row.OtherGrantAmount));
        }

        return lines;
    }

    private sealed record AidLine(AidType Type, string Name, int Amount);
}
