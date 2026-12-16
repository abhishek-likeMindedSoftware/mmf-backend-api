using MyMassFuture.Application.Common;
using MyMassFuture.Application.Models.Reports;
using MyMassFuture.Application.Services.Grid;
using MyMassFuture.Application.Services.Overview;
using MyMassFuture.Shared.DTOs.Reports;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Services.Reports;

// The six standard reports (defined in DHE_CONSOLE_PLAN.md section 8.3 "Reports"). Each reads grouped figures from IReportRepository and shapes them here.
public sealed partial class ReportService
{
    /// <summary>Exceptions aging counts the items resolved in this many days, today included.</summary>
    public const int ResolvedWindowDays = 30;

    private const string ChartLine = "line";
    private const string ChartBar = "bar";
    private const string ChartStackedBar = "stackedBar";

    private sealed record ReportBody(
        IReadOnlyList<ReportFilterDefDto> Filters,
        IReadOnlyDictionary<string, string> Applied,
        ChartSpecDto? Chart,
        IReadOnlyList<ReportColumnDto> Columns,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows,
        IReadOnlyDictionary<string, decimal>? Totals);

    private static ReportColumnDto Text(string key, string label) => new(key, label, ReportColumnTypes.Text);

    private static ReportColumnDto Number(string key, string label) => new(key, label, ReportColumnTypes.Number);

    private static ReportColumnDto Percent(string key, string label) => new(key, label, ReportColumnTypes.Percent);

    private static ChartSeriesDto Series(ReportColumnDto column) => new(column.Key, column.Label);

    /// <summary>The sum of each named number column over the rows.</summary>
    private static Dictionary<string, decimal> Sums(IEnumerable<IReadOnlyDictionary<string, object?>> rows, params ReportColumnDto[] columns)
    {
        var list = rows.ToList();
        return columns.ToDictionary(c => c.Key, c => list.Sum(r => r.GetValueOrDefault(c.Key) is int n ? n : 0m));
    }

    // ---------- Participation ----------

    private async Task<ReportBody> ParticipationAsync(ReportInput input, CancellationToken cancellationToken)
    {
        var view = await _reports.GetParticipationAsync(
            input.TermId, OverviewService.InactiveOfferStatuses, OverviewService.SubmittedClaimStatuses, cancellationToken);
        var district = Text("district", "District");
        var students = Number("students", "Students with offers");
        var linked = Number("linked", "Linked");
        var linkedPercent = Percent("linkedPercent", "Linked %");
        var started = Number("startedClaim", "Started a claim");
        var claimed = Number("claimed", "Claimed a spot");
        var claimedPercent = Percent("claimedPercent", "Claimed %");

        var startedBy = view.StartedClaim.ToDictionary(d => d.District, d => d.Count);
        var claimedBy = view.SubmittedClaim.ToDictionary(d => d.District, d => d.Count);
        var rows = view.Students
            .GroupBy(s => s.District)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var total = g.Sum(s => s.Count);
                var linkedCount = g.Where(s => OverviewService.LinkedStatuses.Contains(s.LinkStatus)).Sum(s => s.Count);
                var claimedCount = claimedBy.GetValueOrDefault(g.Key);
                return (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
                {
                    [district.Key] = g.Key,
                    [students.Key] = total,
                    [linked.Key] = linkedCount,
                    [linkedPercent.Key] = OverviewService.Percent(linkedCount, total),
                    [started.Key] = startedBy.GetValueOrDefault(g.Key),
                    [claimed.Key] = claimedCount,
                    [claimedPercent.Key] = OverviewService.Percent(claimedCount, total),
                };
            })
            .ToList();

        var totals = Sums(rows, students, linked, started, claimed);
        totals[linkedPercent.Key] = OverviewService.Percent((int)totals[linked.Key], (int)totals[students.Key]);
        totals[claimedPercent.Key] = OverviewService.Percent((int)totals[claimed.Key], (int)totals[students.Key]);

