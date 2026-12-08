using ClassLibrary.PeoplAndEmployment.Models;

namespace ClassLibrary.HoursAndLeave.Models;

public sealed record LeaveOverviewReport(
    LeaveOverviewSummary Summary,
    IReadOnlyList<LeaveOverviewEmployee> Employees,
    IReadOnlyList<LeaveOverviewCell> Cells,
    IReadOnlyList<LeaveOverviewTotal> Totals,
    IReadOnlyList<EmployeeFilterOption> Options)
{
    public IReadOnlyList<LeaveOverviewColumn> Columns => LeaveOverviewColumn.ForCodes(
        Totals.Where(total => total.Dimension == "LeaveType").Select(total => total.Code));
}

public sealed class LeaveOverviewSummary
{
    public int Employees { get; set; }
    public int SourceRecords { get; set; }
    public decimal? DaysTaken { get; set; }
    public DateTime? FirstPeriodStart { get; set; }
    public DateTime? LastPeriodEnd { get; set; }
}

public sealed class LeaveOverviewEmployee
{
    public long EmploymentId { get; set; }
    public string EmployeeCode { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public DateTime DateEngaged { get; set; }
}

public sealed class LeaveOverviewCell
{
    public long EmploymentId { get; set; }
    public string LeaveTypeCode { get; set; } = "";
    public decimal DaysTaken { get; set; }
    public int SourcePeriods { get; set; }
    public DateTime FirstPeriodStart { get; set; }
    public DateTime LastPeriodEnd { get; set; }
}

public sealed class LeaveOverviewTotal
{
    public string Dimension { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal DaysTaken { get; set; }
}

public sealed record LeaveOverviewColumn(string Code, string Label)
{
    public static IReadOnlyList<LeaveOverviewColumn> ForCodes(IEnumerable<string> codes) => codes
        .Where(code => !string.IsNullOrWhiteSpace(code))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.OrdinalIgnoreCase)
        .Select(code => new LeaveOverviewColumn(code, code)).ToArray();

    public static string LabelFor(string code) => code;
}
