using CanteenManagement.Shared.Domain;

namespace CanteenManagement.Client.Features.Requests;

public static class RequestStatusUi
{
    public static string Css(RequestStatus s) => s switch
    {
        RequestStatus.Completed or RequestStatus.Served or RequestStatus.CatererAccepted => "badge--success",
        RequestStatus.RejectedByLead or RequestStatus.RejectedByHR or RequestStatus.DeclinedByCaterer or RequestStatus.CancelledByAdmin => "badge--danger",
        RequestStatus.InPreparation => "badge--info",
        _ => "badge--warning",
    };

    public static string Css(DecisionType d) => d switch
    {
        DecisionType.Approved => "badge--success",
        DecisionType.Rejected => "badge--danger",
        _ => "badge--neutral",
    };
}
