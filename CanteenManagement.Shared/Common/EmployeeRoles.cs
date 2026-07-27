using CanteenManagement.Shared.Domain;

namespace CanteenManagement.Shared.Common;

// The single source of truth for an employee's role. Derived from the employee master record
// (designation + grade), which the official HR feed will populate. Never set by hand.
public static class EmployeeRoles
{
    // Grade at or above this is a Lead (set to 5 to require strictly above 4).
    public const int LeadMinGrade = 4;

    public static RoleName Derive(string designation, int grade)
    {
        if (designation.Contains("HR", StringComparison.OrdinalIgnoreCase))
            return RoleName.HR;                              // HR by designation wins over grade
        return grade >= LeadMinGrade ? RoleName.Lead : RoleName.Employee;
    }
}
