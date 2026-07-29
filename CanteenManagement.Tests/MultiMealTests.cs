using CanteenManagement.Client.Features.Admin.MisReports;
using CanteenManagement.Client.Features.Requests.CreateRequest;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CanteenManagement.Tests;

public class MultiMealTests
{
    // Adds a second menu (Breakfast) with one item for the same caterer; returns (menuId, itemId, price).
    private static (int MenuId, int ItemId, decimal Price) SeedSecondMeal(TestDb t, Scenario.Ids ids, decimal price)
    {
        var (menu, _, item) = Seed.MenuWithItem(t.Db, ids.CatererId, menuName: "Breakfast", price: price);
        return (menu.MenuId, item.ItemId, price);
    }

    private static CreateRequestInput TwoMealInput(Scenario.Ids ids, (int MenuId, int ItemId, decimal Price) second,
        int lunchQty, int breakfastQty) => new()
    {
        Title = "VIP visit",
        EventDate = DateOnly.FromDateTime(DateTime.Today.AddDays(1)),
        VenueId = ids.VenueId,
        CatererId = ids.CatererId,
        InitiatorEmpNo = ids.StaffEmpNo,
        AssignedLeadEmpNo = ids.LeadEmpNo,
        Meals =
        [
            new MealInput { MenuId = second.MenuId, ServingTime = new TimeOnly(8, 0), Headcount = 10, Quantities = new() { [second.ItemId] = breakfastQty } },
            new MealInput { MenuId = ids.MenuId, ServingTime = new TimeOnly(13, 0), Headcount = 20, Quantities = new() { [ids.ItemId] = lunchQty } },
        ],
        Vips = [new VipInput { Name = "VIP" }],
    };

    [Fact]
    public async Task MultiMeal_PersistsAllMealsAndItems_WithCorrectMealLinkage()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db, itemPrice: 100m);   // Lunch item = 100
        var second = SeedSecondMeal(t, ids, price: 50m);   // Breakfast item = 50

        var input = TwoMealInput(ids, second, lunchQty: 2, breakfastQty: 3);
        var result = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier).SubmitAsync(input, null);

        Assert.Equal(SubmitError.None, result.Error);
        var db = t.NewContext();
        var meals = await db.EventRequestMeals.Where(m => m.RequestId == result.RequestId).Include(m => m.Menu).ToListAsync();
        Assert.Equal(2, meals.Count);

        var items = await db.EventRequestItems.Where(i => i.RequestId == result.RequestId).ToListAsync();
        Assert.All(items, i => Assert.Contains(meals, m => m.RequestMealId == i.RequestMealId)); // every item tied to a real meal
        var breakfastMeal = meals.Single(m => m.Menu.MenuName == "Breakfast");
        Assert.Equal(3, items.Single(i => i.RequestMealId == breakfastMeal.RequestMealId).Quantity);
        Assert.Equal(new TimeOnly(8, 0), breakfastMeal.ServingTime);
        Assert.Equal(10, breakfastMeal.Headcount);
    }

    [Fact]
    public async Task MultiMeal_TotalCost_IsSumOfBothMeals()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db, itemPrice: 100m);
        var second = SeedSecondMeal(t, ids, price: 50m);

        var result = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier)
            .SubmitAsync(TwoMealInput(ids, second, lunchQty: 2, breakfastQty: 3), null); // 2*100 + 3*50 = 350

        var cost = (await t.NewContext().EventRequests.FindAsync(result.RequestId))!.EstimatedCost;
        Assert.Equal(350m, cost);
    }

    [Fact]
    public async Task SelectedMeal_WithNoItems_IsRejected_AndNothingPersists()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);
        var second = SeedSecondMeal(t, ids, price: 50m);

        var input = TwoMealInput(ids, second, lunchQty: 2, breakfastQty: 0); // breakfast meal empty
        var result = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier).SubmitAsync(input, null);

        Assert.Equal(SubmitError.MealEmpty, result.Error);
        Assert.False(await t.NewContext().EventRequests.AnyAsync()); // transaction rolled back — no orphans
    }

    [Fact]
    public async Task SingleMeal_StillWorks_AsBefore()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);

        var (id, status) = await Scenario.Submit(t, TestDb.Config(7), ids.StaffEmpNo, ids);

        Assert.Equal(RequestStatus.PendingLead, status);
        Assert.Single(await t.NewContext().EventRequestMeals.Where(m => m.RequestId == id).ToListAsync());
    }

    [Fact]
    public async Task DuplicateMenuId_AcrossMeals_IsRejected()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db);

        var input = Scenario.BuildInput(ids.StaffEmpNo, ids);
        input.Meals.Add(new MealInput
        {
            MenuId = ids.MenuId, // same menu as the meal Scenario.BuildInput already added
            ServingTime = new TimeOnly(13, 0),
            Headcount = 1,
            Quantities = new Dictionary<int, int> { [ids.ItemId] = 1 },
        });

        var result = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier).SubmitAsync(input, null);

        Assert.Equal(SubmitError.DuplicateMeal, result.Error);
        Assert.False(await t.NewContext().EventRequests.AnyAsync());
    }

    [Fact]
    public async Task DeletingRequest_CascadesToMealsAndItems()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db, itemPrice: 100m);
        var second = SeedSecondMeal(t, ids, price: 50m);
        var result = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier)
            .SubmitAsync(TwoMealInput(ids, second, lunchQty: 2, breakfastQty: 3), null);

        var db = t.NewContext();
        db.EventRequests.Remove((await db.EventRequests.FindAsync(result.RequestId))!);
        await db.SaveChangesAsync();

        var after = t.NewContext();
        Assert.False(await after.EventRequestMeals.AnyAsync(m => m.RequestId == result.RequestId));
        Assert.False(await after.EventRequestItems.AnyAsync(i => i.RequestId == result.RequestId));
    }

    [Fact]
    public async Task MisReport_CountsEachMealSeparately_WithoutDoubleCountingCost()
    {
        using var t = new TestDb();
        var ids = Scenario.Build(t.Db, itemPrice: 100m);
        var second = SeedSecondMeal(t, ids, price: 50m);
        await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier)
            .SubmitAsync(TwoMealInput(ids, second, lunchQty: 2, breakfastQty: 3), null); // cost 350

        var report = await new MisReportsHandler(t.Db).GetReportAsync(null, null);

        Assert.Equal(1, report.ByMeal.Single(m => m.Key == "Lunch").Count);
        Assert.Equal(1, report.ByMeal.Single(m => m.Key == "Breakfast").Count);
        // Cost is per request, so the caterer total is the single request's cost, not doubled.
        Assert.Equal(350m, report.ByCaterer.Single().Total);
    }
}
