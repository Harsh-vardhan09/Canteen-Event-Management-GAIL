namespace CanteenManagement.Client.Features.Auth;

// Custom claim types stored in the auth cookie (username -> ClaimTypes.Name, role -> ClaimTypes.Role).
public static class AppClaims
{
    public const string UserId = "user_id";
    public const string EmpNo = "emp_no";
    public const string CatererId = "caterer_id";
    public const string Grade = "grade";
}
