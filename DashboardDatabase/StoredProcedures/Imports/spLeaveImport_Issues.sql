CREATE PROCEDURE [hr].[spLeaveImport_Issues]
    @ImportBatchId bigint
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (200) i.*
    FROM hr.ImportIssue i JOIN hr.ImportBatch b ON b.ImportBatchId = i.ImportBatchId
    WHERE i.ImportBatchId = @ImportBatchId AND b.SourceType = 'LeaveBalances' AND i.ResolvedOn IS NULL
    ORDER BY i.SourceRowNumber, i.ImportIssueId;
END;
