using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Caterer;

// One row per item the caterer owns, plus any pending price proposed against it.
public record MyItemRow(MenuItem Item, decimal? PendingPrice, int? PendingId);
public record MyMenuGroup(string MenuName, string MenuTypeName, int MenuTypeId, List<MyItemRow> Items);

public class MyMenuHandler(AppDbContext db)
{
    public async Task<(List<MyMenuGroup> groups, List<MenuType> allTypes)> GetMyMenuAsync(int catererId)
    {
        // Everything this caterer owns except retired rows. Pending price proposals carry ReplacesItemId.
        var items = await db.MenuItems
            .Where(i => i.CatererId == catererId && i.Status != EntityStatus.Inactive)
            .Include(i => i.MenuType).ThenInclude(t => t.Menu)
            .ToListAsync();

        var proposals = items.Where(i => i.ReplacesItemId != null)
            .ToDictionary(i => i.ReplacesItemId!.Value, i => i);

        // Show Active items and brand-new Pending/Rejected items; price-change proposals attach to their target.
        var visible = items.Where(i => i.ReplacesItemId == null);

        var groups = visible
            .GroupBy(i => new { i.MenuType.Menu.MenuName, i.MenuType.MenuTypeName, i.MenuTypeId })
            .OrderBy(g => g.Key.MenuName).ThenBy(g => g.Key.MenuTypeName)
            .Select(g => new MyMenuGroup(g.Key.MenuName, g.Key.MenuTypeName, g.Key.MenuTypeId,
                g.OrderBy(i => i.ItemName).Select(i =>
                {
                    proposals.TryGetValue(i.ItemId, out var prop);
                    return new MyItemRow(i, prop?.Price, prop?.ItemId);
                }).ToList()))
            .ToList();

        var allTypes = await db.MenuTypes
            .Where(t => t.Status == EntityStatus.Active)
            .Include(t => t.Menu)
            .OrderBy(t => t.Menu.MenuName).ThenBy(t => t.MenuTypeName)
            .ToListAsync();

        return (groups, allTypes);
    }

    public async Task AddItemAsync(int catererId, int menuTypeId, string name, string? size, decimal price, string? actingUser, int? actingUserId)
    {
        db.MenuItems.Add(new MenuItem
        {
            MenuTypeId = menuTypeId,
            CatererId = catererId, // from the authenticated caterer, never the form
            ItemName = name.Trim(),
            Size = string.IsNullOrWhiteSpace(size) ? null : size.Trim(),
            Price = price,
            Status = EntityStatus.Pending,
            CreatedBy = actingUser,
            CreatedDate = DateTime.Now,
        });
        db.AddAudit(actingUserId, "menuitem.submit", nameof(MenuItem), "new", $"{name.Trim()} @ {price}");
        await db.SaveChangesAsync();
    }

    // Creates a Pending price proposal; the live item is untouched until an admin approves.
    public async Task EditPriceAsync(int catererId, int itemId, decimal newPrice, string? actingUser, int? actingUserId)
    {
        var item = await db.MenuItems.FirstOrDefaultAsync(i => i.ItemId == itemId);
        // Ownership enforced here, not just in the UI.
        if (item is null || item.CatererId != catererId || item.Status != EntityStatus.Active)
            return;

        // Replace any existing outstanding proposal for this item.
        var existing = await db.MenuItems
            .Where(i => i.ReplacesItemId == itemId && i.Status == EntityStatus.Pending).ToListAsync();
        db.MenuItems.RemoveRange(existing);

        db.MenuItems.Add(new MenuItem
        {
            MenuTypeId = item.MenuTypeId,
            CatererId = catererId,
            ItemName = item.ItemName,
            Size = item.Size,
            Price = newPrice,
            Status = EntityStatus.Pending,
            ReplacesItemId = itemId,
            CreatedBy = actingUser,
            CreatedDate = DateTime.Now,
        });
        db.AddAudit(actingUserId, "menuitem.pricechange.submit", nameof(MenuItem), itemId.ToString(),
            $"{item.Price} -> {newPrice}");
        await db.SaveChangesAsync();
    }
}
