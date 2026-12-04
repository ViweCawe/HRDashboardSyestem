-- HR owns passport validation. Retire the removed country rule on existing
-- unpublished employee batches, retaining the findings as resolved audit history.
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @AffectedBatches TABLE (ImportBatchId bigint PRIMARY KEY);
    DECLARE @AffectedRows TABLE (ImportBatchId bigint, SourceRowNumber int);
    INSERT @AffectedBatches
        SELECT b.ImportBatchId FROM hr.ImportBatch b WITH (UPDLOCK, HOLDLOCK)
        WHERE b.SourceType = 'Employees' AND b.Status = 'Review'
            AND EXISTS (SELECT 1 FROM hr.ImportIssue i WHERE i.ImportBatchId = b.ImportBatchId
                AND i.RuleCode = 'MissingPassportCountry' AND i.ResolvedOn IS NULL);

    UPDATE i SET ResolvedOn = SYSUTCDATETIME()
        OUTPUT inserted.ImportBatchId, inserted.SourceRowNumber INTO @AffectedRows
        FROM hr.ImportIssue i JOIN @AffectedBatches b ON b.ImportBatchId = i.ImportBatchId
        WHERE i.RuleCode = 'MissingPassportCountry' AND i.ResolvedOn IS NULL;

    -- Only release rows blocked by that retired rule. Other errors and resolved
    -- employment bindings are untouched; publication still performs identity checks.
    UPDATE r SET ValidationStatus = 'Valid'
        FROM hr.EmployeeImportRow r
        WHERE r.ValidationStatus = 'Invalid' AND r.ResolvedEmploymentId IS NULL
            AND EXISTS (SELECT 1 FROM @AffectedRows a WHERE a.ImportBatchId = r.ImportBatchId
                AND a.SourceRowNumber = r.SourceRowNumber)
            AND ISJSON(r.NormalizedDataJson) = 1
            AND NULLIF(JSON_VALUE(CASE WHEN ISJSON(r.NormalizedDataJson) = 1 THEN r.NormalizedDataJson ELSE '{}' END, '$.PassportNumber'), '') IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM hr.ImportIssue i WHERE i.ImportBatchId = r.ImportBatchId
                AND i.ResolvedOn IS NULL AND i.Severity = 'Error'
                AND (i.SourceRowNumber = r.SourceRowNumber OR i.SourceRowNumber IS NULL));

    UPDATE b SET Status = 'Staged'
        FROM hr.ImportBatch b JOIN @AffectedBatches a ON a.ImportBatchId = b.ImportBatchId
        WHERE b.Status = 'Review'
            AND EXISTS (SELECT 1 FROM hr.EmployeeImportRow r WHERE r.ImportBatchId = b.ImportBatchId)
            AND NOT EXISTS (SELECT 1 FROM hr.EmployeeImportRow r WHERE r.ImportBatchId = b.ImportBatchId AND r.ValidationStatus <> 'Valid')
            AND NOT EXISTS (SELECT 1 FROM hr.ImportIssue i WHERE i.ImportBatchId = b.ImportBatchId AND i.ResolvedOn IS NULL);
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;

-- Refresh missing adjacent comparisons after deploying the current procedures.
-- Existing valid comparisons retain their IDs/detection dates. This does not rely
-- on an extended-property flag that a deployment profile might otherwise drop.
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @RefreshEmploymentId bigint;
    DECLARE refresh_types CURSOR LOCAL FAST_FORWARD FOR SELECT EmploymentId FROM hr.Employment ORDER BY EmploymentId;
    OPEN refresh_types; FETCH NEXT FROM refresh_types INTO @RefreshEmploymentId;
    WHILE @@FETCH_STATUS=0
    BEGIN
        EXEC hr.spEmployeeHistory_RefreshChanges @EmploymentId=@RefreshEmploymentId;
        FETCH NEXT FROM refresh_types INTO @RefreshEmploymentId;
    END;
    CLOSE refresh_types; DEALLOCATE refresh_types;
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT>0 ROLLBACK;
    THROW;
END CATCH;
