using ClassLibrary.PeoplAndEmployment.Models;

namespace ClassLibrary.Reporting;

public sealed record VisualReportQuery(DateTime FromDate, DateTime ToDate, int? DepartmentId = null,
    int? CostCentreId = null, string? LeaveTypeCode = null)
{
    public void Validate()
    {
        if (FromDate == default || FromDate.Date > ToDate.Date || DepartmentId < 0 || CostCentreId < 0
            || (ToDate.Year - FromDate.Year) * 12 + ToDate.Month - FromDate.Month > 23
            || LeaveTypeCode?.Length > 30)
        {
            throw new InvalidDataException("Choose a valid reporting range of up to 24 months and report filters.");
        }
    }
}

public sealed record VisualReport(VisualReportSummary Summary, IReadOnlyList<DepartmentReportValue> Departments,
    IReadOnlyList<DepartmentReportMonth> Months, IReadOnlyList<EmployeeFilterOption> Options,
    IReadOnlyList<string> LeaveCodes);

public sealed class VisualReportSummary
{
    public decimal? LeaveDaysTaken { get; set; }
    public decimal? NormalHours { get; set; }
    public decimal? OvertimeHours { get; set; }
    public int Departments { get; set; }
    public int LeaveRecords { get; set; }
    public int HoursRecords { get; set; }
}

public class DepartmentReportValue
{
    public int DepartmentId { get; set; }
    public string DepartmentName { get; set; } = "";
    public decimal? LeaveDaysTaken { get; set; }
    public decimal? NormalHours { get; set; }
    public decimal? OvertimeHours { get; set; }
}

public sealed class DepartmentReportMonth : DepartmentReportValue
{
    public DateTime Month { get; set; }
}
