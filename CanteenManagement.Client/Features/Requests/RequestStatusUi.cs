using CanteenManagement.Shared.Domain;

namespace CanteenManagement.Client.Features.Requests;

public static class RequestStatusUi
{
    public static string Css(RequestStatus s) => s switch
    {
        RequestStatus.Completed or RequestStatus.Served or RequestStatus.CatererAccepted => "text-bg-success",
        RequestStatus.RejectedByLead or RequestStatus.RejectedByHR or RequestStatus.DeclinedByCaterer or RequestStatus.CancelledByAdmin => "text-bg-danger",
        RequestStatus.InPreparation => "text-bg-info",
        _ => "text-bg-warning",
    };

    public static string Css(DecisionType d) => d switch
    {
        DecisionType.Approved => "text-bg-success",
        DecisionType.Rejected => "text-bg-danger",
        _ => "text-bg-secondary",
    };
}
