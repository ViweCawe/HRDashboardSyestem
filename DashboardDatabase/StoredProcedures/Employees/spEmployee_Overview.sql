CREATE PROCEDURE [hr].[spEmployee_Overview] @EmploymentId bigint, @HistoryFromDate date = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT e.PersonId, e.EmploymentId, e.EmployeeCode, p.FirstName, p.LastName, p.DateOfBirth, COALESCE(p.DisplayName, CONCAT(p.FirstName, ' ', p.LastName)) DisplayName,
        e.DateEngaged, s.TerminationDate, s.PlannedEndDate, s.SnapshotDate, es.Name StatusName,
        d.Name DepartmentName, j.Name JobTitleName, pos.Name PositionName, s.GenderCode, s.RacialGroupCode, cr.Name CompanyRuleName, cc.Name CostCentreName, rd.Name RemunerationDefinitionName
    INTO #Linked
    FROM hr.Employment e JOIN hr.Person p ON p.PersonId = e.PersonId
    OUTER APPLY (SELECT TOP (1) ss.* FROM hr.EmployeeSnapshot ss JOIN hr.ImportBatch b ON b.ImportBatchId = ss.SourceBatchId AND b.Status = 'Published'
        WHERE ss.EmploymentId = e.EmploymentId ORDER BY ss.SnapshotDate DESC) s
    LEFT JOIN hr.EmployeeStatus es ON es.EmployeeStatusId = s.EmployeeStatusId
    LEFT JOIN hr.Department d ON d.DepartmentId = s.DepartmentId
    LEFT JOIN hr.JobTitle j ON j.JobTitleId = s.JobTitleId
    LEFT JOIN hr.Position pos ON pos.PositionId = s.PositionId
    LEFT JOIN hr.CompanyRule cr ON cr.CompanyRuleId = s.CompanyRuleId
    LEFT JOIN hr.CostCentre cc ON cc.CostCentreId = s.CostCentreId
    LEFT JOIN hr.RemunerationDefinition rd ON rd.RemunerationDefinitionId = s.RemunerationDefinitionId
    WHERE e.PersonId = (SELECT PersonId FROM hr.Employment WHERE EmploymentId = @EmploymentId);
    SELECT * FROM #Linked WHERE EmploymentId = @EmploymentId;
    SELECT * FROM #Linked ORDER BY DateEngaged DESC;
    SELECT s.SnapshotDate, s.PlannedEndDate, s.TerminationDate, es.Name StatusName, d.Name DepartmentName,
        cc.Name CostCentreName, j.Name JobTitleName, cr.Name CompanyRuleName, rd.Name RemunerationDefinitionName
    FROM hr.EmployeeSnapshot s JOIN hr.ImportBatch b ON b.ImportBatchId = s.SourceBatchId AND b.Status = 'Published'
    LEFT JOIN hr.EmployeeStatus es ON es.EmployeeStatusId = s.EmployeeStatusId
    LEFT JOIN hr.Department d ON d.DepartmentId = s.DepartmentId
    LEFT JOIN hr.CostCentre cc ON cc.CostCentreId = s.CostCentreId
    LEFT JOIN hr.JobTitle j ON j.JobTitleId = s.JobTitleId
    LEFT JOIN hr.CompanyRule cr ON cr.CompanyRuleId = s.CompanyRuleId
    LEFT JOIN hr.RemunerationDefinition rd ON rd.RemunerationDefinitionId = s.RemunerationDefinitionId
    WHERE s.EmploymentId = @EmploymentId AND (@HistoryFromDate IS NULL OR s.SnapshotDate >= @HistoryFromDate) ORDER BY s.SnapshotDate DESC;
    SELECT CASE c.ChangedField
            WHEN 'DepartmentId' THEN 'Department'
            WHEN 'CostCentreId' THEN 'Cost centre'
            WHEN 'JobTitleId' THEN 'Job title'
            WHEN 'PositionId' THEN 'Position'
            WHEN 'EmployeeStatusId' THEN 'Employee status'
            WHEN 'CompanyRuleId' THEN 'Employee type'
            WHEN 'RemunerationDefinitionId' THEN 'Remuneration definition'
            WHEN 'TerminationReasonId' THEN 'Termination reason'
            WHEN 'SourceReportsToCode' THEN 'Reports to'
            WHEN 'GenderCode' THEN 'Gender'
            WHEN 'RacialGroupCode' THEN 'Racial group'
            WHEN 'PlannedEndDate' THEN 'Planned end date'
            WHEN 'TerminationDate' THEN 'Termination date'
            ELSE c.ChangedField
        END FieldName,
        CASE c.ChangedField
            WHEN 'DepartmentId' THEN COALESCE((SELECT Name FROM hr.Department WHERE DepartmentId = TRY_CONVERT(int, c.OldValue)), c.OldValue)
            WHEN 'CostCentreId' THEN COALESCE((SELECT Name FROM hr.CostCentre WHERE CostCentreId = TRY_CONVERT(int, c.OldValue)), c.OldValue)
            WHEN 'JobTitleId' THEN COALESCE((SELECT Name FROM hr.JobTitle WHERE JobTitleId = TRY_CONVERT(int, c.OldValue)), c.OldValue)
            WHEN 'PositionId' THEN COALESCE((SELECT Name FROM hr.Position WHERE PositionId = TRY_CONVERT(int, c.OldValue)), c.OldValue)
            WHEN 'EmployeeStatusId' THEN COALESCE((SELECT Name FROM hr.EmployeeStatus WHERE EmployeeStatusId = TRY_CONVERT(int, c.OldValue)), c.OldValue)
            WHEN 'CompanyRuleId' THEN COALESCE((SELECT Name FROM hr.CompanyRule WHERE CompanyRuleId = TRY_CONVERT(int, c.OldValue)), c.OldValue)
            WHEN 'RemunerationDefinitionId' THEN COALESCE((SELECT Name FROM hr.RemunerationDefinition WHERE RemunerationDefinitionId = TRY_CONVERT(int, c.OldValue)), c.OldValue)
            WHEN 'TerminationReasonId' THEN COALESCE((SELECT Name FROM hr.TerminationReason WHERE TerminationReasonId = TRY_CONVERT(int, c.OldValue)), c.OldValue)
            ELSE c.OldValue END OldValue,
        CASE c.ChangedField
            WHEN 'DepartmentId' THEN COALESCE((SELECT Name FROM hr.Department WHERE DepartmentId = TRY_CONVERT(int, c.NewValue)), c.NewValue)
            WHEN 'CostCentreId' THEN COALESCE((SELECT Name FROM hr.CostCentre WHERE CostCentreId = TRY_CONVERT(int, c.NewValue)), c.NewValue)
            WHEN 'JobTitleId' THEN COALESCE((SELECT Name FROM hr.JobTitle WHERE JobTitleId = TRY_CONVERT(int, c.NewValue)), c.NewValue)
            WHEN 'PositionId' THEN COALESCE((SELECT Name FROM hr.Position WHERE PositionId = TRY_CONVERT(int, c.NewValue)), c.NewValue)
            WHEN 'EmployeeStatusId' THEN COALESCE((SELECT Name FROM hr.EmployeeStatus WHERE EmployeeStatusId = TRY_CONVERT(int, c.NewValue)), c.NewValue)
            WHEN 'CompanyRuleId' THEN COALESCE((SELECT Name FROM hr.CompanyRule WHERE CompanyRuleId = TRY_CONVERT(int, c.NewValue)), c.NewValue)
            WHEN 'RemunerationDefinitionId' THEN COALESCE((SELECT Name FROM hr.RemunerationDefinition WHERE RemunerationDefinitionId = TRY_CONVERT(int, c.NewValue)), c.NewValue)
            WHEN 'TerminationReasonId' THEN COALESCE((SELECT Name FROM hr.TerminationReason WHERE TerminationReasonId = TRY_CONVERT(int, c.NewValue)), c.NewValue)
            ELSE c.NewValue END NewValue, c.ChangeType, c.EffectiveDate, c.IsConfirmed
    FROM hr.EmploymentChange c WHERE c.EmploymentId = @EmploymentId
        AND (@HistoryFromDate IS NULL OR EXISTS (SELECT 1 FROM hr.EmployeeSnapshot n WHERE n.SnapshotId = c.NewSnapshotId AND n.SnapshotDate >= @HistoryFromDate))
        AND EXISTS (SELECT 1 FROM hr.ImportBatch b WHERE b.ImportBatchId = c.SourceBatchId AND b.Status = 'Published') ORDER BY c.DetectedOn DESC, c.EmploymentChangeId;
END;
