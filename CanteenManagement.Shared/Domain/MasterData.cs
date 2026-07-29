using System.ComponentModel.DataAnnotations.Schema;

namespace CanteenManagement.Shared.Domain;

public class Employee
{
    public string EmpNo { get; set; } = null!;
    public string EmpName { get; set; } = null!;
    public string Designation { get; set; } = null!;
    public int Grade { get; set; } // stored as INT
    public EntityStatus Status { get; set; } = EntityStatus.Active;
    public string Location { get; set; } = null!;
    public string? ReportsTo { get; set; }

    [NotMapped] public int GradeValue => Grade;
    [NotMapped] public bool IsLead => Grade > 4;
}

public class Role
{
    public int RoleId { get; set; }
    public RoleName RoleName { get; set; }
}

public class Venue
{
    public int VenueId { get; set; }
    public string VenueName { get; set; } = null!;
    public string Location { get; set; } = null!;
    public EntityStatus Status { get; set; } = EntityStatus.Active;
    public string? CreatedBy { get; set; }
    public DateTime CreatedDate { get; set; }
}

public class Caterer
{
    public int CatererId { get; set; }
    public string CatererName { get; set; } = null!;
    public string Location { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string Mobile { get; set; } = null!;
    public EntityStatus Status { get; set; } = EntityStatus.Pending;
    public string? CreatedBy { get; set; }
    public DateTime CreatedDate { get; set; }
}

public class Menu
{
    public int MenuId { get; set; }
    public string MenuName { get; set; } = null!;
    public EntityStatus Status { get; set; } = EntityStatus.Active;
    public string? CreatedBy { get; set; }
    public DateTime CreatedDate { get; set; }
    public List<MenuType> MenuTypes { get; set; } = [];
}

public class MenuType
{
    public int MenuTypeId { get; set; }
    public string MenuTypeName { get; set; } = null!;
    public int MenuId { get; set; }
    public EntityStatus Status { get; set; } = EntityStatus.Active;
    public string? CreatedBy { get; set; }
    public DateTime CreatedDate { get; set; }
    public Menu Menu { get; set; } = null!;
    public List<MenuItem> Items { get; set; } = [];
}

public class MenuItem
{
    public int ItemId { get; set; }
    public int MenuTypeId { get; set; }
    public int CatererId { get; set; }
    public string ItemName { get; set; } = null!;
    public string? Size { get; set; }
    public decimal Price { get; set; }
    public EntityStatus Status { get; set; } = EntityStatus.Pending;
    // When set, this row is a Pending price change proposed for the item it points at.
    // The referenced item stays Active/visible until an Admin approves this proposal.
    public int? ReplacesItemId { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedDate { get; set; }

    public MenuType MenuType { get; set; } = null!;
    public Caterer Caterer { get; set; } = null!;
}
