using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Admin;

// A pending item is either a brand-new item (ReplacesItemId == null) or a price change for OldPrice.
public record PendingItemRow(MenuItem Item, string CatererName, string MenuName, string MenuTypeName, decimal? OldPrice);

public class MenuApprovalsHandler(AppDbContext db)
{
    public async Task<List<PendingItemRow>> GetPendingAsync()
    {
        var pending = await db.MenuItems
            .Where(i => i.Status == EntityStatus.Pending)
            .Include(i => i.Caterer)
            .Include(i => i.MenuType).ThenInclude(t => t.Menu)
            .OrderBy(i => i.CreatedDate)
            .ToListAsync();

        var replacedIds = pending.Where(i => i.ReplacesItemId != null).Select(i => i.ReplacesItemId!.Value).ToList();
        var oldPrices = await db.MenuItems.Where(i => replacedIds.Contains(i.ItemId))
            .ToDictionaryAsync(i => i.ItemId, i => i.Price);

        return pending.Select(i => new PendingItemRow(
            i, i.Caterer.CatererName, i.MenuType.Menu.MenuName, i.MenuType.MenuTypeName,
            i.ReplacesItemId is int rid && oldPrices.TryGetValue(rid, out var p) ? p : null)).ToList();
    }

    public async Task ApproveAsync(int itemId, int? actingUserId)
    {
        var item = await db.MenuItems.FirstOrDefaultAsync(i => i.ItemId == itemId && i.Status == EntityStatus.Pending);
        if (item is null) return;

        if (item.ReplacesItemId is int originalId)
        {
            // Price change: apply the new price to the live item, drop the transient proposal.
            var original = await db.MenuItems.FirstOrDefaultAsync(i => i.ItemId == originalId);
            if (original is not null)
            {
                original.Price = item.Price;
                db.AddAudit(actingUserId, "menuitem.pricechange.approve", nameof(MenuItem), originalId.ToString(),
                    $"new price {item.Price}");
                db.MenuItems.Remove(item);
            }
        }
        else
        {
            item.Status = EntityStatus.Active;
            db.AddAudit(actingUserId, "menuitem.approve", nameof(MenuItem), itemId.ToString(), null);
        }
        await db.SaveChangesAsync();
    }

    public async Task RejectAsync(int itemId, string reason, int? actingUserId)
    {
        var item = await db.MenuItems.FirstOrDefaultAsync(i => i.ItemId == itemId && i.Status == EntityStatus.Pending);
        if (item is null) return;
        item.Status = EntityStatus.Rejected;
        db.AddAudit(actingUserId, "menuitem.reject", nameof(MenuItem), itemId.ToString(), reason);
        await db.SaveChangesAsync();
    }
}
