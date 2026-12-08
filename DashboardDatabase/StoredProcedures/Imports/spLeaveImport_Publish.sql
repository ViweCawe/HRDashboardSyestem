CREATE PROCEDURE [hr].[spLeaveImport_Publish] @ImportBatchId bigint
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status nvarchar(30), @Unit nvarchar(20), @Basis nvarchar(20), @PeriodId int, @Start date, @End date;
        SELECT @Status = b.Status, @Unit = b.LeaveUnit, @Basis = b.LeaveTakenBasis,
            @PeriodId = b.ReportingPeriodId, @Start = p.StartDate, @End = p.EndDate
        FROM hr.ImportBatch b WITH (UPDLOCK, HOLDLOCK)
        JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = b.ReportingPeriodId
        WHERE b.ImportBatchId = @ImportBatchId AND b.SourceType = 'LeaveBalances';
        IF @Status = 'Published'
        BEGIN
            COMMIT;
            RETURN;
        END;
        IF @Status IS NULL OR @Status NOT IN ('Staged','Review') OR ISNULL(@Unit, '') <> 'Days'
            OR ISNULL(@Basis, '') <> 'Period'
            THROW 50001, 'This leave batch is unavailable or lacks units/basis. Restore or revalidate it first.', 1;
        EXEC hr.spLeaveImport_ValidateLinks @ImportBatchId = @ImportBatchId;
        IF NOT EXISTS (SELECT 1 FROM hr.LeaveImportRow WHERE ImportBatchId = @ImportBatchId)
            OR EXISTS (SELECT 1 FROM hr.LeaveImportRow WHERE ImportBatchId = @ImportBatchId AND ValidationStatus <> 'Valid')
            OR EXISTS (SELECT 1 FROM hr.ImportIssue WHERE ImportBatchId = @ImportBatchId AND ResolvedOn IS NULL AND Severity = 'Error')
            THROW 50001, 'Resolve leave validation issues and recheck links before publication.', 1;
        IF EXISTS
        (
            SELECT 1 FROM hr.LeaveImportRow r
            CROSS APPLY (VALUES ('Entitlement'), ('BalanceBroughtForward'), ('AccruedThisPeriod'), ('Taken'), ('BalanceCarriedForward')) fields(Name)
            CROSS APPLY (SELECT JSON_VALUE(r.NormalizedDataJson, CONCAT('$.', fields.Name)) TextValue) v
            WHERE r.ImportBatchId = @ImportBatchId AND
                (TRY_CONVERT(decimal(18,4), v.TextValue) IS NULL OR v.TextValue LIKE '%[^0-9.-]%'
                    OR (CHARINDEX('.', v.TextValue) > 0 AND LEN(v.TextValue) - CHARINDEX('.', v.TextValue) > 4)
                    OR (fields.Name IN ('Entitlement','Taken') AND TRY_CONVERT(decimal(18,4), v.TextValue) < 0))
        )
            THROW 50001, 'Leave quantities must retain their source precision and valid sign.', 1;
        SELECT r.ResolvedEmploymentId EmploymentId, JSON_VALUE(r.NormalizedDataJson, '$.LeaveTypeCode') Code,
            TRY_CONVERT(decimal(18,4), JSON_VALUE(r.NormalizedDataJson, '$.Entitlement')) Entitlement,
            TRY_CONVERT(decimal(18,4), JSON_VALUE(r.NormalizedDataJson, '$.BalanceBroughtForward')) Brought,
            TRY_CONVERT(decimal(18,4), JSON_VALUE(r.NormalizedDataJson, '$.AccruedThisPeriod')) Accrued,
            TRY_CONVERT(decimal(18,4), JSON_VALUE(r.NormalizedDataJson, '$.Taken')) Taken,
            TRY_CONVERT(decimal(18,4), JSON_VALUE(r.NormalizedDataJson, '$.BalanceCarriedForward')) Carried
        INTO #Values FROM hr.LeaveImportRow r WHERE r.ImportBatchId = @ImportBatchId;
        IF EXISTS (SELECT 1 FROM #Values WHERE EmploymentId IS NULL OR NULLIF(LTRIM(RTRIM(Code)), '') IS NULL OR LEN(Code) > 30)
            OR EXISTS (SELECT EmploymentId, Code FROM #Values GROUP BY EmploymentId, Code HAVING COUNT(*) > 1)
            THROW 50001, 'Each leave row needs one engagement and unique leave type.', 1;
        IF EXISTS (SELECT 1 FROM #Values v JOIN hr.LeaveType t WITH (UPDLOCK, HOLDLOCK) ON t.Code = v.Code WHERE t.UnitCode <> @Unit)
            THROW 50001, 'This leave type already uses different units. Confirm the source mapping; units cannot silently change.', 1;
        IF EXISTS (SELECT 1 FROM #Values v JOIN hr.LeaveType t ON t.Code = v.Code
            JOIN hr.LeaveBalance l WITH (UPDLOCK, HOLDLOCK) ON l.EmploymentId = v.EmploymentId AND l.LeaveTypeId = t.LeaveTypeId
            JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = l.ReportingPeriodId AND (p.EndDate = @End OR (l.TakenBasis = 'Period' AND p.StartDate <= @End AND p.EndDate >= @Start)))
            THROW 50001, 'This employee/type already has a balance on this date or an overlapping Period report, including retained deleted imports. A reviewed correction is required.', 1;
        INSERT hr.LeaveType(Code, Name, UnitCode)
        SELECT DISTINCT v.Code, v.Code, @Unit FROM #Values v
        WHERE NOT EXISTS (SELECT 1 FROM hr.LeaveType t WITH (UPDLOCK, HOLDLOCK) WHERE t.Code = v.Code);
        INSERT hr.LeaveBalance(EmploymentId, ReportingPeriodId, LeaveTypeId, Entitlement, BalanceBroughtForward,
            AccruedThisPeriod, Taken, BalanceCarriedForward, TakenBasis, SourceBatchId)
        SELECT v.EmploymentId, @PeriodId, t.LeaveTypeId, v.Entitlement, v.Brought, v.Accrued, v.Taken, v.Carried, @Basis, @ImportBatchId
        FROM #Values v JOIN hr.LeaveType t ON t.Code = v.Code;
        UPDATE hr.LeaveImportRow SET ValidationStatus = 'Published' WHERE ImportBatchId = @ImportBatchId;
        UPDATE hr.ImportBatch SET Status = 'Published' WHERE ImportBatchId = @ImportBatchId;
        COMMIT;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
