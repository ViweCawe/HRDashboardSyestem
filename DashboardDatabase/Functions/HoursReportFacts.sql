CREATE FUNCTION [hr].[HoursReportFacts] (@FromDate date, @ToDate date)
RETURNS TABLE
AS RETURN
(
    SELECT h.HoursEntryId, h.EmploymentId, e.PersonId, e.EmployeeCode, e.DateEngaged,
        COALESCE(person.DisplayName, CONCAT(person.FirstName, ' ', person.LastName)) DisplayName,
        p.StartDate PeriodStart, p.EndDate PeriodEnd, h.WorkDate,
        c.HoursCategoryId, c.Code CategoryCode, c.Name CategoryName,
        b.HoursLayout, b.HoursFormat, h.SourceQuantity, h.MinutesQuantity, b.FileName,
        assignment.AssignmentSnapshotDate, assignment.DepartmentId, assignment.DepartmentName,
        assignment.CostCentreId, assignment.CostCentreName
    FROM hr.HoursEntry h
    JOIN hr.ImportBatch b ON b.ImportBatchId = h.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'Hours'
    JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = h.ReportingPeriodId
    JOIN hr.HoursCategory c ON c.HoursCategoryId = h.HoursCategoryId
    JOIN hr.Employment e ON e.EmploymentId = h.EmploymentId
    JOIN hr.Person person ON person.PersonId = e.PersonId
    OUTER APPLY hr.EmployeeAssignmentAt(h.EmploymentId, COALESCE(h.WorkDate, p.EndDate)) assignment
    WHERE COALESCE(h.WorkDate, p.StartDate) >= @FromDate AND COALESCE(h.WorkDate, p.EndDate) <= @ToDate
);
