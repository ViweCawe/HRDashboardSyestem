CREATE PROCEDURE [hr].[spHoursImport_Stage]
    @FileName nvarchar(260), @FileHash char(64), @PeriodStart date, @PeriodEnd date,
    @Layout nvarchar(20), @HoursFormat nvarchar(20), @Actor nvarchar(200),
    @RowsJson nvarchar(max), @IssuesJson nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
    IF @PeriodStart IS NULL OR @PeriodEnd IS NULL OR @PeriodStart > @PeriodEnd
        THROW 50001, 'Choose a valid hours reporting period.', 1;
    IF ISNULL(@Layout, '') NOT IN ('Clocking','Salaried','SalariedShift','Contract') OR ISNULL(@HoursFormat, '') NOT IN ('HoursMinutes','DecimalHours')
        THROW 50001, 'Choose the hours layout and quantity format explicitly.', 1;
    IF NULLIF(LTRIM(RTRIM(@Actor)), '') IS NULL
        THROW 50001, 'An authenticated user is required.', 1;
    IF ISJSON(@RowsJson) <> 1 OR ISJSON(@IssuesJson) <> 1
        THROW 50001, 'Invalid hours import payload.', 1;
    IF (SELECT COUNT(*) FROM OPENJSON(@RowsJson)) NOT BETWEEN 1 AND 20000
        THROW 50001, 'An hours file must contain 1 to 20000 source rows.', 1;

    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @BatchId bigint, @Status nvarchar(30), @PeriodId int;
        SELECT @BatchId = ImportBatchId, @Status = Status
        FROM hr.ImportBatch WITH (UPDLOCK, HOLDLOCK)
        WHERE SourceType = 'Hours' AND SourceAsOfDate = @PeriodEnd AND FileHash = @FileHash;

        IF @Status IN ('Published','Deleted')
        BEGIN
            IF @Status = 'Published' AND EXISTS
            (
                SELECT 1 FROM hr.ImportBatch b LEFT JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = b.ReportingPeriodId
                WHERE b.ImportBatchId = @BatchId AND (p.StartDate IS NULL OR p.StartDate <> @PeriodStart OR p.EndDate <> @PeriodEnd
                    OR ISNULL(b.HoursLayout, '') <> @Layout OR ISNULL(b.HoursFormat, '') <> @HoursFormat)
            )
                THROW 50001, 'This file is already published with different period/format settings. A reviewed correction is required.', 1;
            COMMIT;
            SELECT * FROM hr.ImportBatch WHERE ImportBatchId = @BatchId;
            RETURN;
        END;

        DECLARE @Grain nvarchar(20) = CASE WHEN @PeriodStart = @PeriodEnd THEN 'Day'
            WHEN DAY(@PeriodStart) = 1 AND @PeriodEnd = EOMONTH(@PeriodStart) THEN 'Month' ELSE 'Custom' END;
        SELECT @PeriodId = ReportingPeriodId FROM hr.ReportingPeriod WITH (UPDLOCK, HOLDLOCK)
        WHERE StartDate = @PeriodStart AND EndDate = @PeriodEnd AND Grain = @Grain;
        IF @PeriodId IS NULL
        BEGIN
            INSERT hr.ReportingPeriod (StartDate, EndDate, Grain) VALUES (@PeriodStart, @PeriodEnd, @Grain);
            SET @PeriodId = SCOPE_IDENTITY();
        END;

        DECLARE @Rows TABLE
        (
            SourceRowNumber int PRIMARY KEY, RawDataJson nvarchar(max),
            NormalizedDataJson nvarchar(max), ValidationStatus nvarchar(30)
        );
        INSERT @Rows SELECT SourceRowNumber, RawDataJson, NormalizedDataJson, ValidationStatus
        FROM OPENJSON(@RowsJson) WITH
        (
            SourceRowNumber int, RawDataJson nvarchar(max), NormalizedDataJson nvarchar(max), ValidationStatus nvarchar(30)
        );
        IF EXISTS (SELECT 1 FROM @Rows WHERE ISNULL(ISJSON(RawDataJson), 0) <> 1
            OR ISNULL(ISJSON(NormalizedDataJson), 0) <> 1 OR ISNULL(ValidationStatus, '') NOT IN ('Valid','Invalid'))
            THROW 50001, 'Invalid hours source rows.', 1;

        IF @BatchId IS NULL
        BEGIN
            INSERT hr.ImportBatch
                (SourceSystem, SourceType, FileName, FileHash, SourceAsOfDate, ReportingPeriodId,
                 HoursLayout, HoursFormat, ImportedOn, ImportedBy, Status, [RowCount])
            VALUES ('Sage', 'Hours', @FileName, @FileHash, @PeriodEnd, @PeriodId,
                @Layout, @HoursFormat, SYSUTCDATETIME(), @Actor, 'Staged', (SELECT COUNT(*) FROM @Rows));
            SET @BatchId = SCOPE_IDENTITY();
            INSERT hr.HoursImportRow (ImportBatchId, SourceRowNumber, RawDataJson, NormalizedDataJson, ValidationStatus)
            SELECT @BatchId, SourceRowNumber, RawDataJson, NormalizedDataJson, ValidationStatus FROM @Rows;
        END
        ELSE
        BEGIN
            IF EXISTS
            (
                SELECT 1 FROM (SELECT * FROM hr.HoursImportRow WHERE ImportBatchId = @BatchId) r
                FULL JOIN @Rows n ON n.SourceRowNumber = r.SourceRowNumber
                WHERE r.SourceRowNumber IS NULL OR n.SourceRowNumber IS NULL OR r.ValidationStatus = 'Published'
                    OR r.RawDataJson COLLATE Latin1_General_100_BIN2 <> n.RawDataJson COLLATE Latin1_General_100_BIN2
            )
                THROW 50001, 'Revalidation must preserve the original source rows. Changed source data needs a new file.', 1;
            UPDATE hr.ImportIssue SET ResolvedOn = SYSUTCDATETIME()
            WHERE ImportBatchId = @BatchId AND ResolvedOn IS NULL;
            UPDATE r SET NormalizedDataJson = n.NormalizedDataJson, ValidationStatus = n.ValidationStatus,
                ResolvedEmploymentId = NULL
            FROM hr.HoursImportRow r JOIN @Rows n ON n.SourceRowNumber = r.SourceRowNumber
            WHERE r.ImportBatchId = @BatchId;
            UPDATE hr.ImportBatch SET ReportingPeriodId = @PeriodId, HoursLayout = @Layout,
                HoursFormat = @HoursFormat, Status = 'Staged'
            WHERE ImportBatchId = @BatchId;
        END;

        INSERT hr.ImportIssue (ImportBatchId, SourceRowNumber, SourceField, RuleCode, Message, Severity)
        SELECT @BatchId, SourceRowNumber, SourceField, RuleCode, Message, Severity
        FROM OPENJSON(@IssuesJson) WITH
        (
            SourceRowNumber int, SourceField nvarchar(100), RuleCode nvarchar(80), Message nvarchar(1000), Severity nvarchar(20)
        );
        EXEC hr.spHoursImport_ValidateLinks @ImportBatchId = @BatchId;
        COMMIT;
        SELECT * FROM hr.ImportBatch WHERE ImportBatchId = @BatchId;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK;
        THROW;
    END CATCH;
END;
