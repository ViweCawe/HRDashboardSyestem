CREATE PROCEDURE [hr].[spLeaveRequest_Events] @LeaveRequestId bigint
AS
BEGIN
    SET NOCOUNT ON;
    SELECT Status, Actor, OccurredOn, Note FROM hr.LeaveRequestEvent
    WHERE LeaveRequestId = @LeaveRequestId ORDER BY LeaveRequestEventId;
END;
