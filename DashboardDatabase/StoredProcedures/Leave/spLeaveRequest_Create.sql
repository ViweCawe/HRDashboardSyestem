CREATE PROCEDURE [hr].[spLeaveRequest_Create]
    @EmploymentId bigint, @SubmissionId uniqueidentifier, @LeaveTypeCode nvarchar(30), @DaysJson nvarchar(max),
    @Actor nvarchar(200), @Notes nvarchar(1000) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    IF @SubmissionId IS NULL OR @SubmissionId = '00000000-0000-0000-0000-000000000000' OR NULLIF(LTRIM(RTRIM(@Actor)), '') IS NULL OR NULLIF(LTRIM(RTRIM(@LeaveTypeCode)), '') IS NULL
        OR ISNULL(ISJSON(@DaysJson), 0) <> 1 OR LEFT(LTRIM(@DaysJson), 1) <> '['
        THROW 50001, 'Supply the employee, leave type, dated day allocations and authenticated actor.', 1;
    DECLARE @Days TABLE (LeaveDate date, Days decimal(9,4), SourceDays nvarchar(100));
    INSERT @Days SELECT TRY_CONVERT(date, LeaveDate), TRY_CONVERT(decimal(9,4), Days), Days
    FROM OPENJSON(@DaysJson) WITH (LeaveDate nvarchar(100), Days nvarchar(100));
    IF (SELECT COUNT(*) FROM @Days) NOT BETWEEN 1 AND 366 OR EXISTS
        (SELECT 1 FROM @Days WHERE LeaveDate IS NULL OR Days IS NULL OR Days <= 0 OR Days > 1
            OR TRY_CONVERT(decimal(18,8), SourceDays) <> Days OR SourceDays LIKE '%[^0-9.]%'
            OR (CHARINDEX('.', SourceDays) > 0 AND LEN(SourceDays) - CHARINDEX('.', SourceDays) > 4))
        OR EXISTS (SELECT LeaveDate FROM @Days GROUP BY LeaveDate HAVING COUNT(*) > 1)
        THROW 50001, 'Use unique actual leave dates and more than zero, at most one day per date, without rounding.', 1;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @PersonId bigint, @TypeId int, @RequestId bigint, @LockedPerson bigint;
        SELECT @RequestId = LeaveRequestId FROM hr.LeaveRequest WITH (UPDLOCK, HOLDLOCK) WHERE SubmissionId = @SubmissionId;
        IF @RequestId IS NOT NULL
        BEGIN
            IF EXISTS (SELECT 1 FROM hr.LeaveRequest r JOIN hr.LeaveType t ON t.LeaveTypeId = r.LeaveTypeId
                WHERE r.LeaveRequestId = @RequestId AND (r.EmploymentId <> @EmploymentId OR t.Code <> @LeaveTypeCode
                    OR ISNULL(r.Notes, '') <> ISNULL(@Notes, '')))
                OR EXISTS (SELECT LeaveDate, Days FROM @Days EXCEPT SELECT LeaveDate, Days FROM hr.LeaveRequestDay WHERE LeaveRequestId = @RequestId)
                OR EXISTS (SELECT LeaveDate, Days FROM hr.LeaveRequestDay WHERE LeaveRequestId = @RequestId EXCEPT SELECT LeaveDate, Days FROM @Days)
                THROW 50018, 'This submission was already saved with different details. Review the saved request before capturing another.', 1;
            COMMIT;
            SELECT @RequestId;
            RETURN;
        END;
        SELECT @PersonId = PersonId FROM hr.Employment WITH (UPDLOCK, HOLDLOCK) WHERE EmploymentId = @EmploymentId;
        IF @PersonId IS NULL OR NOT EXISTS
            (SELECT 1 FROM hr.EmployeeSnapshot s JOIN hr.ImportBatch b ON b.ImportBatchId = s.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'Employees'
                WHERE s.EmploymentId = @EmploymentId)
            THROW 50010, 'Choose an engagement with a published employee record.', 1;
        SELECT @LockedPerson = PersonId FROM hr.Person WITH (UPDLOCK, HOLDLOCK) WHERE PersonId = @PersonId;
        IF EXISTS (SELECT 1 FROM @Days d JOIN hr.Employment e ON e.EmploymentId = @EmploymentId
            WHERE d.LeaveDate < e.DateEngaged OR (e.TerminationDate IS NOT NULL AND d.LeaveDate > e.TerminationDate))
            THROW 50011, 'Leave dates must fall within the employee engagement. Planned end dates do not terminate it.', 1;
        IF EXISTS (SELECT 1 FROM @Days d JOIN hr.LeaveRequestDay existing ON existing.LeaveDate = d.LeaveDate
            JOIN hr.LeaveRequest r WITH (UPDLOCK, HOLDLOCK) ON r.LeaveRequestId = existing.LeaveRequestId AND r.Status IN ('Pending','Approved')
            JOIN hr.Employment e ON e.EmploymentId = r.EmploymentId AND e.PersonId = @PersonId
            GROUP BY d.LeaveDate, d.Days HAVING SUM(existing.Days) + d.Days > 1)
            THROW 50012, 'These dates would exceed one day of pending/approved leave for this person.', 1;
        SELECT @TypeId = LeaveTypeId FROM hr.LeaveType WITH (UPDLOCK, HOLDLOCK) WHERE Code = @LeaveTypeCode;
        IF @TypeId IS NOT NULL AND EXISTS (SELECT 1 FROM hr.LeaveType WHERE LeaveTypeId = @TypeId AND UnitCode <> 'Days')
            THROW 50013, 'Requests use actual days. This source leave type uses another unit.', 1;
        IF @TypeId IS NULL
        BEGIN
            INSERT hr.LeaveType(Code, Name, UnitCode) VALUES (@LeaveTypeCode, @LeaveTypeCode, 'Days');
            SET @TypeId = SCOPE_IDENTITY();
        END;
        INSERT hr.LeaveRequest(EmploymentId, SubmissionId, LeaveTypeId, Status, Notes, CreatedOn, CreatedBy, UpdatedOn)
        VALUES (@EmploymentId, @SubmissionId, @TypeId, 'Pending', @Notes, SYSUTCDATETIME(), @Actor, SYSUTCDATETIME());
        SET @RequestId = SCOPE_IDENTITY();
        INSERT hr.LeaveRequestDay SELECT @RequestId, LeaveDate, Days FROM @Days;
        INSERT hr.LeaveRequestEvent(LeaveRequestId, Status, Actor, OccurredOn, Note)
        VALUES (@RequestId, 'Pending', @Actor, SYSUTCDATETIME(), @Notes);
        COMMIT;
        SELECT @RequestId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
