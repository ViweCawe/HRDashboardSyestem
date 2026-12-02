CREATE PROCEDURE [hr].[spEmployeeHistory_RefreshChanges] @EmploymentId bigint
AS
BEGIN
    SET NOCOUNT ON;
    -- Called inside the publication transaction. Source snapshots are immutable;
    -- only obsolete, unconfirmed derived comparisons may be replaced.
    IF @@TRANCOUNT = 0 THROW 50001, 'History refresh requires the publication transaction.', 1;
    DECLARE @Pairs TABLE (SnapshotId bigint PRIMARY KEY, PreviousSnapshotId bigint);
    INSERT @Pairs SELECT s.SnapshotId, LAG(s.SnapshotId) OVER (ORDER BY s.SnapshotDate)
        FROM hr.EmployeeSnapshot s JOIN hr.ImportBatch b ON b.ImportBatchId = s.SourceBatchId
        WHERE s.EmploymentId = @EmploymentId AND b.Status = 'Published';
    IF EXISTS (SELECT 1 FROM hr.EmploymentChange c WHERE c.EmploymentId = @EmploymentId AND c.IsConfirmed = 1
        AND NOT EXISTS (SELECT 1 FROM @Pairs p WHERE p.SnapshotId = c.NewSnapshotId AND p.PreviousSnapshotId = c.PreviousSnapshotId))
        THROW 50001, 'This operation changes a confirmed movement comparison. HR review is required before changing its source snapshots.', 1;
    DELETE c FROM hr.EmploymentChange c WHERE c.EmploymentId = @EmploymentId AND c.IsConfirmed = 0
        AND NOT EXISTS (SELECT 1 FROM @Pairs p WHERE p.SnapshotId = c.NewSnapshotId AND p.PreviousSnapshotId = c.PreviousSnapshotId);
    INSERT hr.EmploymentChange (EmploymentId, PreviousSnapshotId, NewSnapshotId, ChangedField, OldValue, NewValue,
        ChangeType, EffectiveDate, DetectedOn, IsConfirmed, SourceBatchId)
    SELECT @EmploymentId, p.SnapshotId, n.SnapshotId, v.ChangedField, v.OldValue, v.NewValue,
        CASE WHEN movement.CanConfirm = 1 THEN 'Transfer' ELSE 'DetectedChange' END,
        CASE WHEN movement.CanConfirm = 1 THEN source.TransferDate END,
        SYSUTCDATETIME(), movement.CanConfirm, n.SourceBatchId
    FROM @Pairs pair JOIN hr.EmployeeSnapshot n ON n.SnapshotId = pair.SnapshotId
    JOIN hr.EmployeeSnapshot p ON p.SnapshotId = pair.PreviousSnapshotId
    OUTER APPLY (SELECT TOP (1) TRY_CONVERT(date, JSON_VALUE(r.NormalizedDataJson, '$.TransferDate')) TransferDate
        FROM hr.EmployeeImportRow r WHERE r.ImportBatchId = n.SourceBatchId AND r.ResolvedEmploymentId = @EmploymentId ORDER BY r.SourceRowNumber) source
    CROSS APPLY (VALUES ('DepartmentId', CONVERT(nvarchar(500), p.DepartmentId), CONVERT(nvarchar(500), n.DepartmentId)),
        ('CostCentreId', CONVERT(nvarchar(500), p.CostCentreId), CONVERT(nvarchar(500), n.CostCentreId)),
        ('JobTitleId', CONVERT(nvarchar(500), p.JobTitleId), CONVERT(nvarchar(500), n.JobTitleId)),
        ('PositionId', CONVERT(nvarchar(500), p.PositionId), CONVERT(nvarchar(500), n.PositionId)),
        ('EmploymentTypeId', CONVERT(nvarchar(500), p.EmploymentTypeId), CONVERT(nvarchar(500), n.EmploymentTypeId)),
        ('EmployeeStatusId', CONVERT(nvarchar(500), p.EmployeeStatusId), CONVERT(nvarchar(500), n.EmployeeStatusId)),
        ('CompanyRuleId', CONVERT(nvarchar(500), p.CompanyRuleId), CONVERT(nvarchar(500), n.CompanyRuleId)),
        ('RemunerationDefinitionId', CONVERT(nvarchar(500), p.RemunerationDefinitionId), CONVERT(nvarchar(500), n.RemunerationDefinitionId)),
        ('SourceReportsToCode', CONVERT(nvarchar(500), p.SourceReportsToCode), CONVERT(nvarchar(500), n.SourceReportsToCode)),
        ('GenderCode', CONVERT(nvarchar(500), p.GenderCode), CONVERT(nvarchar(500), n.GenderCode)),
        ('RacialGroupCode', CONVERT(nvarchar(500), p.RacialGroupCode), CONVERT(nvarchar(500), n.RacialGroupCode)),
        ('Disability', CONVERT(nvarchar(500), p.Disability), CONVERT(nvarchar(500), n.Disability)),
        ('PlannedEndDate', CONVERT(nvarchar(500), p.PlannedEndDate, 23), CONVERT(nvarchar(500), n.PlannedEndDate, 23)),
        ('TerminationDate', CONVERT(nvarchar(500), p.TerminationDate, 23), CONVERT(nvarchar(500), n.TerminationDate, 23)),
        ('TerminationReasonId', CONVERT(nvarchar(500), p.TerminationReasonId), CONVERT(nvarchar(500), n.TerminationReasonId))) v(ChangedField, OldValue, NewValue)
    CROSS APPLY (SELECT CASE WHEN v.ChangedField IN ('DepartmentId','CostCentreId')
        AND v.OldValue IS NOT NULL AND v.NewValue IS NOT NULL
        AND source.TransferDate > p.SnapshotDate AND source.TransferDate <= n.SnapshotDate THEN 1 ELSE 0 END CanConfirm) movement
    WHERE ISNULL(v.OldValue, '') <> ISNULL(v.NewValue, '')
        AND NOT EXISTS (SELECT 1 FROM hr.EmploymentChange c WHERE c.EmploymentId = @EmploymentId
            AND c.NewSnapshotId = n.SnapshotId AND c.PreviousSnapshotId = p.SnapshotId AND c.ChangedField = v.ChangedField);
END;
