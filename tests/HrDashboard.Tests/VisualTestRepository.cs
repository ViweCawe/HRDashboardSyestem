using ClassLibrary.Reporting;

namespace HrDashboard.Tests;

internal sealed class VisualTestRepository : IVisualReportRepository
{
    public VisualReportQuery? LastQuery { get; private set; }
    public int Calls { get; private set; }
    public bool Empty { get; set; }

    public Task<VisualReport> GetAsync(VisualReportQuery query, CancellationToken cancellationToken = default)
    {
        LastQuery = query;
        Calls++;
        return Task.FromResult(new VisualReport(
            Empty ? new() : new() { LeaveDaysTaken = 9, NormalHours = 100, OvertimeHours = 5, Departments = 2, LeaveRecords = 3, HoursRecords = 8 },
            Empty ? [] :
            [
                new() { DepartmentId = 5, DepartmentName = "Operations", LeaveDaysTaken = 6, NormalHours = 80, OvertimeHours = 4 },
                new() { DepartmentId = 6, DepartmentName = "Retail", LeaveDaysTaken = 3, NormalHours = 20, OvertimeHours = 1 }
            ],
            Empty ? [] :
            [
                new() { Month = query.FromDate, DepartmentId = 5, DepartmentName = "Operations", LeaveDaysTaken = 6, NormalHours = 80, OvertimeHours = 4 },
                new() { Month = query.FromDate.AddMonths(1), DepartmentId = 5, DepartmentName = "Operations" },
                new() { Month = query.FromDate, DepartmentId = 6, DepartmentName = "Retail", LeaveDaysTaken = 3, NormalHours = 20, OvertimeHours = 1 },
                new() { Month = query.FromDate.AddMonths(1), DepartmentId = 6, DepartmentName = "Retail", LeaveDaysTaken = 0 }
            ],
            [new() { Dimension = "Department", Id = 5, Name = "Operations" }, new() { Dimension = "CostCentre", Id = 4, Name = "Operations" }],
            ["ANN_15", "SICK_30"]));
    }
}
