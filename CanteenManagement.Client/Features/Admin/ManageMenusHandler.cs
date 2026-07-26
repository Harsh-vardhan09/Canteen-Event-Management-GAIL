using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Admin;

public class ManageMenusHandler(AppDbContext db)
{
    public Task<List<Menu>> GetMenusAsync() =>
        db.Menus.Where(m => m.Status != EntityStatus.Inactive)
            .Include(m => m.MenuTypes.Where(t => t.Status != EntityStatus.Inactive))
                .ThenInclude(t => t.Items.Where(i => i.Status != EntityStatus.Inactive))
                .ThenInclude(i => i.Caterer)
            .OrderBy(m => m.MenuId)
            .ToListAsync();

    public Task<List<CanteenManagement.Shared.Domain.Caterer>> GetActiveCaterersAsync() =>
        db.Caterers.Where(c => c.Status == EntityStatus.Active)
            .OrderBy(c => c.CatererName).ToListAsync();

    public async Task CreateMenuAsync(string name, string? actingUser, int? actingUserId)
    {
        db.Menus.Add(new Menu { MenuName = name.Trim(), Status = EntityStatus.Active, CreatedBy = actingUser, CreatedDate = DateTime.Now });
        db.AddAudit(actingUserId, "menu.create", nameof(Menu), "new", name.Trim());
        await db.SaveChangesAsync();
    }

    public async Task DeleteMenuAsync(int menuId, int? actingUserId)
    {
        var menu = await db.Menus.FirstOrDefaultAsync(m => m.MenuId == menuId);
        if (menu is null) return;
        menu.Status = EntityStatus.Inactive;
        db.AddAudit(actingUserId, "menu.delete", nameof(Menu), menuId.ToString(), null);
        await db.SaveChangesAsync();
    }

    public async Task CreateMenuTypeAsync(int menuId, string name, string? actingUser, int? actingUserId)
    {
        db.MenuTypes.Add(new MenuType { MenuId = menuId, MenuTypeName = name.Trim(), Status = EntityStatus.Active, CreatedBy = actingUser, CreatedDate = DateTime.Now });
        db.AddAudit(actingUserId, "menutype.create", nameof(MenuType), "new", $"{menuId}:{name.Trim()}");
        await db.SaveChangesAsync();
    }

    public async Task DeleteMenuTypeAsync(int menuTypeId, int? actingUserId)
    {
        var type = await db.MenuTypes.FirstOrDefaultAsync(t => t.MenuTypeId == menuTypeId);
        if (type is null) return;
        type.Status = EntityStatus.Inactive;
        db.AddAudit(actingUserId, "menutype.delete", nameof(MenuType), menuTypeId.ToString(), null);
        await db.SaveChangesAsync();
    }

    // Admin-created/edited items go live immediately (Active), no approval queue.
    public async Task CreateItemAsync(int menuTypeId, int catererId, string name, string? size, decimal price, string? actingUser, int? actingUserId)
    {
        db.MenuItems.Add(new MenuItem
        {
            MenuTypeId = menuTypeId,
            CatererId = catererId,
            ItemName = name.Trim(),
            Size = string.IsNullOrWhiteSpace(size) ? null : size.Trim(),
            Price = price,
            Status = EntityStatus.Active,
            CreatedBy = actingUser,
            CreatedDate = DateTime.Now,
        });
        db.AddAudit(actingUserId, "menuitem.create", nameof(MenuItem), "new", $"{name.Trim()} @ {price}");
        await db.SaveChangesAsync();
    }

    public async Task UpdateItemPriceAsync(int itemId, decimal price, int? actingUserId)
    {
        var item = await db.MenuItems.FirstOrDefaultAsync(i => i.ItemId == itemId);
        if (item is null) return;
        item.Price = price;
        item.Status = EntityStatus.Active; // admin edits are live
        db.AddAudit(actingUserId, "menuitem.updateprice", nameof(MenuItem), itemId.ToString(), price.ToString());
        await db.SaveChangesAsync();
    }

    public async Task DeleteItemAsync(int itemId, int? actingUserId)
    {
        var item = await db.MenuItems.FirstOrDefaultAsync(i => i.ItemId == itemId);
        if (item is null) return;
        item.Status = EntityStatus.Inactive;
        db.AddAudit(actingUserId, "menuitem.delete", nameof(MenuItem), itemId.ToString(), null);
        await db.SaveChangesAsync();
    }
}
