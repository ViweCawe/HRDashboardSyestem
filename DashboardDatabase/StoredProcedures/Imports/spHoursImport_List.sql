CREATE PROCEDURE [hr].[spHoursImport_List]
    @IncludeDeleted bit = 0
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (50) b.ImportBatchId, b.FileName, b.Status, b.HoursLayout, b.HoursFormat,
        p.StartDate PeriodStart, p.EndDate PeriodEnd, b.[RowCount], b.DeletedOn, b.DeletedBy
    FROM hr.ImportBatch b JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = b.ReportingPeriodId
    WHERE b.SourceType = 'Hours' AND (@IncludeDeleted = 1 OR b.Status <> 'Deleted')
    ORDER BY b.ImportBatchId DESC;
END;
