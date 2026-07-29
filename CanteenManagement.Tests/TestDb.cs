using CanteenManagement.Client.Features.Realtime;
using CanteenManagement.Shared.Data;
using CanteenManagement.Shared.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace CanteenManagement.Tests;

// A throwaway SQLite in-memory database, schema built from the EF model (EnsureCreated).
// The connection stays open for the fixture's lifetime so the :memory: db persists.
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _conn;
    public AppDbContext Db { get; }
    public IDbContextFactory<AppDbContext> Factory { get; }
    public RequestChangeNotifier Notifier { get; } = new();

    public TestDb()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        Db = NewContext();
        Db.Database.EnsureCreated();
        Seed.Roles(Db);
        Factory = new TestDbFactory(_conn);
    }

    public AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);

    public static IConfiguration Config(int autoSkipLeadMinGrade) =>
        new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Workflow:AutoSkipLeadMinGrade"] = autoSkipLeadMinGrade.ToString() }).Build();

    public void Dispose()
    {
        Db.Dispose();
        _conn.Dispose();
    }
}

// Hands out contexts that share the fixture's single open in-memory connection.
public sealed class TestDbFactory(SqliteConnection conn) : IDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
}

// Seed helpers used across tests.
public static class Seed
{
    public static void Roles(AppDbContext db)
    {
        if (db.Roles.Any()) return;
        db.Roles.AddRange(
            new Role { RoleName = RoleName.Admin },
            new Role { RoleName = RoleName.Employee },
            new Role { RoleName = RoleName.Lead },
            new Role { RoleName = RoleName.HR },
            new Role { RoleName = RoleName.Caterer });
        db.SaveChanges();
    }

    public static Employee Employee(AppDbContext db, string empNo, string name, int grade, string? reportsTo = null,
        EntityStatus status = EntityStatus.Active, string location = "Delhi", string designation = "Officer")
    {
        var e = new Employee { EmpNo = empNo, EmpName = name, Designation = designation, Grade = grade, Location = location, Status = status, ReportsTo = reportsTo };
        db.Employees.Add(e);
        db.SaveChanges();
        return e;
    }

    public static Caterer Caterer(AppDbContext db, string name, EntityStatus status = EntityStatus.Active)
    {
        var c = new Caterer { CatererName = name, Location = "Delhi", Email = name + "@x.com", Mobile = "9", Status = status, CreatedDate = DateTime.Now };
        db.Caterers.Add(c);
        db.SaveChanges();
        return c;
    }

    public static AppUser User(AppDbContext db, string username, RoleName role, string password = "Pass@123",
        string? empNo = null, int? catererId = null, EntityStatus status = EntityStatus.Active)
    {
        var roleId = db.Roles.First(r => r.RoleName == role).RoleId;
        var u = new AppUser
        {
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            RoleId = roleId,
            EmpNo = empNo,
            CatererId = catererId,
            Status = status,
            CreatedDate = DateTime.Now,
        };
        db.AppUsers.Add(u);
        db.SaveChanges();
        return u;
    }

    // Sets (or creates) the single WorkflowSetting row's designated (and optional backup) HR.
    public static void DesignatedHr(AppDbContext db, string? designatedEmpNo, string? backupEmpNo = null)
    {
        var s = db.WorkflowSettings.FirstOrDefault(w => w.SettingId == 1);
        if (s is null) { s = new WorkflowSetting { SettingId = 1 }; db.WorkflowSettings.Add(s); }
        s.DesignatedHrEmpNo = designatedEmpNo;
        s.BackupHrEmpNo = backupEmpNo;
        s.UpdatedOn = DateTime.Now;
        db.SaveChanges();
    }

    public static Venue Venue(AppDbContext db, string name = "Hall A")
    {
        var v = new Venue { VenueName = name, Location = "Delhi", Status = EntityStatus.Active, CreatedDate = DateTime.Now };
        db.Venues.Add(v);
        db.SaveChanges();
        return v;
    }

    // A menu with one type and one item owned by the caterer, at the given status.
    public static (Menu menu, MenuType type, MenuItem item) MenuWithItem(AppDbContext db, int catererId,
        string menuName = "Lunch", decimal price = 100m, EntityStatus itemStatus = EntityStatus.Active)
    {
        var menu = new Menu { MenuName = menuName, Status = EntityStatus.Active, CreatedDate = DateTime.Now };
        db.Menus.Add(menu);
        db.SaveChanges();
        var type = new MenuType { MenuId = menu.MenuId, MenuTypeName = "Mains", Status = EntityStatus.Active, CreatedDate = DateTime.Now };
        db.MenuTypes.Add(type);
        db.SaveChanges();
        var item = new MenuItem { MenuTypeId = type.MenuTypeId, CatererId = catererId, ItemName = "Dish", Price = price, Status = itemStatus, CreatedDate = DateTime.Now };
        db.MenuItems.Add(item);
        db.SaveChanges();
        return (menu, type, item);
    }
}
