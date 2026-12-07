using System.Data;
using System.Text.Json;
using ClassLibrary.DataAccess;
using ClassLibrary.ImportAndStaging.Models;
using Dapper;

namespace ClassLibrary.ImportAndStaging.Data;

public sealed class LeaveImportRepository(ISqlConnectionFactory connections) : ILeaveImportRepository
{
    public async Task<ImportBatch> StageAsync(string fileName, string fileHash, LeaveImportOptions options, string actor,
        LeaveImportPreview preview, CancellationToken cancellationToken = default)
    {
        options.Validate();
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await connection.QuerySingleAsync<ImportBatch>(new CommandDefinition("hr.spLeaveImport_Stage", new
        {
            FileName = fileName,
            FileHash = fileHash,
            PeriodStart = options.PeriodStart.Date,
            PeriodEnd = options.PeriodEnd.Date,
            options.UnitCode,
            options.TakenBasis,
            Actor = actor,
            RowsJson = JsonSerializer.Serialize(preview.Rows),
            IssuesJson = JsonSerializer.Serialize(preview.Issues)
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<LeaveImportBatchSummary>> GetRecentAsync(bool includeDeleted = false,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<LeaveImportBatchSummary>(new CommandDefinition("hr.spLeaveImport_List", new
        {
            IncludeDeleted = includeDeleted
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken))).AsList();
    }

    public async Task<LeaveImportBatchSummary?> GetBatchAsync(long batchId, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<LeaveImportBatchSummary>(new CommandDefinition("hr.spLeaveImport_Get", new
        {
            ImportBatchId = batchId
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<LeaveImportPreviewRow>> GetRowsAsync(long batchId, int offset = 0, int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<LeaveImportPreviewRow>(new CommandDefinition("hr.spLeaveImport_Rows", new
        {
            ImportBatchId = batchId,
            Offset = offset,
            PageSize = pageSize
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken))).AsList();
    }

    public async Task<IReadOnlyList<ImportIssue>> GetIssuesAsync(long batchId, CancellationToken cancellationToken = default)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        return (await connection.QueryAsync<ImportIssue>(new CommandDefinition("hr.spLeaveImport_Issues", new
        {
            ImportBatchId = batchId
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken))).AsList();
    }

    public Task RevalidateLinksAsync(long batchId, CancellationToken cancellationToken = default)
        => ExecuteBatchAsync("hr.spLeaveImport_Revalidate", batchId, cancellationToken);

    public Task PublishAsync(long batchId, CancellationToken cancellationToken = default)
        => ExecuteBatchAsync("hr.spLeaveImport_Publish", batchId, cancellationToken);

    public async Task SetDeletedAsync(long batchId, bool isDeleted, string actor, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        await using var connection = await connections.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("hr.spLeaveImport_SetDeleted", new
        {
            ImportBatchId = batchId,
            IsDeleted = isDeleted,
            Actor = actor
        }, commandType: CommandType.StoredProcedure, cancellationToken: cancellationToken));
    }

    private async Task ExecuteBatchAsync(string procedure, long batchId, CancellationToken cancellationToken)
    {
        await using var connection = await connections.OpenAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(procedure, new
        {
            ImportBatchId = batchId
        }, commandType: CommandType.StoredProcedure, commandTimeout: 300, cancellationToken: cancellationToken));
    }
}
