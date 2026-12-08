using ClassLibrary.ImportAndStaging.Models;

namespace ClassLibrary.ImportAndStaging.Data;

public interface ILeaveImportRepository
{
    Task<ImportBatch> StageAsync(string fileName, string fileHash, LeaveImportOptions options, string actor, LeaveImportPreview preview, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LeaveImportBatchSummary>> GetRecentAsync(bool includeDeleted = false, CancellationToken cancellationToken = default);
    Task<LeaveImportBatchSummary?> GetBatchAsync(long batchId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LeaveImportPreviewRow>> GetRowsAsync(long batchId, int offset = 0, int pageSize = 50, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ImportIssue>> GetIssuesAsync(long batchId, CancellationToken cancellationToken = default);
    Task RevalidateLinksAsync(long batchId, CancellationToken cancellationToken = default);
    Task PublishAsync(long batchId, CancellationToken cancellationToken = default);
    Task SetDeletedAsync(long batchId, bool isDeleted, string actor, CancellationToken cancellationToken = default);
}
