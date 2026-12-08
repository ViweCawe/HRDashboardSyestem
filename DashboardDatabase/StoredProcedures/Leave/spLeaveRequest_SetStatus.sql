CREATE PROCEDURE [hr].[spLeaveRequest_SetStatus]
    @LeaveRequestId bigint, @ExpectedVersion binary(8), @Status nvarchar(20), @Actor nvarchar(200), @Note nvarchar(1000) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF NULLIF(LTRIM(RTRIM(@Actor)), '') IS NULL OR ISNULL(@Status, '') NOT IN ('Approved','Rejected','Cancelled')
        THROW 50001, 'Choose a valid leave decision and authenticated actor.', 1;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Current nvarchar(20);
        SELECT @Current = Status FROM hr.LeaveRequest WITH (UPDLOCK, HOLDLOCK)
        WHERE LeaveRequestId = @LeaveRequestId AND Version = @ExpectedVersion;
        IF @Current IS NULL THROW 50014, 'This request changed or no longer exists. Refresh before deciding.', 1;
        IF NOT (@Current = 'Pending' OR (@Current = 'Approved' AND @Status = 'Cancelled'))
            THROW 50015, 'This leave status transition is not allowed.', 1;
        IF @Status = 'Approved' AND NOT EXISTS
        (
            SELECT 1 FROM hr.LeaveRequest r JOIN hr.EmployeeSnapshot s ON s.EmploymentId = r.EmploymentId
            JOIN hr.ImportBatch b ON b.ImportBatchId = s.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'Employees'
            WHERE r.LeaveRequestId = @LeaveRequestId
        )
            THROW 50010, 'Choose an engagement with a published employee record before approval.', 1;
        IF @Status = 'Approved' AND EXISTS
        (
            SELECT 1 FROM hr.LeaveRequest r JOIN hr.Employment e ON e.EmploymentId = r.EmploymentId
            JOIN hr.LeaveRequestDay d ON d.LeaveRequestId = r.LeaveRequestId
            WHERE r.LeaveRequestId = @LeaveRequestId
                AND (d.LeaveDate < e.DateEngaged OR (e.TerminationDate IS NOT NULL AND d.LeaveDate > e.TerminationDate))
        )
            THROW 50011, 'Leave dates are outside the current recorded engagement. Cancel and recapture with the correct dates.', 1;
        UPDATE hr.LeaveRequest SET Status = @Status, UpdatedOn = SYSUTCDATETIME() WHERE LeaveRequestId = @LeaveRequestId;
        INSERT hr.LeaveRequestEvent(LeaveRequestId, Status, Actor, OccurredOn, Note)
        VALUES (@LeaveRequestId, @Status, @Actor, SYSUTCDATETIME(), @Note);
        COMMIT;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
