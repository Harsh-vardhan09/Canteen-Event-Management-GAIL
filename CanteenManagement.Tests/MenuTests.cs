using CanteenManagement.Client.Features.Caterer;
using CanteenManagement.Client.Features.Requests.CreateRequest;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CanteenManagement.Tests;

public class MenuTests
{
    [Fact]
    public async Task CatererAddedItem_SavesAsPending_AndIsExcludedFromInitiatorMenu()
    {
        using var t = new TestDb();
        var caterer = Seed.Caterer(t.Db, "Cat A");
        var (menu, type, activeItem) = Seed.MenuWithItem(t.Db, caterer.CatererId, price: 100m);

        // Caterer submits a new item -> should be Pending.
        await new MyMenuHandler(t.NewContext()).AddItemAsync(caterer.CatererId, type.MenuTypeId, "New Dish", "Plate", 55m, "cat", 1);

        var added = await t.NewContext().MenuItems.SingleAsync(i => i.ItemName == "New Dish");
        Assert.Equal(EntityStatus.Pending, added.Status);

        // The initiator's menu (Active items only) must exclude the pending item.
        var groups = await new CreateRequestHandler(t.Factory, TestDb.Config(7), t.Notifier).GetMenuItemsAsync(menu.MenuId, caterer.CatererId);
        var itemIds = groups.SelectMany(g => g.Items).Select(i => i.ItemId).ToList();

        Assert.Contains(activeItem.ItemId, itemIds);
        Assert.DoesNotContain(added.ItemId, itemIds);
    }
}
