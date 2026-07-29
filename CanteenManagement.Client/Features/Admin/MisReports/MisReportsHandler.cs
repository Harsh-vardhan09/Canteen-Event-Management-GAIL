using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Admin.MisReports;

public record Count2(string Key, int Count);
public record CostGroup(string Key, int Count, decimal Total, decimal Average);
public record Turnaround(string Stage, double? AvgHours, int Samples);
public record CatererPerf(string Caterer, int Handled, int Declined, double DeclineRate, double? AvgRating);
public record VipStat(string Vip, int Visits, decimal AssociatedCost);
public record MisRawRow(string RequestId, DateOnly EventDate, string Status, string Initiator, string Location, string Caterer, decimal EstimatedCost, int VipCount);

public record MisReport(
    DateOnly? From, DateOnly? To,
    List<Count2> ByStatus, List<Count2> ByMonth, List<Count2> ByMeal,
    List<CostGroup> ByLocation, List<CostGroup> ByCaterer,
    List<Turnaround> Turnarounds, List<CatererPerf> CatererPerformance,
    List<VipStat> Vips, List<MisRawRow> Rows);

public class MisReportsHandler(AppDbContext db)
{
    // ponytail: aggregates computed in memory over the filtered set — fine for internal volumes.
    public async Task<MisReport> GetReportAsync(DateOnly? from, DateOnly? to)
    {
        var q = db.EventRequests
            .Include(r => r.Initiator).Include(r => r.Caterer).Include(r => r.Vips).Include(r => r.Approvals)
            .AsQueryable();
        if (from is not null) q = q.Where(r => r.EventDate >= from);
        if (to is not null) q = q.Where(r => r.EventDate <= to);
        var reqs = await q.ToListAsync();

        var ids = reqs.Select(r => r.RequestId).ToList();
        var ratingByReq = await db.RequestReviews.Where(rv => ids.Contains(rv.RequestId))
            .ToDictionaryAsync(rv => rv.RequestId, rv => (int)rv.Rating);

        var byStatus = reqs.GroupBy(r => r.Status.ToString()).OrderBy(g => g.Key)
            .Select(g => new Count2(g.Key, g.Count())).ToList();

        var byMonth = reqs.GroupBy(r => r.EventDate.ToString("yyyy-MM")).OrderBy(g => g.Key)
            .Select(g => new Count2(g.Key, g.Count())).ToList();

        // Each meal counts separately: a Breakfast+Lunch request counts once under each. Meal COUNTS
        // only — cost stays per request (below), so nothing double-counts total cost.
        var meals = await db.EventRequestMeals.Where(m => ids.Contains(m.RequestId)).Include(m => m.Menu).ToListAsync();
        var byMeal = meals.GroupBy(m => m.Menu.MenuName).OrderBy(g => g.Key)
            .Select(g => new Count2(g.Key, g.Count())).ToList();

        var byLocation = reqs.GroupBy(r => r.Initiator.Location).OrderBy(g => g.Key)
            .Select(g => new CostGroup(g.Key, g.Count(), g.Sum(x => x.EstimatedCost), Avg(g.Select(x => x.EstimatedCost)))).ToList();

        var byCaterer = reqs.GroupBy(r => r.Caterer.CatererName).OrderBy(g => g.Key)
            .Select(g => new CostGroup(g.Key, g.Count(), g.Sum(x => x.EstimatedCost), Avg(g.Select(x => x.EstimatedCost)))).ToList();

        var turnarounds = new List<Turnaround>
        {
            Stage("Submit → Lead", reqs, r => r.CreatedDate, r => Decided(r, ApprovalStage.Lead)),
            Stage("Lead → HR", reqs, r => Decided(r, ApprovalStage.Lead), r => Decided(r, ApprovalStage.HR)),
            Stage("HR → Caterer", reqs, r => Decided(r, ApprovalStage.HR), r => Decided(r, ApprovalStage.Caterer)),
        };

        var catererPerf = reqs.GroupBy(r => r.Caterer.CatererName).OrderBy(g => g.Key).Select(g =>
        {
            var acted = g.Where(r => Decided(r, ApprovalStage.Caterer) != null).ToList();
            var declined = acted.Count(r => r.Approvals.Any(a => a.Stage == ApprovalStage.Caterer && a.Decision == DecisionType.Rejected));
            var ratings = g.Where(r => ratingByReq.ContainsKey(r.RequestId)).Select(r => (double)ratingByReq[r.RequestId]).ToList();
            return new CatererPerf(g.Key, acted.Count, declined,
                acted.Count == 0 ? 0 : Math.Round(100.0 * declined / acted.Count, 1),
                ratings.Count == 0 ? null : Math.Round(ratings.Average(), 2));
        }).ToList();

        var vips = reqs.SelectMany(r => r.Vips.Select(v => new { v.VipName, r.EstimatedCost }))
            .GroupBy(x => x.VipName).OrderByDescending(g => g.Count())
            .Select(g => new VipStat(g.Key, g.Count(), g.Sum(x => x.EstimatedCost))).ToList();

        var rows = reqs.OrderByDescending(r => r.CreatedDate).Select(r => new MisRawRow(
            r.RequestId, r.EventDate, r.Status.ToString(), r.Initiator.EmpName, r.Initiator.Location,
            r.Caterer.CatererName, r.EstimatedCost, r.Vips.Count)).ToList();

        return new MisReport(from, to, byStatus, byMonth, byMeal, byLocation, byCaterer, turnarounds, catererPerf, vips, rows);
    }

