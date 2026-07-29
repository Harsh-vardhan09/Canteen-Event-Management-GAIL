using CanteenManagement.Shared.Common;
using CanteenManagement.Shared.Domain;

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

// Options + lead context for the form. SkipLead means the initiator's grade sends the request
// straight to HR (no lead dropdown). DefaultLeadEmpNo is the initiator's reporting lead, pre-selected.
public record CreateRequestOptions(
    List<Venue> Venues, List<CanteenManagement.Shared.Domain.Caterer> Caterers, List<Menu> MealTypes,
    List<LeadOption> Leads, string? DefaultLeadEmpNo, bool SkipLead);

public enum SubmitError { None, HrNotConfigured, LeadRequired, LeadInvalid, ReasonRequired, NoMeals, DuplicateMeal, MealEmpty }

// Result of a submit. A non-None Error means nothing was saved and the initiator is shown why.
public record SubmitResult(string? RequestId, RequestStatus Status, SubmitError Error = SubmitError.None);

public class VipInput
{
    public string Name { get; set; } = "";
    public string? Designation { get; set; }
    public string? Organisation { get; set; }
    public string? Remarks { get; set; }
}

// One meal within a request: a menu, its serving time and headcount, and the chosen item quantities.
public class MealInput
{
    public int MenuId { get; set; }
    public TimeOnly ServingTime { get; set; }
    public int Headcount { get; set; } = 1;
    public Dictionary<int, int> Quantities { get; set; } = [];
}

public class CreateRequestInput
{
    public string Title { get; set; } = "";
    public DateOnly EventDate { get; set; }
    public int VenueId { get; set; }
    public int CatererId { get; set; }
    public string InitiatorEmpNo { get; set; } = "";
    public string? AssignedLeadEmpNo { get; set; }
    public string? LeadOverrideReason { get; set; }
    public List<MealInput> Meals { get; set; } = [];
    public List<VipInput> Vips { get; set; } = [];
}
