using CanteenManagement.Shared.Domain;

namespace CanteenManagement.Shared.Data;

public static class DbSeeder
{
    public static void Seed(AppDbContext db)
    {
        if (db.Roles.Any())
            return;

        var now = DateTime.Now;

        var roles = new[]
        {
            new Role { RoleName = RoleName.Admin },
            new Role { RoleName = RoleName.Employee },
            new Role { RoleName = RoleName.Lead },
            new Role { RoleName = RoleName.HR },
            new Role { RoleName = RoleName.Caterer },
        };
        db.Roles.AddRange(roles);

        db.Employees.AddRange(
            new Employee { EmpNo = "EMP001", EmpName = "Arun Mehta", Designation = "General Manager", Grade = 8, Location = "Delhi" },
            new Employee { EmpNo = "EMP002", EmpName = "Priya Sharma", Designation = "DGM (HR)", Grade = 7, Location = "Delhi", ReportsTo = "EMP001" },
            new Employee { EmpNo = "EMP003", EmpName = "Rakesh Gupta", Designation = "Manager", Grade = 6, Location = "Delhi", ReportsTo = "EMP002" },
            new Employee { EmpNo = "EMP004", EmpName = "Sunita Rao", Designation = "Manager", Grade = 6, Location = "Mumbai", ReportsTo = "EMP002" },
            new Employee { EmpNo = "EMP005", EmpName = "Amit Verma", Designation = "Senior Engineer", Grade = 5, Location = "Delhi", ReportsTo = "EMP003" },
            new Employee { EmpNo = "EMP006", EmpName = "Neha Singh", Designation = "Engineer", Grade = 4, Location = "Delhi", ReportsTo = "EMP003" },
            new Employee { EmpNo = "EMP007", EmpName = "Vikram Joshi", Designation = "Engineer", Grade = 4, Location = "Mumbai", ReportsTo = "EMP004" },
            new Employee { EmpNo = "EMP008", EmpName = "Kavita Nair", Designation = "Officer", Grade = 3, Location = "Mumbai", ReportsTo = "EMP004" },
            new Employee { EmpNo = "EMP009", EmpName = "Suresh Patil", Designation = "Senior Officer", Grade = 5, Location = "Delhi", ReportsTo = "EMP003" },
            new Employee { EmpNo = "EMP010", EmpName = "Anjali Das", Designation = "Officer", Grade = 3, Location = "Delhi", ReportsTo = "EMP003" },
            // HR employees (designation contains "HR" -> HR role): gives the admin ≥3 to choose from.
            new Employee { EmpNo = "EMP011", EmpName = "Meena Iyer", Designation = "HR Manager", Grade = 6, Location = "Delhi", ReportsTo = "EMP001" },
            new Employee { EmpNo = "EMP012", EmpName = "Ravi Kumar", Designation = "HR Officer", Grade = 5, Location = "Mumbai", ReportsTo = "EMP001" });

        db.Venues.AddRange(
            new Venue { VenueName = "Conference Hall A", Location = "Delhi", CreatedBy = "system", CreatedDate = now },
            new Venue { VenueName = "Board Room", Location = "Delhi", CreatedBy = "system", CreatedDate = now },
            new Venue { VenueName = "Training Centre", Location = "Mumbai", CreatedBy = "system", CreatedDate = now });

        var annapurna = new Caterer { CatererName = "Annapurna Caterers", Location = "Delhi", Email = "annapurna@example.com", Mobile = "9810000001", Status = EntityStatus.Active, CreatedBy = "system", CreatedDate = now };
        var spiceRoute = new Caterer { CatererName = "Spice Route Catering", Location = "Mumbai", Email = "spiceroute@example.com", Mobile = "9820000002", Status = EntityStatus.Pending, CreatedBy = "system", CreatedDate = now };
        db.Caterers.AddRange(annapurna, spiceRoute);

        MenuType Type(string name) => new() { MenuTypeName = name, CreatedBy = "system", CreatedDate = now };

        var tea = new Menu { MenuName = "Tea", CreatedBy = "system", CreatedDate = now, MenuTypes = { Type("Beverages"), Type("Snacks") } };
        var highTea = new Menu { MenuName = "High Tea", CreatedBy = "system", CreatedDate = now, MenuTypes = { Type("Beverages"), Type("Snacks"), Type("Sweets") } };
        var lunch = new Menu { MenuName = "Lunch", CreatedBy = "system", CreatedDate = now, MenuTypes = { Type("Starters"), Type("Mains"), Type("Beverages") } };
        var breakfast = new Menu { MenuName = "Breakfast", CreatedBy = "system", CreatedDate = now, MenuTypes = { Type("Beverages"), Type("Mains"), Type("Sides") } };
        db.Menus.AddRange(tea, highTea, lunch, breakfast);

        MenuItem Item(MenuType type, string name, decimal price, string? size = null) => new()
        {
            MenuTypeId = type.MenuTypeId,
            CatererId = annapurna.CatererId,
            ItemName = name,
            Size = size,
            Price = price,
            Status = EntityStatus.Active,
            CreatedBy = "system",
            CreatedDate = now,
        };

        db.SaveChanges(); // generate ids for menu types and caterers before adding items

        db.MenuItems.AddRange(
            Item(tea.MenuTypes[0], "Masala Tea", 10, "Cup"),
            Item(tea.MenuTypes[0], "Green Tea", 12, "Cup"),
            Item(tea.MenuTypes[0], "Filter Coffee", 15, "Cup"),
            Item(tea.MenuTypes[1], "Marie Biscuits", 10, "Plate"),
            Item(tea.MenuTypes[1], "Samosa", 15, "Piece"),
            Item(tea.MenuTypes[1], "Veg Sandwich", 25, "Piece"),
            Item(highTea.MenuTypes[0], "Coffee", 20, "Cup"),
            Item(highTea.MenuTypes[0], "Iced Tea", 25, "Glass"),
            Item(highTea.MenuTypes[1], "Paneer Pakora", 40, "Plate"),
            Item(highTea.MenuTypes[1], "Veg Cutlet", 35, "Plate"),
            Item(highTea.MenuTypes[2], "Gulab Jamun", 30, "2 pcs"),
            Item(lunch.MenuTypes[0], "Veg Spring Roll", 60, "Plate"),
            Item(lunch.MenuTypes[0], "Paneer Tikka", 90, "Plate"),
            Item(lunch.MenuTypes[1], "Veg Thali", 150, "Thali"),
            Item(lunch.MenuTypes[1], "Chicken Curry with Rice", 180, "Plate"),
            Item(lunch.MenuTypes[1], "Dal Makhani with Naan", 130, "Plate"),
            Item(lunch.MenuTypes[2], "Buttermilk", 25, "Glass"),
            Item(breakfast.MenuTypes[0], "Filter Coffee", 15, "Cup"),
            Item(breakfast.MenuTypes[0], "Masala Chai", 12, "Cup"),
            Item(breakfast.MenuTypes[1], "Idli Sambar", 40, "Plate"),
            Item(breakfast.MenuTypes[1], "Poha", 30, "Plate"),
            Item(breakfast.MenuTypes[1], "Bread Omelette", 45, "Plate"),
            Item(breakfast.MenuTypes[2], "Fruit Bowl", 35, "Bowl"));

        db.AppUsers.Add(new AppUser
        {
            Username = "admin",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"),
            Role = roles[0],
            Status = EntityStatus.Active,
            CreatedDate = now,
        });

        // Single-row workflow config: designated HR receives catering requests.
        db.WorkflowSettings.Add(new WorkflowSetting
        {
            SettingId = 1,
            DesignatedHrEmpNo = "EMP002",
            UpdatedBy = "EMP001",
            UpdatedOn = now,
        });

        db.SaveChanges();
    }
}
