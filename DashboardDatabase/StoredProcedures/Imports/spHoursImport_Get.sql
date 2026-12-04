CREATE PROCEDURE [hr].[spHoursImport_Get]
    @ImportBatchId bigint
AS
BEGIN
    SET NOCOUNT ON;
    SELECT b.ImportBatchId, b.FileName, b.Status, b.HoursLayout, b.HoursFormat,
        p.StartDate PeriodStart, p.EndDate PeriodEnd, b.[RowCount], b.DeletedOn, b.DeletedBy,
        (SELECT COUNT(*) FROM hr.HoursImportRow r WHERE r.ImportBatchId = b.ImportBatchId
            AND r.ValidationStatus IN ('Valid','Published')) ValidRowCount,
        (SELECT COUNT(*) FROM hr.HoursImportRow r WHERE r.ImportBatchId = b.ImportBatchId
            AND r.ValidationStatus = 'Invalid') InvalidRowCount,
        (SELECT COUNT(*) FROM hr.ImportIssue i WHERE i.ImportBatchId = b.ImportBatchId
            AND i.ResolvedOn IS NULL AND i.Severity = 'Error') IssueCount,
        (SELECT COUNT(*) FROM hr.HoursEntry h WHERE h.SourceBatchId = b.ImportBatchId) PublishedEntryCount
    FROM hr.ImportBatch b JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = b.ReportingPeriodId
    WHERE b.ImportBatchId = @ImportBatchId AND b.SourceType = 'Hours';
END;
