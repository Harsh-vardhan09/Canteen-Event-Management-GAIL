using CanteenManagement.Client.Features.Approvals;
using CanteenManagement.Client.Features.Approvals.HrQueue;
using CanteenManagement.Client.Features.Approvals.LeadQueue;
using CanteenManagement.Client.Features.Caterer.Orders;
using CanteenManagement.Client.Features.Requests.CreateRequest;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.Extensions.Configuration;

namespace CanteenManagement.Tests;

// Seeds a common cast (lead, staff under lead, senior, caterer+menu+item, venue) and
// exposes a helper to submit a request through the real CreateRequestHandler.
public static class Scenario
{
    public record Ids(string LeadEmpNo, string StaffEmpNo, string SeniorEmpNo,
        int CatererId, int CatererUserId, int MenuId, int ItemId, int VenueId, decimal ItemPrice);

    public static Ids Build(AppDbContext db, decimal itemPrice = 100m)
    {
        Seed.Employee(db, "EMPLEAD", "Lead Person", grade: 6);
        Seed.Employee(db, "EMPSTAFF", "Staff Person", grade: 4, reportsTo: "EMPLEAD");
        Seed.Employee(db, "EMPSENIOR", "Senior Person", grade: 8); // no reports_to
        var caterer = Seed.Caterer(db, "Cat A");
        var catUser = Seed.User(db, "cata", RoleName.Caterer, catererId: caterer.CatererId);
        var (menu, _, item) = Seed.MenuWithItem(db, caterer.CatererId, price: itemPrice);
        var venue = Seed.Venue(db);
        return new Ids("EMPLEAD", "EMPSTAFF", "EMPSENIOR", caterer.CatererId, catUser.UserId, menu.MenuId, item.ItemId, venue.VenueId, itemPrice);
    }

    public static Task<(string RequestId, RequestStatus Status)> Submit(AppDbContext db, IConfiguration config,
        string initiatorEmpNo, Ids ids, int qty = 2)
    {
        var input = new CreateRequestInput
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
        return new CreateRequestHandler(db, config).SubmitAsync(input, actingUserId: null);
    }

    // Lifecycle helpers — each uses a fresh context (FK enforcement is off in SQLite, so actor id 1 is fine).
    public static Task<DecisionOutcome> LeadApprove(TestDb t, string id, string leadEmpNo) =>
        new LeadQueueHandler(t.NewContext()).DecideAsync(id, leadEmpNo, 1, approve: true, comment: null);

    public static Task<DecisionOutcome> HrApprove(TestDb t, string id) =>
        new HrQueueHandler(t.NewContext()).DecideAsync(id, 1, approve: true, comment: null);

    public static Task<DecisionOutcome> CatererAccept(TestDb t, string id, int catererId) =>
        new CatererOrdersHandler(t.NewContext()).AcceptAsync(id, catererId, 1);

    public static Task<DecisionOutcome> CatererAdvance(TestDb t, string id, int catererId) =>
        new CatererOrdersHandler(t.NewContext()).AdvanceAsync(id, catererId, 1);

    // Drives a staff request all the way to Completed.
    public static async Task<string> ToCompleted(TestDb t, IConfiguration config, Ids ids)
    {
        var (id, _) = await Submit(t.NewContext(), config, ids.StaffEmpNo, ids);
        await LeadApprove(t, id, ids.LeadEmpNo);
        await HrApprove(t, id);
        await CatererAccept(t, id, ids.CatererId);
        await CatererAdvance(t, id, ids.CatererId); // InPreparation
        await CatererAdvance(t, id, ids.CatererId); // Served
        await CatererAdvance(t, id, ids.CatererId); // Completed
        return id;
    }
}
