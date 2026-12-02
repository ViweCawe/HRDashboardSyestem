CREATE PROCEDURE [hr].[spEmployee_MonthlyCounts] @Month date, @CompanyCode nvarchar(30) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF @Month < '00010201' THROW 50001, 'Select a reporting month with an available preceding month.', 1;
    DECLARE @Start date = DATEFROMPARTS(YEAR(@Month), MONTH(@Month), 1);
    SELECT m.MonthStart, counts.SnapshotDate,
        CASE WHEN counts.SnapshotDate IS NOT NULL THEN counts.ActivePeople END ActivePeople,
        CASE WHEN counts.SnapshotDate IS NOT NULL THEN counts.SnapshotRecords END SnapshotRecords
    FROM (VALUES (DATEADD(month, -1, @Start)), (@Start)) m(MonthStart)
    OUTER APPLY (SELECT MAX(p.SnapshotDate) SnapshotDate,
        COUNT(DISTINCT CASE WHEN p.IsActive = 1 AND p.DateEngaged <= p.SnapshotDate THEN p.PersonId END) ActivePeople,
        COUNT(*) SnapshotRecords
        FROM hr.EmployeeWorkforceAt(EOMONTH(m.MonthStart)) p JOIN hr.Company c ON c.CompanyId = p.CompanyId
        WHERE @CompanyCode IS NULL OR c.Code = @CompanyCode) counts
    ORDER BY m.MonthStart;
END;