    private static decimal Avg(IEnumerable<decimal> xs)
    {
        var list = xs.ToList();
        return list.Count == 0 ? 0 : Math.Round(list.Average(), 2);
    }

    private static DateTime? Decided(EventRequest r, ApprovalStage stage) =>
        r.Approvals.FirstOrDefault(a => a.Stage == stage && a.Decision != DecisionType.Pending)?.DecidedOn;

    private static Turnaround Stage(string name, List<EventRequest> reqs, Func<EventRequest, DateTime?> start, Func<EventRequest, DateTime?> end)
    {
        var spans = reqs.Select(r => (start(r), end(r)))
            .Where(t => t.Item1 is not null && t.Item2 is not null)
            .Select(t => (t.Item2!.Value - t.Item1!.Value).TotalHours)
            .ToList();
        return new Turnaround(name, spans.Count == 0 ? null : Math.Round(spans.Average(), 1), spans.Count);
    }

    public byte[] ToExcel(MisReport r)
    {
        using var wb = new XLWorkbook();
        Sheet(wb, "By Status", ["Status", "Count"], r.ByStatus.Select(x => new object[] { x.Key, x.Count }));
        Sheet(wb, "By Month", ["Month", "Count"], r.ByMonth.Select(x => new object[] { x.Key, x.Count }));
        Sheet(wb, "By Meal", ["Meal", "Count"], r.ByMeal.Select(x => new object[] { x.Key, x.Count }));
        Sheet(wb, "By Location", ["Location", "Count", "Total", "Average"], r.ByLocation.Select(x => new object[] { x.Key, x.Count, x.Total, x.Average }));
        Sheet(wb, "By Caterer", ["Caterer", "Count", "Total", "Average"], r.ByCaterer.Select(x => new object[] { x.Key, x.Count, x.Total, x.Average }));
        Sheet(wb, "Turnaround", ["Stage", "Avg hours", "Samples"], r.Turnarounds.Select(x => new object[] { x.Stage, x.AvgHours ?? 0d, x.Samples }));
        Sheet(wb, "Caterer Perf", ["Caterer", "Handled", "Declined", "Decline %", "Avg rating"], r.CatererPerformance.Select(x => new object[] { x.Caterer, x.Handled, x.Declined, x.DeclineRate, x.AvgRating ?? 0d }));
        Sheet(wb, "VIPs", ["VIP", "Visits", "Associated cost"], r.Vips.Select(x => new object[] { x.Vip, x.Visits, x.AssociatedCost }));
        Sheet(wb, "Requests", ["Request", "Event date", "Status", "Initiator", "Location", "Caterer", "Est. cost", "VIPs"],
            r.Rows.Select(x => new object[] { x.RequestId, x.EventDate.ToString("yyyy-MM-dd"), x.Status, x.Initiator, x.Location, x.Caterer, x.EstimatedCost, x.VipCount }));
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static void Sheet(XLWorkbook wb, string name, string[] headers, IEnumerable<object[]> rows)
    {
        var ws = wb.Worksheets.Add(name);
        for (var c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];
        ws.Row(1).Style.Font.Bold = true;
        var rIdx = 2;
        foreach (var row in rows)
        {
            for (var c = 0; c < row.Length; c++) ws.Cell(rIdx, c + 1).Value = XLCellValue.FromObject(row[c]);
            rIdx++;
        }
        ws.Columns().AdjustToContents();
    }

    // CSV = the raw filtered request rows (the base of the whole view).
    public string ToCsv(MisReport r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Request,Event date,Status,Initiator,Location,Caterer,Est. cost,VIPs");
        foreach (var x in r.Rows)
            sb.AppendLine(string.Join(",", Csv(x.RequestId), x.EventDate.ToString("yyyy-MM-dd"), Csv(x.Status),
                Csv(x.Initiator), Csv(x.Location), Csv(x.Caterer),
                x.EstimatedCost.ToString(CultureInfo.InvariantCulture), x.VipCount.ToString()));
        return sb.ToString();
    }

    private static string Csv(string s) => s.Contains(',') || s.Contains('"')
        ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
