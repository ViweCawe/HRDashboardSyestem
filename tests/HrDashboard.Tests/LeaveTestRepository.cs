using ClassLibrary.HoursAndLeave.Data;
using ClassLibrary.HoursAndLeave.Models;
using ClassLibrary.ImportAndStaging.Data;
using ClassLibrary.ImportAndStaging.Models;
using ClassLibrary.Reporting;

namespace HrDashboard.Tests;

internal sealed class LeaveTestRepository : ILeaveRepository, ILeaveImportRepository, IDashboardRepository
{
    public LeaveOverviewQuery? LastOverviewQuery { get; private set; }
    public LeaveOverviewReport OverviewReport { get; set; } = new(
        new() { Employees = 80, SourceRecords = 100, DaysTaken = 75, FirstPeriodStart = new(2026, 7, 1), LastPeriodEnd = new(2026, 8, 31) },
        [new() { EmploymentId = 101, EmployeeCode = "EX002", DisplayName = "Alex Example", DateEngaged = new(2026, 2, 1) }],
        [new() { EmploymentId = 101, LeaveTypeCode = "STUDY", DaysTaken = 0.5m, SourcePeriods = 2,
            FirstPeriodStart = new(2026, 7, 1), LastPeriodEnd = new(2026, 8, 31) }],
        [new() { Dimension = "LeaveType", Code = "STUDY", Name = "STUDY", DaysTaken = 10 },
            new() { Dimension = "LeaveType", Code = "ANN_15", Name = "ANN_15", DaysTaken = 65 },
            new() { Dimension = "Department", Code = "5", Name = "Operations", DaysTaken = 75 }],
        [new() { Dimension = "Department", Id = 5, Name = "Operations" }, new() { Dimension = "CostCentre", Id = 4, Name = "Operations" }]);

    public Task<LeaveOverviewReport> GetOverviewAsync(LeaveOverviewQuery query, CancellationToken cancellationToken = default)
    {
        LastOverviewQuery = query;
        return Failure is null ? Task.FromResult(OverviewReport) : Task.FromException<LeaveOverviewReport>(Failure);
    }

    public List<EmployeeLeaveBalance> Balances { get; } = [];
    public LeaveImportOptions? ImportOptions { get; private set; }
    public LeaveImportPreview? Preview { get; private set; }
    public string? Actor { get; private set; }
    public string BatchStatus { get; set; } = "Staged";
    public int StageCalls { get; private set; }
    public int PublishCalls { get; private set; }
    public int DeletionCalls { get; private set; }
    public int RecheckCalls { get; private set; }
    public bool HasIssue { get; set; }
    public Exception? Failure { get; set; }
    public DateTime? ReportFrom { get; private set; }
    public DateTime? ReportTo { get; private set; }
    public string? ReportType { get; private set; }

    public Task<IReadOnlyList<EmployeeLeaveBalance>> GetBalancesAsync(DateTime asOf, long? employmentId = null, bool history = false,
        string? search = null, int offset = 0, int pageSize = 50, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<EmployeeLeaveBalance>>(Balances.Where(row => employmentId is null || row.EmploymentId == employmentId).ToArray());

    public Task<IReadOnlyList<LeaveType>> GetTypesAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<LeaveType>>([new() { Code = "EX_ANNUAL", Name = "Synthetic annual leave", UnitCode = "Days" }]);

    public Task<ImportBatch> StageAsync(string fileName, string fileHash, LeaveImportOptions options, string actor, LeaveImportPreview preview, CancellationToken cancellationToken = default)
    {
        StageCalls++;
        ImportOptions = options;
        Preview = preview;
        Actor = actor;
        return Task.FromResult(new ImportBatch { ImportBatchId = 81, Status = "Staged", SourceType = "LeaveBalances" });
    }

    public Task<IReadOnlyList<LeaveImportBatchSummary>> GetRecentAsync(bool includeDeleted = false, CancellationToken cancellationToken = default) => Failure is null ? Task.FromResult<IReadOnlyList<LeaveImportBatchSummary>>([]) : Task.FromException<IReadOnlyList<LeaveImportBatchSummary>>(Failure);
    public Task<LeaveImportBatchSummary?> GetBatchAsync(long batchId, CancellationToken cancellationToken = default) => Task.FromResult<LeaveImportBatchSummary?>(new() { ImportBatchId = batchId, FileName = "synthetic-leave.csv", Status = HasIssue ? "Review" : BatchStatus, PeriodStart = new(2026, 7, 1), PeriodEnd = new(2026, 7, 31), LeaveUnit = "Days", LeaveTakenBasis = "Period", RowCount = 1, IssueCount = HasIssue ? 1 : 0, ValidRowCount = HasIssue ? 0 : 1 });
    public Task<IReadOnlyList<LeaveImportPreviewRow>> GetRowsAsync(long batchId, int offset = 0, int pageSize = 50, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<LeaveImportPreviewRow>>([new() { EmployeeCode = "EX002", LeaveTypeCode = "EX_ANNUAL", SourceRowNumber = 3, ResolvedEmploymentId = 101, Taken = 2, BalanceCarriedForward = 9.25m, ValidationStatus = HasIssue ? "Invalid" : "Valid" }]);
    public Task<IReadOnlyList<ImportIssue>> GetIssuesAsync(long batchId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ImportIssue>>(HasIssue ? [new() { SourceRowNumber = 3, SourceField = "Employee Code", Message = "Import the employee first." }] : []);
    public Task RevalidateLinksAsync(long batchId, CancellationToken cancellationToken = default)
    {
        RecheckCalls++;
        HasIssue = false;
        return Task.CompletedTask;
    }

    public Task PublishAsync(long batchId, CancellationToken cancellationToken = default)
    {
        PublishCalls++;
        BatchStatus = "Published";
        return Task.CompletedTask;
    }

    public Task SetDeletedAsync(long batchId, bool isDeleted, string actor, CancellationToken cancellationToken = default)
    {
        DeletionCalls++;
        Actor = actor;
        BatchStatus = isDeleted ? "Deleted" : "Published";
        return Task.CompletedTask;
    }

    public Task<DashboardReport> GetAsync(DateTime from, DateTime asOf, string? leaveTypeCode = null, CancellationToken cancellationToken = default)
    {
        ReportFrom = from;
        ReportTo = asOf;
        ReportType = leaveTypeCode;
        return Failure is null ? Task.FromResult(new DashboardReport(new() { TotalEmployees = 87, ActiveEmployees = 80, LeaveDaysTaken = 10, AverageUtilization = 25, SnapshotDate = asOf, LeaveSnapshotDate = asOf }, [new() { Month = from, WorkingHours = 100, OvertimeHours = 5, SageLeaveDaysTaken = 3, EmployeesWithLeave = 1 }, new() { Month = from.AddMonths(1), WorkingHours = null, OvertimeHours = null, SageLeaveDaysTaken = null }])) : Task.FromException<DashboardReport>(Failure);
    }
}
