using CanteenManagement.Client.Features.Approvals;
using CanteenManagement.Client.Features.Approvals.HrQueue;
using CanteenManagement.Client.Features.Approvals.LeadQueue;
using CanteenManagement.Client.Features.Caterer.Orders;
using CanteenManagement.Client.Features.Requests.CreateRequest;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.Extensions.Configuration;

namespace CanteenManagement.Tests;

// Seeds a common cast (lead, staff under lead, senior, HR user, caterer+menu+item, venue) and
// exposes helpers to submit a request and drive it through the real handlers.
public static class Scenario
{
    public record Ids(string LeadEmpNo, string StaffEmpNo, string SeniorEmpNo,
        int CatererId, int CatererUserId, int HrUserId, int MenuId, int ItemId, int VenueId, decimal ItemPrice);

    public static Ids Build(AppDbContext db, decimal itemPrice = 100m)
    {
        Seed.Employee(db, "EMPLEAD", "Lead Person", grade: 6, designation: "Manager");
        Seed.Employee(db, "EMPSTAFF", "Staff Person", grade: 4, reportsTo: "EMPLEAD");
        Seed.Employee(db, "EMPSENIOR", "Senior Person", grade: 8); // no reports_to
        Seed.Employee(db, "EMPHR", "HR Person", grade: 6, designation: "HR Manager");
        var hrUser = Seed.User(db, "hruser", RoleName.HR, empNo: "EMPHR");
        var caterer = Seed.Caterer(db, "Cat A");
        var catUser = Seed.User(db, "cata", RoleName.Caterer, catererId: caterer.CatererId);
        var (menu, _, item) = Seed.MenuWithItem(db, caterer.CatererId, price: itemPrice);
        var venue = Seed.Venue(db);
        return new Ids("EMPLEAD", "EMPSTAFF", "EMPSENIOR", caterer.CatererId, catUser.UserId, hrUser.UserId,
            menu.MenuId, item.ItemId, venue.VenueId, itemPrice);
    }

    public static CreateRequestInput BuildInput(string initiatorEmpNo, Ids ids, int qty = 2) => new()
    {
        Title = "Event",
        EventDate = DateOnly.FromDateTime(DateTime.Today.AddDays(1)),
        EventTime = new TimeOnly(12, 0),
        VenueId = ids.VenueId,
        MealMenuId = ids.MenuId,
        CatererId = ids.CatererId,
        InitiatorEmpNo = initiatorEmpNo,
        Quantities = new Dictionary<int, int> { [ids.ItemId] = qty },
        Vips = [new VipInput { Name = "VIP" }],
    };

    public static Task<(string RequestId, RequestStatus Status)> Submit(TestDb t, IConfiguration config,
        string initiatorEmpNo, Ids ids, int qty = 2) =>
        new CreateRequestHandler(t.Factory, config, t.Notifier).SubmitAsync(BuildInput(initiatorEmpNo, ids, qty), null);

    // Lifecycle helpers (actor ids come from the seeded users where role is re-verified).
    public static Task<DecisionOutcome> LeadApprove(TestDb t, string id, string leadEmpNo) =>
        new LeadQueueHandler(t.Factory, t.Notifier).DecideAsync(id, leadEmpNo, 1, approve: true, comment: null);

    public static Task<DecisionOutcome> HrApprove(TestDb t, string id, Ids ids) =>
        new HrQueueHandler(t.Factory, t.Notifier).DecideAsync(id, ids.HrUserId, approve: true, comment: null);

    public static Task<DecisionOutcome> CatererAccept(TestDb t, string id, int catererId) =>
        new CatererOrdersHandler(t.Factory, t.Notifier).AcceptAsync(id, catererId, 1);

    public static Task<DecisionOutcome> CatererAdvance(TestDb t, string id, int catererId) =>
        new CatererOrdersHandler(t.Factory, t.Notifier).AdvanceAsync(id, catererId, 1);

    // Drives a staff request all the way to Completed.
    public static async Task<string> ToCompleted(TestDb t, IConfiguration config, Ids ids)
    {
        var (id, _) = await Submit(t, config, ids.StaffEmpNo, ids);
        await LeadApprove(t, id, ids.LeadEmpNo);
        await HrApprove(t, id, ids);
        await CatererAccept(t, id, ids.CatererId);
        await CatererAdvance(t, id, ids.CatererId); // InPreparation
        await CatererAdvance(t, id, ids.CatererId); // Served
        await CatererAdvance(t, id, ids.CatererId); // Completed
        return id;
    }
}
