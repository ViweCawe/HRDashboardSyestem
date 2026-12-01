CREATE PROCEDURE [hr].[spEmployee_MonthlyCounts] @Month date, @CompanyCode nvarchar(30) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF @Month < '00010201' THROW 50001, 'Select a reporting month with an available preceding month.', 1;
    DECLARE @Start date = DATEFROMPARTS(YEAR(@Month), MONTH(@Month), 1);
    SELECT m.MonthStart, latest.SnapshotDate,
        CASE WHEN latest.SnapshotDate IS NOT NULL THEN counts.ActivePeople END ActivePeople,
        CASE WHEN latest.SnapshotDate IS NOT NULL THEN counts.SnapshotRecords END SnapshotRecords
    FROM (VALUES (DATEADD(month, -1, @Start)), (@Start)) m(MonthStart)
    OUTER APPLY (SELECT MAX(s.SnapshotDate) SnapshotDate FROM hr.EmployeeSnapshot s
        JOIN hr.ImportBatch b ON b.ImportBatchId = s.SourceBatchId
        JOIN hr.Employment employee ON employee.EmploymentId = s.EmploymentId
        JOIN hr.Company company ON company.CompanyId = employee.CompanyId
        WHERE b.Status = 'Published' AND b.SourceType = 'Employees'
            AND (@CompanyCode IS NULL OR company.Code = @CompanyCode)
            AND s.SnapshotDate >= m.MonthStart AND s.SnapshotDate <= EOMONTH(m.MonthStart)) latest
    OUTER APPLY (SELECT COUNT(DISTINCT CASE WHEN e.DateEngaged <= s.SnapshotDate AND (UPPER(es.Code) = 'A' OR UPPER(es.Name) = 'ACTIVE') THEN e.PersonId END) ActivePeople,
        COUNT(*) SnapshotRecords
        FROM hr.EmployeeSnapshot s JOIN hr.Employment e ON e.EmploymentId = s.EmploymentId
        JOIN hr.EmployeeStatus es ON es.EmployeeStatusId = s.EmployeeStatusId
        JOIN hr.Company c ON c.CompanyId = e.CompanyId
        JOIN hr.ImportBatch b ON b.ImportBatchId = s.SourceBatchId
        WHERE (@CompanyCode IS NULL OR c.Code = @CompanyCode) AND s.SnapshotDate = latest.SnapshotDate AND b.Status = 'Published' AND b.SourceType = 'Employees') counts
    ORDER BY m.MonthStart;
END;
