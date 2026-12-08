using ClassLibrary.ImportAndStaging.Models;

namespace ClassLibrary.ImportAndStaging.Data;

public interface IHoursImportRepository
{
    Task<ImportBatch> StageAsync(string fileName, string fileHash, HoursImportOptions options, string actor,
        HoursImportPreview preview, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<HoursImportBatchSummary>> GetRecentAsync(bool includeDeleted = false, CancellationToken cancellationToken = default);
    Task<HoursImportBatchSummary?> GetBatchAsync(long batchId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<HoursImportPreviewRow>> GetRowsAsync(long batchId, int offset = 0, int pageSize = 50, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ImportIssue>> GetIssuesAsync(long batchId, CancellationToken cancellationToken = default);
    Task RevalidateLinksAsync(long batchId, CancellationToken cancellationToken = default);
    Task PublishAsync(long batchId, CancellationToken cancellationToken = default);
    Task SetDeletedAsync(long batchId, bool isDeleted, string actor, CancellationToken cancellationToken = default);
}
