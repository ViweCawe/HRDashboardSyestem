CREATE FUNCTION [hr].[LeaveReportFacts] (@FromDate date, @ToDate date)
RETURNS TABLE
AS RETURN
(
    SELECT l.EmploymentId, e.PersonId, e.EmployeeCode, e.DateEngaged,
        COALESCE(person.DisplayName, CONCAT(person.FirstName, ' ', person.LastName)) DisplayName,
        t.Code LeaveTypeCode, p.StartDate PeriodStart, p.EndDate PeriodEnd, l.Taken DaysTaken,
        assignment.DepartmentId, assignment.DepartmentName, assignment.CostCentreId, assignment.CostCentreName
    FROM hr.LeaveBalance l
    JOIN hr.ImportBatch b ON b.ImportBatchId = l.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'LeaveBalances'
    JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = l.ReportingPeriodId
    JOIN hr.LeaveType t ON t.LeaveTypeId = l.LeaveTypeId AND t.UnitCode = 'Days'
    JOIN hr.Employment e ON e.EmploymentId = l.EmploymentId
    JOIN hr.Person person ON person.PersonId = e.PersonId
    OUTER APPLY hr.EmployeeAssignmentAt(l.EmploymentId, p.EndDate) assignment
    WHERE l.TakenBasis = 'Period' AND p.StartDate >= @FromDate AND p.EndDate <= @ToDate
);
