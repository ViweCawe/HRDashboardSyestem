CREATE FUNCTION [hr].[EmployeeWorkforceAt] (@AsOfDate date)
RETURNS TABLE
AS RETURN
(
    -- Each company contributes its latest actual export within the requested
    -- month, up to the selected date. Missing months are never carried forward.
    WITH Dates AS (
        SELECT e.CompanyId, MAX(s.SnapshotDate) SnapshotDate
        FROM hr.EmployeeSnapshot s JOIN hr.Employment e ON e.EmploymentId = s.EmploymentId
        JOIN hr.ImportBatch b ON b.ImportBatchId = s.SourceBatchId
        WHERE b.Status = 'Published' AND b.SourceType = 'Employees'
            AND s.SnapshotDate >= DATEFROMPARTS(YEAR(@AsOfDate), MONTH(@AsOfDate), 1)
            AND s.SnapshotDate <= @AsOfDate
        GROUP BY e.CompanyId
    )
    SELECT e.PersonId, e.EmploymentId, e.EmployeeCode,
        COALESCE(p.DisplayName, CONCAT(p.FirstName, ' ', p.LastName)) DisplayName,
        e.CompanyId, co.Name CompanyName, e.DateEngaged, s.TerminationDate, s.PlannedEndDate, s.SnapshotDate,
        s.EmployeeStatusId StatusId, es.Name StatusName,
        CONVERT(bit, CASE WHEN UPPER(es.Code) = 'A' OR UPPER(es.Name) = 'ACTIVE' THEN 1 ELSE 0 END) IsActive,
        s.DepartmentId, d.Name DepartmentName, s.CostCentreId, cc.Name CostCentreName,
        j.Name JobTitleName, et.Name EmploymentTypeName, s.CompanyRuleId, cr.Name CompanyRuleName,
        s.RemunerationDefinitionId, rd.Name RemunerationDefinitionName,
        pattern.WorkPatternId, CASE pattern.WorkPatternId WHEN 1 THEN 'Office workers (Monday–Friday)' WHEN 2 THEN 'Shift workers' ELSE 'Unclassified' END WorkPatternName
    FROM Dates dates JOIN hr.Employment e ON e.CompanyId = dates.CompanyId
    JOIN hr.Person p ON p.PersonId = e.PersonId JOIN hr.Company co ON co.CompanyId = e.CompanyId
    JOIN hr.EmployeeSnapshot s ON s.EmploymentId = e.EmploymentId AND s.SnapshotDate = dates.SnapshotDate
    JOIN hr.ImportBatch b ON b.ImportBatchId = s.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'Employees'
    LEFT JOIN hr.EmployeeStatus es ON es.EmployeeStatusId = s.EmployeeStatusId
    LEFT JOIN hr.Department d ON d.DepartmentId = s.DepartmentId
    LEFT JOIN hr.CostCentre cc ON cc.CostCentreId = s.CostCentreId
    LEFT JOIN hr.JobTitle j ON j.JobTitleId = s.JobTitleId
    LEFT JOIN hr.EmploymentType et ON et.EmploymentTypeId = s.EmploymentTypeId
    LEFT JOIN hr.CompanyRule cr ON cr.CompanyRuleId = s.CompanyRuleId
    LEFT JOIN hr.RemunerationDefinition rd ON rd.RemunerationDefinitionId = s.RemunerationDefinitionId
    CROSS APPLY (SELECT CASE UPPER(REPLACE(LTRIM(RTRIM(rd.Name)), ' ', ''))
        WHEN 'SALARIED' THEN 1 WHEN 'SALARIED0.5' THEN 2 WHEN 'CASUAL' THEN 2
        WHEN 'LEARNER' THEN 2 WHEN 'LEARNERS' THEN 2 WHEN 'LEARNERSHIP' THEN 2 WHEN 'LEANERS' THEN 2
        ELSE 0 END WorkPatternId) pattern
);
