CREATE PROCEDURE [hr].[spLeaveImport_Get]
    @ImportBatchId bigint
AS
BEGIN
    SET NOCOUNT ON;
    SELECT b.ImportBatchId, b.FileName, b.Status, b.LeaveUnit, b.LeaveTakenBasis,
        p.StartDate PeriodStart, p.EndDate PeriodEnd, b.[RowCount], b.DeletedOn, b.DeletedBy,
        (SELECT COUNT(*) FROM hr.LeaveImportRow r WHERE r.ImportBatchId = b.ImportBatchId
            AND r.ValidationStatus IN ('Valid','Published')) ValidRowCount,
        (SELECT COUNT(*) FROM hr.LeaveImportRow r WHERE r.ImportBatchId = b.ImportBatchId
            AND r.ValidationStatus = 'Invalid') InvalidRowCount,
        (SELECT COUNT(*) FROM hr.ImportIssue i WHERE i.ImportBatchId = b.ImportBatchId
            AND i.ResolvedOn IS NULL AND i.Severity = 'Error') IssueCount,
        (SELECT COUNT(*) FROM hr.LeaveBalance h WHERE h.SourceBatchId = b.ImportBatchId) PublishedEntryCount
    FROM hr.ImportBatch b JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = b.ReportingPeriodId
    WHERE b.ImportBatchId = @ImportBatchId AND b.SourceType = 'LeaveBalances';
END;
