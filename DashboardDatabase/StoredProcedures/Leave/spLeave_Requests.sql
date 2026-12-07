CREATE PROCEDURE [hr].[spLeave_Requests]
    @FromDate date, @ToDate date, @EmploymentId bigint = NULL,
    @Status nvarchar(20) = NULL, @Search nvarchar(200) = NULL, @Offset int = 0
AS
BEGIN
    SET NOCOUNT ON;
    IF @FromDate IS NULL OR @ToDate IS NULL OR @FromDate > @ToDate OR @Offset < 0
        THROW 50001, 'Choose a valid leave range and page.', 1;
    SELECT r.LeaveRequestId, r.EmploymentId, e.EmployeeCode,
        COALESCE(p.DisplayName, CONCAT(p.FirstName, ' ', p.LastName)) DisplayName,
        t.Code LeaveTypeCode, r.Status, dates.StartDate, dates.EndDate, dates.Days,
        r.Notes, r.CreatedOn, r.Version
    FROM hr.LeaveRequest r
    JOIN hr.Employment e ON e.EmploymentId = r.EmploymentId
    JOIN hr.Person p ON p.PersonId = e.PersonId
    JOIN hr.LeaveType t ON t.LeaveTypeId = r.LeaveTypeId
    CROSS APPLY (SELECT MIN(LeaveDate) StartDate, MAX(LeaveDate) EndDate, SUM(Days) Days
        FROM hr.LeaveRequestDay d WHERE d.LeaveRequestId = r.LeaveRequestId) dates
    WHERE (@EmploymentId IS NULL OR r.EmploymentId = @EmploymentId)
        AND (@Status IS NULL OR r.Status = @Status)
        AND EXISTS (SELECT 1 FROM hr.LeaveRequestDay d WHERE d.LeaveRequestId = r.LeaveRequestId AND d.LeaveDate BETWEEN @FromDate AND @ToDate)
        AND (@Search IS NULL OR CHARINDEX(@Search, e.EmployeeCode) > 0 OR CHARINDEX(@Search, p.DisplayName) > 0
            OR CHARINDEX(@Search, CONCAT(p.FirstName, ' ', p.LastName)) > 0)
    ORDER BY dates.StartDate DESC, r.LeaveRequestId DESC
    OFFSET @Offset ROWS FETCH NEXT 50 ROWS ONLY;
END;
