CREATE FUNCTION [hr].[EmployeeAssignmentAt] (@EmploymentId bigint, @AsOfDate date)
RETURNS TABLE
AS RETURN
(
    -- Classify a fact using evidence available at its work/source-period date,
    -- never a future employee snapshot or today's department.
    SELECT TOP (1) s.SnapshotDate AssignmentSnapshotDate,
        s.DepartmentId, d.Name DepartmentName, s.CostCentreId, c.Name CostCentreName
    FROM hr.EmployeeSnapshot s
    JOIN hr.ImportBatch b ON b.ImportBatchId = s.SourceBatchId
        AND b.Status = 'Published' AND b.SourceType = 'Employees'
    LEFT JOIN hr.Department d ON d.DepartmentId = s.DepartmentId
    LEFT JOIN hr.CostCentre c ON c.CostCentreId = s.CostCentreId
    WHERE s.EmploymentId = @EmploymentId AND s.SnapshotDate <= @AsOfDate
    ORDER BY s.SnapshotDate DESC, s.SnapshotId DESC
);
