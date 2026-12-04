CREATE PROCEDURE [hr].[spHours_ForEmployment]
    @EmploymentId bigint, @FromDate date = NULL, @ToDate date = NULL, @Offset int = 0, @PageSize int = 100
AS
BEGIN
    SET NOCOUNT ON;
    IF @Offset < 0 OR @PageSize < 1 OR @PageSize > 500 OR @FromDate > @ToDate
        THROW 50001, 'Choose a valid hours range and page size.', 1;
    SELECT h.HoursEntryId, h.EmploymentId, p.StartDate PeriodStart, p.EndDate PeriodEnd,
        h.WorkDate, c.Name CategoryName, b.HoursLayout, b.HoursFormat,
        h.SourceQuantity, h.MinutesQuantity, h.SourceBatchId, b.FileName
    FROM hr.HoursEntry h
    JOIN hr.ImportBatch b ON b.ImportBatchId = h.SourceBatchId AND b.SourceType = 'Hours' AND b.Status = 'Published'
    JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = h.ReportingPeriodId
    JOIN hr.HoursCategory c ON c.HoursCategoryId = h.HoursCategoryId
    WHERE h.EmploymentId = @EmploymentId
        AND (@FromDate IS NULL OR COALESCE(h.WorkDate, p.StartDate) >= @FromDate)
        AND (@ToDate IS NULL OR COALESCE(h.WorkDate, p.EndDate) <= @ToDate)
    ORDER BY p.EndDate DESC, h.WorkDate DESC, c.Name, h.HoursEntryId
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END;
