CREATE PROCEDURE [hr].[spLeaveImport_SetDeleted]
    @ImportBatchId bigint, @IsDeleted bit, @Actor nvarchar(200)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    IF NULLIF(LTRIM(RTRIM(@Actor)), '') IS NULL
        THROW 50001, 'An authenticated user is required.', 1;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status nvarchar(30), @Previous nvarchar(30);
        SELECT @Status = Status, @Previous = StatusBeforeDeletion FROM hr.ImportBatch WITH (UPDLOCK, HOLDLOCK)
        WHERE ImportBatchId = @ImportBatchId AND SourceType = 'LeaveBalances';
        IF @Status IS NULL THROW 50001, 'Leave import batch not found.', 1;
        IF (@IsDeleted = 1 AND @Status = 'Deleted') OR (@IsDeleted = 0 AND @Status <> 'Deleted')
        BEGIN
            COMMIT;
            RETURN;
        END;
        IF @IsDeleted = 0 AND (@Previous IS NULL OR @Previous NOT IN ('Review','Staged','Published'))
            THROW 50001, 'The original leave import status is unavailable.', 1;
        IF @IsDeleted = 1
            UPDATE hr.ImportBatch SET StatusBeforeDeletion = Status, Status = 'Deleted',
                DeletedOn = SYSUTCDATETIME(), DeletedBy = @Actor WHERE ImportBatchId = @ImportBatchId;
        ELSE
            UPDATE hr.ImportBatch SET Status = @Previous WHERE ImportBatchId = @ImportBatchId;
        COMMIT;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
