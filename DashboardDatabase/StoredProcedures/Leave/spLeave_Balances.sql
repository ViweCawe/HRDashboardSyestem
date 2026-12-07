CREATE PROCEDURE [hr].[spLeave_Balances]
    @AsOfDate date, @EmploymentId bigint = NULL, @History bit = 0,
    @Search nvarchar(200) = NULL, @Offset int = 0, @PageSize int = 50
AS
BEGIN
    SET NOCOUNT ON;
    IF @Offset < 0 OR @PageSize NOT BETWEEN 1 AND 100 THROW 50001, 'Invalid balance paging parameters.', 1;
    WITH Visible AS
    (
        SELECT l.*, t.Code LeaveTypeCode, t.UnitCode, period.EndDate PeriodEnd, b.FileName,
            ROW_NUMBER() OVER (PARTITION BY l.EmploymentId, l.LeaveTypeId ORDER BY period.EndDate DESC, l.LeaveBalanceId DESC) Position
        FROM hr.LeaveBalance l
        JOIN hr.LeaveType t ON t.LeaveTypeId = l.LeaveTypeId
        JOIN hr.ReportingPeriod period ON period.ReportingPeriodId = l.ReportingPeriodId
        JOIN hr.ImportBatch b ON b.ImportBatchId = l.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'LeaveBalances'
        WHERE period.EndDate <= @AsOfDate AND (@EmploymentId IS NULL OR l.EmploymentId = @EmploymentId)
    )
    SELECT v.*, e.EmployeeCode, COALESCE(p.DisplayName, CONCAT(p.FirstName, ' ', p.LastName)) DisplayName
    FROM Visible v JOIN hr.Employment e ON e.EmploymentId = v.EmploymentId JOIN hr.Person p ON p.PersonId = e.PersonId
    WHERE (@History = 1 OR Position = 1)
        AND (@Search IS NULL OR CHARINDEX(@Search, e.EmployeeCode) > 0 OR CHARINDEX(@Search, p.DisplayName) > 0
            OR CHARINDEX(@Search, CONCAT(p.FirstName, ' ', p.LastName)) > 0)
    ORDER BY v.PeriodEnd DESC, e.EmployeeCode, v.LeaveTypeCode, v.LeaveBalanceId
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END;
