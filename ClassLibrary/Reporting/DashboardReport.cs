namespace ClassLibrary.Reporting;

public sealed record DashboardReport(DashboardSummary Summary, IReadOnlyList<DashboardMonth> Months);
public sealed class DashboardSummary
{
    public int? TotalEmployees { get; set; }
    public int? ActiveEmployees { get; set; }
    public int? OnLeave { get; set; }
    public int PendingRequests { get; set; }
    public decimal? LeaveDaysTaken { get; set; }
    public DateTime? LeaveSnapshotDate { get; set; }
    public decimal? AverageUtilization { get; set; }
    public DateTime? SnapshotDate { get; set; }
}

public sealed class DashboardMonth
{
    public DateTime Month { get; set; }
    public int? ActiveEmployees { get; set; }
    public int LeaveRequests { get; set; }
    public decimal LeaveDaysTaken { get; set; }
    public decimal? SageLeaveDaysTaken { get; set; }
    public int EmployeesAbsent { get; set; }
    public decimal? WorkingHours { get; set; }
    public decimal? OvertimeHours { get; set; }
}
