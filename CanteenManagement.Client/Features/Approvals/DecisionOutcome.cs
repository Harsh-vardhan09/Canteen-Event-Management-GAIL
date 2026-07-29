namespace CanteenManagement.Client.Features.Approvals;

public enum DecisionOutcome
{
    Ok,
    NotFound,
    AlreadyDecided,   // stale tab / double submit — status already moved on
    Forbidden,        // not this lead's report / not the HR this request is routed to
    CommentRequired,  // reject with no comment
    HrNotConfigured,  // request needs to route to HR but no designated HR is set
}