        return new ReportBody(
            [await TermFilterAsync(cancellationToken)],
            Applied(input),
            new ChartSpecDto(ChartBar, district.Key, [Series(linked), Series(claimed)]),
            [district, students, linked, linkedPercent, started, claimed, claimedPercent],
            rows,
            totals);
    }

    // ---------- Offers by Institution ----------

    private async Task<ReportBody> OffersByInstitutionAsync(ReportInput input, CancellationToken cancellationToken)
    {
        var counts = await _reports.GetOffersByInstitutionAsync(input.TermId, input.Scope, cancellationToken);
        var college = Text("institution", "College");
        var segment = Text("segment", "Segment");
        var offers = Number("offers", "Offers");
        var available = Number("available", "Available");
        var claimed = Number("claimed", "Claimed");
        var expired = Number("expired", "Expired");
        var withdrawn = Number("withdrawn", "Withdrawn by DHE");
        var claimRate = Percent("claimedPercent", "Claimed %");

        int Count(string code, OfferStatus status) => counts.Where(c => c.InstitutionCode == code && c.Status == status).Sum(c => c.Count);

        // Offers counts what students could act on: superseded offers were replaced and withdrawn ones taken back.
        var rows = (await CollegesAsync(input, cancellationToken))
            .Select(c =>
            {
                var open = Count(c.Code, OfferStatus.Available);
                var taken = Count(c.Code, OfferStatus.Claimed);
                var lapsed = Count(c.Code, OfferStatus.Expired);
                var total = open + taken + lapsed;
                return (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
                {
                    [college.Key] = c.ShortName,
                    [segment.Key] = GridLabels.LabelOf(c.Segment),
                    [offers.Key] = total,
                    [available.Key] = open,
                    [claimed.Key] = taken,
                    [expired.Key] = lapsed,
                    [withdrawn.Key] = Count(c.Code, OfferStatus.Withdrawn),
                    [claimRate.Key] = OverviewService.Percent(taken, total),
                };
            })
            .ToList();

        var totals = Sums(rows, offers, available, claimed, expired, withdrawn);
        totals[claimRate.Key] = OverviewService.Percent((int)totals[claimed.Key], (int)totals[offers.Key]);

        return new ReportBody(
            [await TermFilterAsync(cancellationToken), .. await CollegeFiltersAsync(input, cancellationToken)],
            Applied(input, college: true),
            new ChartSpecDto(ChartStackedBar, college.Key, [Series(available), Series(claimed), Series(expired)]),
            [college, segment, offers, available, claimed, expired, withdrawn, claimRate],
            rows,
            totals);
    }

    // ---------- Claims Activity ----------

    private async Task<ReportBody> ClaimsActivityAsync(ReportInput input, CancellationToken cancellationToken)
    {
        // The range defaults to the 30 days ending today (or ending on "to").
        var last = input.To ?? _clock.EasternToday;
        var first = input.From ?? last.AddDays(1 - DefaultDays);
        var view = await _reports.GetClaimsActivityAsync(EasternTime.StartOfDayUtc(first), EasternTime.EndOfDayUtc(last), input.Scope, cancellationToken);

        var date = new ReportColumnDto("date", "Date", ReportColumnTypes.Date);
        var submitted = Number("submitted", "Claims submitted");
        var withdrawn = Number("withdrawn", "Claims withdrawn");
        var submittedBy = ByEasternDate(view.Submitted);
        var withdrawnBy = ByEasternDate(view.Withdrawn);

        var rows = Enumerable.Range(0, last.DayNumber - first.DayNumber + 1)
            .Select(offset => first.AddDays(offset))
            .Select(day => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
            {
                [date.Key] = day,
                [submitted.Key] = submittedBy.GetValueOrDefault(day),
                [withdrawn.Key] = withdrawnBy.GetValueOrDefault(day),
            })
            .ToList();

        return new ReportBody(
            [DatesFilter(), .. await CollegeFiltersAsync(input, cancellationToken)],
            Applied(input with { From = first, To = last }, term: false, dates: true, college: true),
            new ChartSpecDto(ChartLine, date.Key, [Series(submitted), Series(withdrawn)]),
            [date, submitted, withdrawn],
            rows,
            Sums(rows, submitted, withdrawn));
    }

    private static Dictionary<DateOnly, int> ByEasternDate(IReadOnlyList<HourCount> hours) =>
        hours.GroupBy(h => EasternTime.DateOf(h.HourUtc)).ToDictionary(g => g.Key, g => g.Sum(h => h.Count));

    // ---------- Institution Activity ----------

    private async Task<ReportBody> InstitutionActivityAsync(ReportInput input, CancellationToken cancellationToken)
    {
        var view = await _reports.GetInstitutionActivityAsync(
            input.TermId,
            input.From is { } from ? EasternTime.StartOfDayUtc(from) : null,
            input.To is { } to ? EasternTime.EndOfDayUtc(to) : null,
            input.Scope,
            cancellationToken);
        var college = Text("institution", "College");
        var segment = Text("segment", "Segment");
        var claims = Number("claims", "Claims submitted");
        var waiting = Number("waiting", "Waiting to send");
        var delivered = Number("delivered", "Delivered");
        var acknowledged = Number("acknowledged", "Acknowledged");
        var withdrawn = Number("withdrawn", "Withdrawn");
        var failed = Number("failedDeliveries", "Failed deliveries");
        var acknowledgedPercent = Percent("acknowledgedPercent", "Acknowledged %");

        int Count(string code, ClaimStatus status) => view.Claims.Where(c => c.InstitutionCode == code && c.Status == status).Sum(c => c.Count);

        // Acknowledged % is of the claims still standing: a withdrawn claim has nothing left to acknowledge.
        var rows = (await CollegesAsync(input, cancellationToken))
            .Select(c =>
            {
                var total = view.Claims.Where(x => x.InstitutionCode == c.Code).Sum(x => x.Count);
                var gone = Count(c.Code, ClaimStatus.Withdrawn);
                var received = Count(c.Code, ClaimStatus.Acknowledged);
                return (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
                {
                    [college.Key] = c.ShortName,
                    [segment.Key] = GridLabels.LabelOf(c.Segment),
                    [claims.Key] = total,
                    [waiting.Key] = Count(c.Code, ClaimStatus.Submitted),
                    [delivered.Key] = Count(c.Code, ClaimStatus.Delivered),
                    [acknowledged.Key] = received,
                    [withdrawn.Key] = gone,
                    [failed.Key] = view.FailedDeliveries.Where(f => f.InstitutionCode == c.Code).Sum(f => f.Count),
                    [acknowledgedPercent.Key] = OverviewService.Percent(received, total - gone),
                };
            })
            .ToList();

        var totals = Sums(rows, claims, waiting, delivered, acknowledged, withdrawn, failed);
        totals[acknowledgedPercent.Key] = OverviewService.Percent(
            (int)totals[acknowledged.Key], (int)(totals[claims.Key] - totals[withdrawn.Key]));

        return new ReportBody(
            [await TermFilterAsync(cancellationToken), DatesFilter(), .. await CollegeFiltersAsync(input, cancellationToken)],
            Applied(input, dates: true, college: true),
            new ChartSpecDto(ChartStackedBar, college.Key, [Series(waiting), Series(delivered), Series(acknowledged)]),
            [college, segment, claims, waiting, delivered, acknowledged, withdrawn, failed, acknowledgedPercent],
            rows,
            totals);
    }

    // ---------- Offer File Status ----------

    private async Task<ReportBody> OfferFileStatusAsync(ReportInput input, CancellationToken cancellationToken)
    {
        var files = await _reports.GetOfferFilesAsync(input.TermId, input.Status, cancellationToken);
        var columns = new[]
        {
            Number("version", "Version"), Text("fileName", "File"), Text("status", "Status"), Text("current", "Current"),
            new ReportColumnDto("receivedAt", "Received", ReportColumnTypes.DateTime), Number("totalRows", "Rows"), Number("validRows", "Valid"),
            Number("errorRows", "Errors"), Number("duplicateRows", "Duplicates"), new ReportColumnDto("publishedAt", "Published", ReportColumnTypes.DateTime),
            Number("offersCreated", "Offers created"), Number("offersUpdated", "Offers updated"), Number("offersSuperseded", "Offers superseded"),
            Text("uploadedBy", "Uploaded by"),
        };
        var rows = files
            .Select(f => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
            {
                ["version"] = f.Version,
                ["fileName"] = f.FileName,
                ["status"] = GridLabels.LabelOf(f.Status),
                ["current"] = GridLabels.LabelOf(f.IsCurrent),
                ["receivedAt"] = f.ReceivedAt,
                ["totalRows"] = f.TotalRows,
                ["validRows"] = f.ValidRows,
                ["errorRows"] = f.ErrorRows,
                ["duplicateRows"] = f.DuplicateRows,
                ["publishedAt"] = f.PublishedAt,
                ["offersCreated"] = f.OffersCreated,
                ["offersUpdated"] = f.OffersUpdated,
                ["offersSuperseded"] = f.OffersSuperseded,
                ["uploadedBy"] = f.UploadedBy,
            })
            .ToList();

        // Versions of one file are not added together, so there are no totals.
        return new ReportBody(
            [await TermFilterAsync(cancellationToken), new("status", "Status", ReportFilterTypes.Select, EnumOptions<OfferFileStatus>())],
            Applied(input, status: true),
            null,
            columns,
            rows,
            null);
    }

    // ---------- Exceptions Aging ----------

    private async Task<ReportBody> ExceptionsAgingAsync(CancellationToken cancellationToken)
    {
        var today = _clock.EasternToday;
        var view = await _reports.GetWorkItemAgingAsync(today, EasternTime.StartOfDayUtc(today.AddDays(1 - ResolvedWindowDays)), cancellationToken);
        var type = Text("type", "Type");
        var open = Number("open", "Open");
        var fresh = Number("age0to2", "0 to 2 days");
        var week = Number("age3to7", "3 to 7 days");
        var fortnight = Number("age8to14", "8 to 14 days");
        var old = Number("age15Plus", "15 days or more");
        var overdue = Number("overdue", "Overdue");
        var high = Number("highPriority", "High priority");
        var resolved = Number("resolved", $"Resolved in the last {ResolvedWindowDays} days");
        var averageDays = Number("averageDaysToResolve", "Average days to resolve");

        // Age is in Eastern days since the item was opened (today's items are 0 days old).
        int Age(DateTime createdHourUtc) => today.DayNumber - EasternTime.DateOf(createdHourUtc).DayNumber;

        var rows = Enum.GetValues<WorkItemType>()
            .Select(t =>
            {
                var items = view.Open.Where(o => o.Type == t).ToList();
                int Aged(int min, int max) => items.Where(o => Age(o.CreatedHourUtc) is var age && age >= min && age <= max).Sum(o => o.Count);
                var done = view.Resolved.Where(r => r.Type == t).ToList();
                return (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>
                {
                    [type.Key] = OverviewService.WorkItemLabels[t],
                    [open.Key] = items.Sum(o => o.Count),
                    [fresh.Key] = Aged(int.MinValue, 2),
                    [week.Key] = Aged(3, 7),
                    [fortnight.Key] = Aged(8, 14),
                    [old.Key] = Aged(15, int.MaxValue),
                    [overdue.Key] = items.Where(o => o.Overdue).Sum(o => o.Count),
                    [high.Key] = items.Where(o => o.HighPriority).Sum(o => o.Count),
                    [resolved.Key] = done.Count,
                    [averageDays.Key] = AverageDays(done),
                };
            })
            .ToList();

        var totals = Sums(rows, open, fresh, week, fortnight, old, overdue, high, resolved);
        if (AverageDays(view.Resolved) is { } overall) totals[averageDays.Key] = overall;

        return new ReportBody(
            [],
            new Dictionary<string, string>(),
            new ChartSpecDto(ChartStackedBar, type.Key, [Series(fresh), Series(week), Series(fortnight), Series(old)]),
            [type, open, fresh, week, fortnight, old, overdue, high, resolved, averageDays],
            rows,
            totals);
    }

    /// <summary>The mean time from opened to resolved, in days to one decimal; null when nothing was resolved.</summary>
    private static decimal? AverageDays(IReadOnlyCollection<ResolvedWorkItem> items) =>
        items.Count == 0
            ? null
            : Math.Round((decimal)items.Average(i => (i.ResolvedAt - i.CreatedAt).TotalDays), 1, MidpointRounding.AwayFromZero);
}
