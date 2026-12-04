using System.Text.Json;
using ClassLibrary.HoursAndLeave.Data;
using ClassLibrary.HoursAndLeave.Models;
using ClassLibrary.ImportAndStaging.Data;
using ClassLibrary.ImportAndStaging.Models;

namespace HrDashboard.Tests;

internal sealed class HoursTestRepository : IHoursImportRepository, IHoursRepository
{
    public int StageCalls { get; private set; }
    public int PublishCalls { get; private set; }
    public int RecheckCalls { get; private set; }
    public int DeletionCalls { get; private set; }
    public string? Actor { get; private set; }
    public string? FileName { get; private set; }
    public string? FileHash { get; private set; }
    public HoursImportOptions? Options { get; private set; }
    public HoursImportPreview? Preview { get; private set; }
    public Exception? RecentFailure { get; set; }
    public long? LastEmploymentId { get; private set; }
    public DateTime? LastFromDate { get; private set; }
    public string Status { get; set; } = "Staged";
    public bool HasIssue { get; set; }
    public IReadOnlyList<EmployeeHoursRow> EmployeeRows { get; set; } = [];

    public Task<ImportBatch> StageAsync(string fileName, string fileHash, HoursImportOptions options, string actor,
        HoursImportPreview preview, CancellationToken cancellationToken = default)
    {
        StageCalls++;
        FileName = fileName;
        FileHash = fileHash;
        Options = options;
        Actor = actor;
        Preview = preview;
        Status = preview.Issues.Count == 0 ? "Staged" : "Review";
        return Task.FromResult(new ImportBatch { ImportBatchId = 71, Status = Status, SourceType = "Hours" });
    }

    public Task<IReadOnlyList<HoursImportBatchSummary>> GetRecentAsync(bool includeDeleted = false,
        CancellationToken cancellationToken = default)
        => RecentFailure is null
            ? Task.FromResult<IReadOnlyList<HoursImportBatchSummary>>([])
            : Task.FromException<IReadOnlyList<HoursImportBatchSummary>>(RecentFailure);

    public Task<HoursImportBatchSummary?> GetBatchAsync(long batchId, CancellationToken cancellationToken = default)
        => Task.FromResult<HoursImportBatchSummary?>(batchId == 71 ? new HoursImportBatchSummary
        {
            ImportBatchId = 71,
            FileName = "synthetic-hours.csv",
            Status = Status,
            PeriodStart = new(2026, 7, 1),
            PeriodEnd = new(2026, 7, 31),
            HoursLayout = "Clocking",
            HoursFormat = "HoursMinutes",
            RowCount = 1,
            ValidRowCount = HasIssue ? 0 : 1,
            InvalidRowCount = HasIssue ? 1 : 0,
            IssueCount = HasIssue ? 1 : 0,
            PublishedEntryCount = Status == "Published" ? 1 : 0
        } : null);

    public Task<IReadOnlyList<HoursImportPreviewRow>> GetRowsAsync(long batchId, int offset = 0, int pageSize = 50,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<HoursImportPreviewRow>>(offset > 0 ? [] : [new()
        {
            SourceRowNumber = 2,
            EmployeeCode = "EX002",
            ResolvedEmploymentId = HasIssue ? null : 101,
            DisplayName = "Alex Example",
            ValidationStatus = HasIssue ? "Invalid" : "Valid",
            QuantityCount = 1,
            QuantitiesJson = JsonSerializer.Serialize(new[] { new HoursImportValue("CLOCK_NORMAL", 138.02m, 8282m) })
        }]);

    public Task<IReadOnlyList<ImportIssue>> GetIssuesAsync(long batchId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ImportIssue>>(HasIssue ? [new()
        {
            SourceRowNumber = 2,
            SourceField = "Employee Code",
            RuleCode = "HoursUnknownEmployee",
            Message = "Import the employee first.",
            Severity = "Error"
        }] : []);

    public Task RevalidateLinksAsync(long batchId, CancellationToken cancellationToken = default)
    {
        RecheckCalls++;
        HasIssue = false;
        Status = "Staged";
        return Task.CompletedTask;
    }

    public Task PublishAsync(long batchId, CancellationToken cancellationToken = default)
    {
        PublishCalls++;
        Status = "Published";
        return Task.CompletedTask;
    }

    public Task SetDeletedAsync(long batchId, bool isDeleted, string actor, CancellationToken cancellationToken = default)
    {
        DeletionCalls++;
        Actor = actor;
        Status = isDeleted ? "Deleted" : "Published";
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<EmployeeHoursRow>> GetForEmploymentAsync(long employmentId, DateTime? fromDate = null,
        DateTime? toDate = null, int offset = 0, int pageSize = 100, CancellationToken cancellationToken = default)
    {
        LastEmploymentId = employmentId;
        LastFromDate = fromDate;
        return Task.FromResult(EmployeeRows);
    }
}
