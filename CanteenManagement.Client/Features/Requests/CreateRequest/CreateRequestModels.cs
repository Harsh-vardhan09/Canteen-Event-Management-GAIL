namespace CanteenManagement.Client.Features.Requests.CreateRequest;

// One selectable line in the menu, with its live quantity (bound in the form).
public class ItemLine
{
    public int ItemId { get; set; }
    public string Name { get; set; } = "";
    public string? Size { get; set; }
    public decimal Price { get; set; }
    public int Qty { get; set; }
}

public record MenuGroupVm(string MenuTypeName, List<ItemLine> Items);

public class VipInput
{
    public string Name { get; set; } = "";
    public string? Designation { get; set; }
    public string? Organisation { get; set; }
    public string? Remarks { get; set; }
}

public class CreateRequestInput
{
    public string Title { get; set; } = "";
    public DateOnly EventDate { get; set; }
    public TimeOnly EventTime { get; set; }
    public int VenueId { get; set; }
    public int MealMenuId { get; set; }
    public int CatererId { get; set; }
    public string InitiatorEmpNo { get; set; } = "";
    public Dictionary<int, int> Quantities { get; set; } = [];
    public List<VipInput> Vips { get; set; } = [];
}
