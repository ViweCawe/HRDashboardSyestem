CREATE PROCEDURE [hr].[spHoursImport_Publish]
    @ImportBatchId bigint
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Status nvarchar(30), @PeriodId int, @Start date, @End date,
            @Layout nvarchar(20), @Format nvarchar(20);
        SELECT @Status = b.Status, @PeriodId = b.ReportingPeriodId, @Layout = b.HoursLayout,
            @Format = b.HoursFormat, @Start = p.StartDate, @End = p.EndDate
        FROM hr.ImportBatch b WITH (UPDLOCK, HOLDLOCK)
        LEFT JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = b.ReportingPeriodId
        WHERE b.ImportBatchId = @ImportBatchId AND b.SourceType = 'Hours';
        IF @Status IS NULL THROW 50001, 'Hours import batch not found.', 1;
        IF @Status = 'Published'
        BEGIN
            COMMIT;
            RETURN;
        END;
        IF @Status = 'Deleted' THROW 50001, 'Restore this hours batch before publishing.', 1;
        IF @PeriodId IS NULL OR @Start IS NULL OR @End < @Start
            OR ISNULL(@Layout, '') NOT IN ('Clocking','Salaried','SalariedShift','Contract')
            OR ISNULL(@Format, '') NOT IN ('HoursMinutes','DecimalHours')
            THROW 50001, 'This batch is missing its hours period/layout/format settings.', 1;

        -- Recheck current employment intervals under the publication locks.
        EXEC hr.spHoursImport_ValidateLinks @ImportBatchId = @ImportBatchId;
        IF EXISTS (SELECT 1 FROM hr.HoursImportRow WHERE ImportBatchId = @ImportBatchId AND ValidationStatus <> 'Valid')
            OR EXISTS (SELECT 1 FROM hr.ImportIssue WHERE ImportBatchId = @ImportBatchId AND ResolvedOn IS NULL AND Severity = 'Error')
            THROW 50001, 'Resolve validation errors and recheck employee links before publishing hours.', 1;
        IF NOT EXISTS (SELECT 1 FROM hr.HoursImportRow WHERE ImportBatchId = @ImportBatchId)
            THROW 50001, 'An empty hours batch cannot publish.', 1;

        DECLARE @Categories TABLE (Code nvarchar(30) PRIMARY KEY, Name nvarchar(100));
        IF @Layout = 'Clocking'
            INSERT @Categories VALUES ('CLOCK_NORMAL','Normal Hours'), ('CLOCK_OT15','Over Time_15'),
                ('CLOCK_SUN15','Sunday_15'), ('CLOCK_SUN2','Sunday_2');
        ELSE
        BEGIN
            IF @Layout = 'Contract'
                INSERT @Categories VALUES ('SAL_NORMAL','Norm');
            INSERT @Categories VALUES ('SAL_OT1','OT1'), ('SAL_SUN15','Sun15'), ('SAL_SUNOT','SunOT'),
                ('SAL_PPH1','PPH1'), ('SAL_PPH2','PPH2');
        END;

        IF EXISTS
        (
            SELECT 1 FROM hr.HoursImportRow r
            WHERE r.ImportBatchId = @ImportBatchId AND
                (JSON_QUERY(r.NormalizedDataJson, '$.Values') IS NULL
                    OR LEFT(LTRIM(JSON_QUERY(r.NormalizedDataJson, '$.Values')), 1) <> '['
                    OR (JSON_VALUE(r.NormalizedDataJson, '$.WorkDate') IS NOT NULL
                        AND TRY_CONVERT(date, JSON_VALUE(r.NormalizedDataJson, '$.WorkDate')) IS NULL)
                    OR NOT EXISTS (SELECT 1 FROM OPENJSON(r.NormalizedDataJson, '$.Values')))
        )
            THROW 50001, 'An hours row is missing valid quantities or dates.', 1;

        SELECT r.StagingRowId, r.ResolvedEmploymentId EmploymentId,
            TRY_CONVERT(date, JSON_VALUE(r.NormalizedDataJson, '$.WorkDate')) WorkDate,
            valuesJson.CategoryCode,
            TRY_CONVERT(decimal(18,4), valuesJson.SourceQuantity) SourceQuantity,
            TRY_CONVERT(decimal(18,4), valuesJson.MinutesQuantity) MinutesQuantity,
            valuesJson.SourceQuantity SourceText, valuesJson.MinutesQuantity MinutesText
        INTO #Values
        FROM hr.HoursImportRow r
        CROSS APPLY OPENJSON(r.NormalizedDataJson, '$.Values') WITH
        (
            CategoryCode nvarchar(30), SourceQuantity nvarchar(100), MinutesQuantity nvarchar(100)
        ) valuesJson
        WHERE r.ImportBatchId = @ImportBatchId;

        -- Validate conversion again in SQL: no rounding, negative quantities or
        -- categories from a different layout can bypass the reader contract.
        IF EXISTS
        (
            SELECT 1 FROM #Values v
            WHERE v.EmploymentId IS NULL OR v.SourceQuantity IS NULL OR v.MinutesQuantity IS NULL
                OR v.SourceQuantity < 0 OR v.MinutesQuantity < 0
                OR v.SourceText LIKE '%[^0-9.]%' OR v.MinutesText LIKE '%[^0-9.]%'
                OR (CHARINDEX('.', v.SourceText) > 0 AND LEN(v.SourceText) - CHARINDEX('.', v.SourceText)
                    > CASE WHEN @Format = 'HoursMinutes' THEN 2 ELSE 4 END)
                OR (CHARINDEX('.', v.MinutesText) > 0 AND LEN(v.MinutesText) - CHARINDEX('.', v.MinutesText) > 4)
                OR TRY_CONVERT(decimal(28,10), v.SourceText) <> v.SourceQuantity
                OR TRY_CONVERT(decimal(28,10), v.MinutesText) <> v.MinutesQuantity
                OR NOT EXISTS (SELECT 1 FROM @Categories c WHERE c.Code = v.CategoryCode)
                OR (@Format = 'DecimalHours' AND v.MinutesQuantity <> v.SourceQuantity * CONVERT(decimal(3,0), 60))
                OR (@Format = 'HoursMinutes' AND
                    ((v.SourceQuantity - FLOOR(v.SourceQuantity)) * 100 >= 60
                        OR (v.SourceQuantity - FLOOR(v.SourceQuantity)) * 100 <> FLOOR((v.SourceQuantity - FLOOR(v.SourceQuantity)) * 100)
                        OR v.MinutesQuantity <> FLOOR(v.SourceQuantity) * 60 + (v.SourceQuantity - FLOOR(v.SourceQuantity)) * 100))
                OR (v.WorkDate IS NOT NULL AND (v.WorkDate < @Start OR v.WorkDate > @End))
        )
            THROW 50001, 'Hours quantities or dates do not match the selected format, layout and period.', 1;

        IF EXISTS
        (
            SELECT EmploymentId, CategoryCode, WorkDate FROM #Values
            GROUP BY EmploymentId, CategoryCode, WorkDate HAVING COUNT(*) > 1
        )
            THROW 50001, 'Duplicate employee/category/work-date quantities exist within this hours file.', 1;

        -- A period total cannot be combined with dated rows for the same category.
        IF EXISTS
        (
            SELECT 1 FROM #Values a JOIN #Values b ON a.EmploymentId = b.EmploymentId
                AND a.CategoryCode = b.CategoryCode AND a.WorkDate IS NULL AND b.WorkDate IS NOT NULL
        )
            THROW 50001, 'Do not mix period totals and dated rows for the same employee/category.', 1;

        IF EXISTS
        (
            SELECT 1 FROM #Values v
            JOIN hr.HoursEntry existing WITH (UPDLOCK, HOLDLOCK) ON existing.EmploymentId = v.EmploymentId
            JOIN hr.HoursCategory category ON category.HoursCategoryId = existing.HoursCategoryId AND category.Code = v.CategoryCode
            JOIN hr.ReportingPeriod period ON period.ReportingPeriodId = existing.ReportingPeriodId
            WHERE
                (v.WorkDate IS NULL AND
                    ((existing.WorkDate IS NULL AND period.StartDate <= @End AND period.EndDate >= @Start)
                        OR existing.WorkDate BETWEEN @Start AND @End))
                OR (v.WorkDate IS NOT NULL AND
                    (existing.WorkDate = v.WorkDate
                        OR (existing.WorkDate IS NULL AND v.WorkDate BETWEEN period.StartDate AND period.EndDate)))
        )
            THROW 50001, 'These hours overlap existing records, including retained deleted imports. A reviewed correction is required; records cannot be duplicated.', 1;

        IF EXISTS
        (
            SELECT 1 FROM hr.HoursCategory c JOIN @Categories expected ON expected.Code = c.Code
            WHERE c.QuantityBasis <> 'SourceReported' OR c.Name <> expected.Name
        )
            THROW 50001, 'An hours category conflicts with its source-reported definition. Review the category mapping.', 1;
        INSERT hr.HoursCategory (Code, Name, QuantityBasis)
        SELECT expected.Code, expected.Name, 'SourceReported' FROM @Categories expected
        WHERE NOT EXISTS (SELECT 1 FROM hr.HoursCategory c WITH (UPDLOCK, HOLDLOCK) WHERE c.Code = expected.Code);

        INSERT hr.HoursEntry
            (EmploymentId, ReportingPeriodId, HoursCategoryId, WorkDate, MinutesQuantity, SourceQuantity, SourceStagingRowId, SourceBatchId)
        SELECT v.EmploymentId, @PeriodId, c.HoursCategoryId, v.WorkDate, v.MinutesQuantity,
            v.SourceQuantity, v.StagingRowId, @ImportBatchId
        FROM #Values v JOIN hr.HoursCategory c ON c.Code = v.CategoryCode;
        UPDATE hr.HoursImportRow SET ValidationStatus = 'Published' WHERE ImportBatchId = @ImportBatchId;
        UPDATE hr.ImportBatch SET Status = 'Published' WHERE ImportBatchId = @ImportBatchId;
        COMMIT;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
