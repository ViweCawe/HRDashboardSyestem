CREATE PROCEDURE [hr].[spLeaveImport_Rows] @ImportBatchId bigint, @Offset int = 0, @PageSize int = 50
AS
BEGIN
    SET NOCOUNT ON;
    IF @Offset < 0 OR @PageSize NOT BETWEEN 1 AND 100 THROW 50001, 'Invalid leave paging parameters.', 1;
    SELECT r.SourceRowNumber, r.ResolvedEmploymentId, r.ValidationStatus,
        JSON_VALUE(r.NormalizedDataJson, '$.EmployeeCode') EmployeeCode,
        JSON_VALUE(r.NormalizedDataJson, '$.LeaveTypeCode') LeaveTypeCode,
        TRY_CONVERT(decimal(18,4), JSON_VALUE(r.NormalizedDataJson, '$.Taken')) Taken,
        TRY_CONVERT(decimal(18,4), JSON_VALUE(r.NormalizedDataJson, '$.BalanceCarriedForward')) BalanceCarriedForward
    FROM hr.LeaveImportRow r JOIN hr.ImportBatch b ON b.ImportBatchId = r.ImportBatchId AND b.SourceType = 'LeaveBalances'
    WHERE r.ImportBatchId = @ImportBatchId
    ORDER BY r.SourceRowNumber OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END;
