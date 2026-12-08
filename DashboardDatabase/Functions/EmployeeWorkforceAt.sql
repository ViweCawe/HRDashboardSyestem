CREATE FUNCTION [hr].[EmployeeWorkforceAt] (@AsOfDate date)
RETURNS TABLE
AS RETURN
(
    -- The single-company source contributes its latest actual export within the
    -- month, up to the selected date. Missing months are never carried forward.
    WITH Dates AS (
        SELECT MAX(s.SnapshotDate) SnapshotDate
        FROM hr.EmployeeSnapshot s JOIN hr.ImportBatch b ON b.ImportBatchId = s.SourceBatchId
        WHERE b.Status = 'Published' AND b.SourceType = 'Employees'
            AND s.SnapshotDate >= DATEFROMPARTS(YEAR(@AsOfDate), MONTH(@AsOfDate), 1)
            AND s.SnapshotDate <= @AsOfDate
    )
    SELECT e.PersonId, e.EmploymentId, e.EmployeeCode,
        COALESCE(p.DisplayName, CONCAT(p.FirstName, ' ', p.LastName)) DisplayName,
        e.DateEngaged, s.TerminationDate, s.PlannedEndDate, s.SnapshotDate,
        s.EmployeeStatusId StatusId, es.Name StatusName,
        CONVERT(bit, CASE WHEN UPPER(es.Code) = 'A' OR UPPER(es.Name) = 'ACTIVE' THEN 1 ELSE 0 END) IsActive,
        s.DepartmentId, d.Name DepartmentName, s.CostCentreId, cc.Name CostCentreName,
        j.Name JobTitleName, s.CompanyRuleId, cr.Name CompanyRuleName,
        s.RemunerationDefinitionId, rd.Name RemunerationDefinitionName,
        pattern.WorkPatternId, CASE pattern.WorkPatternId WHEN 1 THEN 'Office workers (Monday–Friday)' WHEN 2 THEN 'Shift workers' ELSE 'Unclassified' END WorkPatternName
    FROM hr.Employment e JOIN hr.Person p ON p.PersonId = e.PersonId CROSS JOIN Dates dates
    JOIN hr.EmployeeSnapshot s ON s.EmploymentId = e.EmploymentId AND s.SnapshotDate = dates.SnapshotDate
    JOIN hr.ImportBatch b ON b.ImportBatchId = s.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'Employees'
    LEFT JOIN hr.EmployeeStatus es ON es.EmployeeStatusId = s.EmployeeStatusId
    LEFT JOIN hr.Department d ON d.DepartmentId = s.DepartmentId
    LEFT JOIN hr.CostCentre cc ON cc.CostCentreId = s.CostCentreId
    LEFT JOIN hr.JobTitle j ON j.JobTitleId = s.JobTitleId
    LEFT JOIN hr.CompanyRule cr ON cr.CompanyRuleId = s.CompanyRuleId
    LEFT JOIN hr.RemunerationDefinition rd ON rd.RemunerationDefinitionId = s.RemunerationDefinitionId
    CROSS APPLY (SELECT CASE UPPER(REPLACE(LTRIM(RTRIM(rd.Name)), ' ', ''))
        WHEN 'SALARIED' THEN 1 WHEN 'SALARIED0.5' THEN 2 WHEN 'CASUAL' THEN 2
        WHEN 'LEARNER' THEN 2 WHEN 'LEARNERS' THEN 2 WHEN 'LEARNERSHIP' THEN 2 WHEN 'LEANERS' THEN 2
        ELSE 0 END WorkPatternId) pattern
);
