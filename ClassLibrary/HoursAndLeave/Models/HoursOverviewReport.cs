using ClassLibrary.PeoplAndEmployment.Models;

namespace ClassLibrary.HoursAndLeave.Models;

public sealed record HoursOverviewReport(HoursOverviewSummary Summary, IReadOnlyList<HoursEmployeeSummary> Employees,
    IReadOnlyList<EmployeeFilterOption> Options);

public sealed class HoursOverviewSummary
{
    public int Employees { get; set; }
    public int Records { get; set; }
    public decimal? NormalHours { get; set; }
    public decimal? OvertimeHours { get; set; }
}

public sealed class HoursEmployeeSummary
{
    public long PersonId { get; set; }
    public string DisplayName { get; set; } = "";
    public string EmployeeCodes { get; set; } = "";
    public int Engagements { get; set; }
    public int Records { get; set; }
    public decimal? NormalHours { get; set; }
    public decimal? OvertimeHours { get; set; }
    public DateTime FirstPeriodStart { get; set; }
    public DateTime LastPeriodEnd { get; set; }
}

public sealed record HoursEmployeeBreakdown(int Records, IReadOnlyList<HoursOverviewRow> Rows);

public sealed class HoursOverviewRow
{
    public DateTime DateEngaged { get; set; }
    public long HoursEntryId { get; set; }
    public long EmploymentId { get; set; }
    public string EmployeeCode { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public DateTime? WorkDate { get; set; }
    public string? DepartmentName { get; set; }
    public string? CostCentreName { get; set; }
    public DateTime? AssignmentSnapshotDate { get; set; }
    public string CategoryName { get; set; } = "";
    public string? HoursLayout { get; set; }
    public string? HoursFormat { get; set; }
    public decimal? SourceQuantity { get; set; }
    public decimal MinutesQuantity { get; set; }
    public string FileName { get; set; } = "";
    public decimal EquivalentHours => MinutesQuantity / 60m;
}
