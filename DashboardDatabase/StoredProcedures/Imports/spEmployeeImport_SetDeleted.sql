CREATE PROCEDURE [hr].[spEmployeeImport_SetDeleted]
    @ImportBatchId bigint, @IsDeleted bit, @Actor nvarchar(200)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    IF NULLIF(LTRIM(RTRIM(@Actor)), '') IS NULL THROW 50001, 'An authenticated user is required.', 1;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status nvarchar(30), @Previous nvarchar(30), @EmploymentId bigint;
        SELECT @Status = Status, @Previous = StatusBeforeDeletion FROM hr.ImportBatch WITH (UPDLOCK, HOLDLOCK)
            WHERE ImportBatchId = @ImportBatchId AND SourceType = 'Employees';
        IF @Status IS NULL THROW 50001, 'Employee import batch not found.', 1;
        IF (@IsDeleted = 1 AND @Status = 'Deleted') OR (@IsDeleted = 0 AND @Status <> 'Deleted') BEGIN COMMIT; RETURN; END;
        IF @IsDeleted = 0 AND (@Previous IS NULL OR @Previous NOT IN ('Review','Staged','Published'))
            THROW 50001, 'The original import status is unavailable for restoration.', 1;
        IF @IsDeleted = 1
            UPDATE hr.ImportBatch SET StatusBeforeDeletion = Status, Status = 'Deleted', DeletedOn = SYSUTCDATETIME(), DeletedBy = @Actor
                WHERE ImportBatchId = @ImportBatchId;
        ELSE
            UPDATE hr.ImportBatch SET Status = @Previous WHERE ImportBatchId = @ImportBatchId;

        -- Rebuild only derived snapshot comparisons. Confirmed movements whose
        -- evidence would change reject and roll back the entire operation.
        IF @Status = 'Published' OR (@IsDeleted = 0 AND @Previous = 'Published')
        BEGIN
            DECLARE affected CURSOR LOCAL FAST_FORWARD FOR
                SELECT DISTINCT EmploymentId FROM hr.EmployeeSnapshot WHERE SourceBatchId = @ImportBatchId ORDER BY EmploymentId;
            OPEN affected;
            FETCH NEXT FROM affected INTO @EmploymentId;
            WHILE @@FETCH_STATUS = 0
            BEGIN
                EXEC hr.spEmployeeHistory_RefreshChanges @EmploymentId = @EmploymentId;
                FETCH NEXT FROM affected INTO @EmploymentId;
            END;
            CLOSE affected;
            DEALLOCATE affected;
        END;
        COMMIT;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
