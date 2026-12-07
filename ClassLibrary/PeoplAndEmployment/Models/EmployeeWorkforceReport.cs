namespace ClassLibrary.PeoplAndEmployment.Models;

public sealed record EmployeeWorkforceReport(
    IReadOnlyList<EmployeeListItem> Employees,
    IReadOnlyList<EmployeeWorkforcePeriod> Periods,
    IReadOnlyList<EmployeeWorkforceBreakdown> Breakdowns,
    IReadOnlyList<EmployeeFilterOption> Options);

public sealed class EmployeeWorkforcePeriod
{
    public bool IsComparison { get; set; }
    public DateTime RequestedDate { get; set; }
    public DateTime? FirstSnapshotDate { get; set; }
    public DateTime? LastSnapshotDate { get; set; }
    public int? People { get; set; }
    public int? ActivePeople { get; set; }
    public int? OnLeavePeople { get; set; }
    public int? Engagements { get; set; }
}

public sealed class EmployeeWorkforceBreakdown
{
    public bool IsComparison { get; set; }
    public string Dimension { get; set; } = "";
    public int? ValueId { get; set; }
    public string Name { get; set; } = "";
    public int People { get; set; }
}

public sealed class EmployeeFilterOption
{
    public string Dimension { get; set; } = "";
    public int Id { get; set; }
    public string Name { get; set; } = "";
}
