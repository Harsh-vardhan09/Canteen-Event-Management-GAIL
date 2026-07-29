namespace CanteenManagement.Shared.Domain;

public class AppUser
{
    public int UserId { get; set; }
    public string Username { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public int RoleId { get; set; }
    public string? EmpNo { get; set; }
    public int? CatererId { get; set; }
    public EntityStatus Status { get; set; } = EntityStatus.Pending;
    public DateTime CreatedDate { get; set; }
    public Role Role { get; set; } = null!;
}

public class EventRequest
{
    public string RequestId { get; set; } = null!;
    public string Title { get; set; } = null!;
    public DateOnly EventDate { get; set; } // one calendar day; meals are timed within it
    public int VenueId { get; set; }
    public int CatererId { get; set; }
    public string InitiatorEmpNo { get; set; } = null!;
    // Lead the initiator selected (defaults to their reports_to); reason set only on override.
    public string? AssignedLeadEmpNo { get; set; }
    public string? LeadOverrideReason { get; set; }
    public string? AssignedHrEmpNo { get; set; }
    public RequestStatus Status { get; set; } = RequestStatus.Submitted;
    public ApprovalStage? CurrentStage { get; set; }
    public decimal EstimatedCost { get; set; }
    public DateTime CreatedDate { get; set; }
    public DateTime? UpdatedDate { get; set; }

    public Venue Venue { get; set; } = null!;
    public Caterer Caterer { get; set; } = null!;
    public Employee Initiator { get; set; } = null!;
    public Employee? AssignedLead { get; set; }
    public Employee? AssignedHr { get; set; }
    public List<EventRequestMeal> Meals { get; set; } = [];
    public List<EventRequestVip> Vips { get; set; } = [];
    public List<EventRequestItem> Items { get; set; } = [];
    public List<RequestApproval> Approvals { get; set; } = [];
}

// A meal (Breakfast / Tea / High Tea / Lunch) within a request, with its own serving time.
public class EventRequestMeal
{
    public int RequestMealId { get; set; }
    public string RequestId { get; set; } = null!;
    public int MenuId { get; set; } // FK -> menu.menu_id (INT in this schema)
    public TimeOnly ServingTime { get; set; }
    public int Headcount { get; set; } = 1;

    public Menu Menu { get; set; } = null!;
    public List<EventRequestItem> Items { get; set; } = [];
}

public class EventRequestVip
{
    public int VipId { get; set; }
    public string RequestId { get; set; } = null!;
    public string VipName { get; set; } = null!;
    public string? Designation { get; set; }
    public string? Organisation { get; set; }
    public string? Remarks { get; set; }
}

public class EventRequestItem
{
    public int LineId { get; set; }
    public string RequestId { get; set; } = null!;
    public int RequestMealId { get; set; } // the meal within the request this item belongs to
    public int ItemId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPriceSnapshot { get; set; }
    public MenuItem Item { get; set; } = null!;
}

public class RequestApproval
{
    public int ApprovalId { get; set; }
    public string RequestId { get; set; } = null!;
    public ApprovalStage Stage { get; set; }
    public int? ActorUserId { get; set; } // null while the stage is still Pending
    public DecisionType Decision { get; set; } = DecisionType.Pending;
    public string? Comment { get; set; }
    public DateTime? DecidedOn { get; set; }
}

public class RequestReview
{
    public int ReviewId { get; set; }
    public string RequestId { get; set; } = null!;
    public byte Rating { get; set; }
    public string? Comment { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime CreatedDate { get; set; }
}

// In-app notification for a request initiator when their request's status changes.
public class Notification
{
    public int NotificationId { get; set; }
    public string EmpNo { get; set; } = null!; // recipient (initiator)
    public string RequestId { get; set; } = null!;
    public string Message { get; set; } = null!;
    public bool IsRead { get; set; }
    public DateTime CreatedDate { get; set; }
}

// Single-row (id = 1) admin-managed config: which HR employee receives catering requests.
public class WorkflowSetting
{
    public int SettingId { get; set; }
    public string? DesignatedHrEmpNo { get; set; }
    public string? BackupHrEmpNo { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime UpdatedOn { get; set; }
}

// One row per day; last_seq is bumped atomically to produce REQ-yyyyMMdd-NNNN ids.
public class RequestSequence
{
    public string DateKey { get; set; } = null!; // yyyyMMdd
    public int LastSeq { get; set; }
}

public class AuditLog
{
    public long LogId { get; set; }
    public int? UserId { get; set; }
    public string Action { get; set; } = null!;
    public string EntityName { get; set; } = null!;
    public string EntityId { get; set; } = null!;
    public string? Details { get; set; }
    public DateTime CreatedOn { get; set; }
}
