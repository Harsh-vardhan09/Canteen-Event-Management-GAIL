namespace CanteenManagement.Shared.Domain;

public enum RequestStatus
{
    Submitted,
    PendingLead,
    PendingHR,
    PendingCaterer,
    CatererAccepted,
    InPreparation,
    Served,
    Completed,
    RejectedByLead,
    RejectedByHR,
    DeclinedByCaterer,
    CancelledByAdmin
}

public enum ApprovalStage
{
    Lead,
    HR,
    Caterer
}

public enum DecisionType
{
    Pending,
    Approved,
    Rejected
}

public enum RoleName
{
    Admin,
    Employee,
    Lead,
    HR,
    Caterer
}

public enum EntityStatus
{
    Pending,
    Active,
    Inactive,
    Suspended,
    Disabled,
    Rejected
}
