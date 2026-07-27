using CanteenManagement.Client.Features.Approvals;
using CanteenManagement.Client.Features.Caterer;
using CanteenManagement.Client.Features.Caterer.Orders;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CanteenManagement.Tests;

public class CatererTests
{
    [Fact]
    public async Task MyMenu_NeverReturnsAnotherCaterersItems()
    {
        using var t = new TestDb();
        var catA = Seed.Caterer(t.Db, "Cat A");
        var catB = Seed.Caterer(t.Db, "Cat B");
        Seed.MenuWithItem(t.Db, catA.CatererId); // A's item
        Seed.MenuWithItem(t.Db, catB.CatererId, menuName: "Tea"); // B's item

        var (groups, _) = await new MyMenuHandler(t.NewContext()).GetMyMenuAsync(catA.CatererId);
        var allItems = groups.SelectMany(g => g.Items).Select(i => i.Item.CatererId).Distinct().ToList();

        Assert.All(allItems, cid => Assert.Equal(catA.CatererId, cid));
    }

    [Fact]
    public async Task MyMenu_EditPrice_OnAnotherCaterersItem_IsRejectedInHandler()
    {
        using var t = new TestDb();
        var catA = Seed.Caterer(t.Db, "Cat A");
        var catB = Seed.Caterer(t.Db, "Cat B");
        var (_, _, itemA) = Seed.MenuWithItem(t.Db, catA.CatererId, price: 100m);

        // Caterer B attempts to change caterer A's item price.
        await new MyMenuHandler(t.NewContext()).EditPriceAsync(catB.CatererId, itemA.ItemId, 1m, "b", 1);

        // No pending proposal created, original untouched.
        Assert.False(await t.NewContext().MenuItems.AnyAsync(i => i.ReplacesItemId == itemA.ItemId));
        Assert.Equal(100m, (await t.NewContext().MenuItems.FindAsync(itemA.ItemId))!.Price);
    }

    [Fact]
    public async Task Orders_AcceptingAnotherCaterersOrder_IsForbidden()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db); // caterer "Cat A" owns the request's menu
        var catB = Seed.Caterer(t.Db, "Cat B");
        var (id, _) = await Scenario.Submit(t.NewContext(), TestDb.Config(7), ids.SeniorEmpNo, ids);
        await Scenario.HrApprove(t, id); // -> PendingCaterer for Cat A

        var outcome = await new CatererOrdersHandler(t.NewContext()).AcceptAsync(id, catB.CatererId, 1);

        Assert.Equal(DecisionOutcome.Forbidden, outcome);
        Assert.Equal(RequestStatus.PendingCaterer, (await t.NewContext().EventRequests.FindAsync(id))!.Status);
    }

    [Fact]
    public async Task Orders_Queue_ScopedToOwnCatererId()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        var catB = Seed.Caterer(t.Db, "Cat B");
        var (id, _) = await Scenario.Submit(t.NewContext(), TestDb.Config(7), ids.SeniorEmpNo, ids);
        await Scenario.HrApprove(t, id); // PendingCaterer for Cat A

        var aQueue = await new CatererOrdersHandler(t.NewContext()).GetPendingAsync(ids.CatererId);
        var bQueue = await new CatererOrdersHandler(t.NewContext()).GetPendingAsync(catB.CatererId);

        Assert.Contains(aQueue, r => r.RequestId == id);
        Assert.DoesNotContain(bQueue, r => r.RequestId == id);
    }

    [Fact]
    public async Task Order_StatusTransitions_MoveForwardOnly()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        var (id, _) = await Scenario.Submit(t.NewContext(), TestDb.Config(7), ids.SeniorEmpNo, ids);
        await Scenario.HrApprove(t, id); // PendingCaterer

        // Can't advance before accepting.
        Assert.Equal(DecisionOutcome.AlreadyDecided, await Scenario.CatererAdvance(t, id, ids.CatererId));

        await Scenario.CatererAccept(t, id, ids.CatererId);
        Assert.Equal(RequestStatus.CatererAccepted, await StatusOf(t, id));
        await Scenario.CatererAdvance(t, id, ids.CatererId);
        Assert.Equal(RequestStatus.InPreparation, await StatusOf(t, id));
        await Scenario.CatererAdvance(t, id, ids.CatererId);
        Assert.Equal(RequestStatus.Served, await StatusOf(t, id));
        await Scenario.CatererAdvance(t, id, ids.CatererId);
        Assert.Equal(RequestStatus.Completed, await StatusOf(t, id));

        // No advance past Completed.
        Assert.Equal(DecisionOutcome.AlreadyDecided, await Scenario.CatererAdvance(t, id, ids.CatererId));
        Assert.Equal(RequestStatus.Completed, await StatusOf(t, id));
    }

    private static async Task<RequestStatus> StatusOf(TestDb t, string id) =>
        (await t.NewContext().EventRequests.FindAsync(id))!.Status;
}
