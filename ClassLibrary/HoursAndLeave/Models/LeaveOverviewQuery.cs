namespace ClassLibrary.HoursAndLeave.Models;

public sealed record LeaveOverviewQuery(DateTime FromDate, DateTime ToDate, string? Search = null,
    int? DepartmentId = null, int? CostCentreId = null, long? EmploymentId = null, int Offset = 0, int PageSize = 50)
{
    public void Validate()
    {
        if (FromDate == default || FromDate.Date > ToDate.Date || DepartmentId < 0 || CostCentreId < 0 || EmploymentId <= 0)
        {
            throw new InvalidDataException("Choose a valid leave period and employee/department/cost-centre filters.");
        }
        ArgumentOutOfRangeException.ThrowIfNegative(Offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(PageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(PageSize, 100);
    }
}
