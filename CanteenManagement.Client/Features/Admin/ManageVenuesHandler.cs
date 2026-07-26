using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.EntityFrameworkCore;

namespace CanteenManagement.Client.Features.Admin;

public class ManageVenuesHandler(AppDbContext db)
{
    public Task<List<Venue>> GetAllAsync() =>
        db.Venues.Where(v => v.Status != EntityStatus.Inactive)
            .OrderBy(v => v.VenueName).ToListAsync();

    public async Task CreateAsync(string name, string location, string? actingUser, int? actingUserId)
    {
        var venue = new Venue
        {
            VenueName = name.Trim(),
            Location = location.Trim(),
            Status = EntityStatus.Active,
            CreatedBy = actingUser,
            CreatedDate = DateTime.Now,
        };
        db.Venues.Add(venue);
        db.AddAudit(actingUserId, "venue.create", nameof(Venue), "new", venue.VenueName);
        await db.SaveChangesAsync();
    }

    public async Task UpdateAsync(int id, string name, string location, int? actingUserId)
    {
        var venue = await db.Venues.FirstOrDefaultAsync(v => v.VenueId == id);
        if (venue is null) return;
        venue.VenueName = name.Trim();
        venue.Location = location.Trim();
        db.AddAudit(actingUserId, "venue.update", nameof(Venue), id.ToString(), venue.VenueName);
        await db.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id, int? actingUserId)
    {
        var venue = await db.Venues.FirstOrDefaultAsync(v => v.VenueId == id);
        if (venue is null) return;
        venue.Status = EntityStatus.Inactive; // soft delete
        db.AddAudit(actingUserId, "venue.delete", nameof(Venue), id.ToString(), null);
        await db.SaveChangesAsync();
    }
}
