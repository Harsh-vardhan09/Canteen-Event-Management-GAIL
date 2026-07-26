namespace CanteenManagement.Client.Features.Approvals;

public enum DecisionOutcome
{
    Ok,
    NotFound,
    AlreadyDecided,   // stale tab / double submit — status already moved on
    Forbidden,        // not this lead's report
    CommentRequired,  // reject with no comment
}
