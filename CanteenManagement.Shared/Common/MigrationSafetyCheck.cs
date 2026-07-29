using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Shared.Common;

// Post-migration / post-backfill data-integrity check for the workflow tables. Run it (e.g. from
// a test, or a one-off call against the real connection string) after applying migrations.
public static class MigrationSafetyCheck
{
    // Whether a request has passed through (or is at) the HR stage — i.e. every status except
    // Submitted, PendingLead, RejectedByLead and CancelledByAdmin (which can happen from any stage).
    private static bool IsAtOrPastHrStage(RequestStatus s) => s is
        RequestStatus.PendingHR or RequestStatus.PendingCaterer or RequestStatus.CatererAccepted or
        RequestStatus.InPreparation or RequestStatus.Served or RequestStatus.Completed or
        RequestStatus.RejectedByHR or RequestStatus.DeclinedByCaterer;

    public static async Task<List<string>> FindViolationsAsync(AppDbContext db)
    {
        var violations = new List<string>();

        // Any request that went through the Lead stage (has a Lead approval row) must have a lead stamped.
        var missingLead = await db.EventRequests
            .Where(r => r.AssignedLeadEmpNo == null && r.Approvals.Any(a => a.Stage == ApprovalStage.Lead))
            .Select(r => r.RequestId).ToListAsync();
        violations.AddRange(missingLead.Select(id => $"{id}: has a Lead approval row but assigned_lead_emp_no is null"));

        var missingHr = (await db.EventRequests
            .Where(r => r.AssignedHrEmpNo == null)
            .Select(r => new { r.RequestId, r.Status }).ToListAsync())
            .Where(r => IsAtOrPastHrStage(r.Status)).Select(r => r.RequestId).ToList();
        violations.AddRange(missingHr.Select(id => $"{id}: status is at or past PendingHR but assigned_hr_emp_no is null"));

        var mealIds = db.EventRequestMeals.Select(m => m.RequestMealId);
        var orphanItems = await db.EventRequestItems
            .Where(i => !mealIds.Contains(i.RequestMealId))
            .Select(i => i.LineId).ToListAsync();
        violations.AddRange(orphanItems.Select(id => $"event_request_item {id}: request_meal_id does not reference an existing meal"));

        var requestIds = db.EventRequests.Select(r => r.RequestId);
        var orphanMeals = await db.EventRequestMeals
            .Where(m => !requestIds.Contains(m.RequestId))
            .Select(m => m.RequestMealId).ToListAsync();
        violations.AddRange(orphanMeals.Select(id => $"event_request_meal {id}: request_id does not reference an existing request"));

        return violations;
    }
}
