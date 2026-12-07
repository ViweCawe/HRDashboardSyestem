CREATE PROCEDURE [hr].[spEmployee_WorkforceTrend]
    @FromDate date, @AsOfDate date, @Search nvarchar(200) = NULL,
    @StatusId int = NULL, @CompanyRuleId int = NULL, @CostCentreId int = NULL,
    @DepartmentId int = NULL, @RemunerationDefinitionId int = NULL, @WorkPatternId int = NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF @FromDate IS NULL OR @AsOfDate IS NULL OR @FromDate > @AsOfDate OR DATEDIFF(month, @FromDate, @AsOfDate) > 23
        THROW 50001, 'Choose a workforce trend period of up to 24 calendar months.', 1;
    ;WITH Months AS
    (
        SELECT DATEFROMPARTS(YEAR(@FromDate), MONTH(@FromDate), 1) Month
        UNION ALL
        SELECT DATEADD(month, 1, Month) FROM Months
        WHERE Month < DATEFROMPARTS(YEAR(@AsOfDate), MONTH(@AsOfDate), 1)
    )
    SELECT m.Month,
        CASE WHEN coverage.Records > 0 THEN totals.People END People,
        CASE WHEN coverage.Records > 0 THEN totals.ActivePeople END ActivePeople
    FROM Months m
    OUTER APPLY (SELECT CASE WHEN EOMONTH(m.Month) < @AsOfDate THEN EOMONTH(m.Month) ELSE @AsOfDate END AsOfDate) period
    OUTER APPLY (SELECT COUNT(*) Records FROM hr.EmployeeWorkforceAt(period.AsOfDate)) coverage
    OUTER APPLY
    (
        SELECT COUNT(DISTINCT p.PersonId) People,
            COUNT(DISTINCT CASE WHEN p.IsActive = 1 THEN p.PersonId END) ActivePeople
        FROM hr.EmployeeWorkforceAt(period.AsOfDate) p
        WHERE p.DateEngaged <= p.SnapshotDate
            AND (@Search IS NULL OR CHARINDEX(@Search, p.EmployeeCode) > 0 OR CHARINDEX(@Search, p.DisplayName) > 0)
            AND (@StatusId IS NULL OR p.StatusId = @StatusId)
            AND (@CompanyRuleId IS NULL OR p.CompanyRuleId = @CompanyRuleId)
            AND (@CostCentreId IS NULL OR p.CostCentreId = @CostCentreId)
            AND (@DepartmentId IS NULL OR p.DepartmentId = @DepartmentId)
            AND (@RemunerationDefinitionId IS NULL OR p.RemunerationDefinitionId = @RemunerationDefinitionId)
            AND (@WorkPatternId IS NULL OR p.WorkPatternId = @WorkPatternId)
    ) totals
    ORDER BY m.Month OPTION (MAXRECURSION 24);
END;
