CREATE PROCEDURE [hr].[spHoursImport_ValidateLinks]
    @ImportBatchId bigint
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT = 0
        THROW 50001, 'Hours link validation requires an import transaction.', 1;

    DECLARE @Start date, @End date, @Status nvarchar(30);
    SELECT @Start = p.StartDate, @End = p.EndDate, @Status = b.Status
    FROM hr.ImportBatch b WITH (UPDLOCK, HOLDLOCK)
    JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = b.ReportingPeriodId
    WHERE b.ImportBatchId = @ImportBatchId AND b.SourceType = 'Hours';
    IF @Status IS NULL OR @Status NOT IN ('Staged','Review')
        THROW 50001, 'Only an unpublished hours batch can recheck employee links.', 1;

    UPDATE hr.ImportIssue SET ResolvedOn = SYSUTCDATETIME()
    WHERE ImportBatchId = @ImportBatchId AND ResolvedOn IS NULL
        AND RuleCode IN ('HoursUnknownEmployee','HoursAmbiguousEmployee','HoursDuplicateBinding');
    UPDATE hr.HoursImportRow SET ResolvedEmploymentId = NULL
    WHERE ImportBatchId = @ImportBatchId;

    SELECT r.StagingRowId, r.SourceRowNumber,
        TRY_CONVERT(date, JSON_VALUE(r.NormalizedDataJson, '$.WorkDate')) WorkDate,
        candidates.EmploymentId, candidates.Matches
    INTO #Bindings
    FROM hr.HoursImportRow r
    OUTER APPLY
    (
        SELECT MIN(e.EmploymentId) EmploymentId, COUNT(*) Matches
        FROM hr.Employment e WITH (UPDLOCK, HOLDLOCK)
        WHERE e.EmployeeCode = JSON_VALUE(r.NormalizedDataJson, '$.EmployeeCode')
            AND (JSON_VALUE(r.NormalizedDataJson, '$.DateEngaged') IS NULL
                OR e.DateEngaged = TRY_CONVERT(date, JSON_VALUE(r.NormalizedDataJson, '$.DateEngaged')))
            AND e.DateEngaged <= COALESCE(TRY_CONVERT(date, JSON_VALUE(r.NormalizedDataJson, '$.WorkDate')), @End)
            AND (e.TerminationDate IS NULL
                OR e.TerminationDate >= COALESCE(TRY_CONVERT(date, JSON_VALUE(r.NormalizedDataJson, '$.WorkDate')), @Start))
            AND EXISTS
            (
                SELECT 1 FROM hr.EmployeeSnapshot s
                JOIN hr.ImportBatch employeeBatch ON employeeBatch.ImportBatchId = s.SourceBatchId
                WHERE s.EmploymentId = e.EmploymentId AND employeeBatch.Status = 'Published'
                    AND employeeBatch.SourceType = 'Employees'
            )
    ) candidates
    WHERE r.ImportBatchId = @ImportBatchId
        AND NOT EXISTS
        (
            SELECT 1 FROM hr.ImportIssue i
            WHERE i.ImportBatchId = @ImportBatchId AND i.ResolvedOn IS NULL AND i.Severity = 'Error'
                AND (i.SourceRowNumber IS NULL OR i.SourceRowNumber = r.SourceRowNumber)
        );

    INSERT hr.ImportIssue (ImportBatchId, SourceRowNumber, SourceField, RuleCode, Message, Severity)
    SELECT @ImportBatchId, SourceRowNumber, 'Employee Code',
        CASE WHEN Matches = 0 THEN 'HoursUnknownEmployee' ELSE 'HoursAmbiguousEmployee' END,
        CASE WHEN Matches = 0
            THEN 'No published employee engagement matches this code and hours period. Import the employee record first, then recheck links.'
            ELSE 'This code matches multiple engagements in the period. Supply Date Engaged or dated Work Date rows; names cannot resolve this safely.' END,
        'Error'
    FROM #Bindings WHERE Matches <> 1;

    UPDATE r SET ResolvedEmploymentId = links.EmploymentId
    FROM hr.HoursImportRow r JOIN #Bindings links ON links.StagingRowId = r.StagingRowId
    WHERE links.Matches = 1;

    INSERT hr.ImportIssue (ImportBatchId, SourceRowNumber, SourceField, RuleCode, Message, Severity)
    SELECT @ImportBatchId, links.SourceRowNumber, 'Employee Code', 'HoursDuplicateBinding',
        'Multiple source rows link to the same engagement/work date. Consolidate them in the export before importing.', 'Error'
    FROM #Bindings links
    WHERE links.Matches = 1 AND EXISTS
    (
        SELECT 1 FROM #Bindings other
        WHERE other.Matches = 1 AND other.StagingRowId <> links.StagingRowId
            AND other.EmploymentId = links.EmploymentId
            AND (other.WorkDate = links.WorkDate OR (other.WorkDate IS NULL AND links.WorkDate IS NULL))
    );

    UPDATE r SET ValidationStatus = CASE WHEN r.ResolvedEmploymentId IS NULL OR EXISTS
    (
        SELECT 1 FROM hr.ImportIssue i
        WHERE i.ImportBatchId = @ImportBatchId AND i.ResolvedOn IS NULL AND i.Severity = 'Error'
            AND (i.SourceRowNumber IS NULL OR i.SourceRowNumber = r.SourceRowNumber)
    ) THEN 'Invalid' ELSE 'Valid' END
    FROM hr.HoursImportRow r WHERE r.ImportBatchId = @ImportBatchId;

    UPDATE hr.ImportBatch SET Status = CASE WHEN EXISTS
    (
        SELECT 1 FROM hr.HoursImportRow WHERE ImportBatchId = @ImportBatchId AND ValidationStatus <> 'Valid'
    ) OR EXISTS
    (
        SELECT 1 FROM hr.ImportIssue WHERE ImportBatchId = @ImportBatchId AND ResolvedOn IS NULL AND Severity = 'Error'
    ) THEN 'Review' ELSE 'Staged' END
    WHERE ImportBatchId = @ImportBatchId;
END;
