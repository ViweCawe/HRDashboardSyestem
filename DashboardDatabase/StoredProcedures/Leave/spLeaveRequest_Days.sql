CREATE PROCEDURE [hr].[spLeaveRequest_Days] @LeaveRequestId bigint
AS
BEGIN
    SET NOCOUNT ON;
    SELECT LeaveDate, Days FROM hr.LeaveRequestDay WHERE LeaveRequestId = @LeaveRequestId ORDER BY LeaveDate;
END;
