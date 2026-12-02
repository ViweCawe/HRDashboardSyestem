CREATE PROCEDURE [hr].[spEmployee_Workforce]
    @AsOfDate date, @CompareDate date, @Search nvarchar(200) = NULL,
    @CompanyId int = NULL, @StatusId int = NULL, @CompanyRuleId int = NULL,
    @CostCentreId int = NULL, @DepartmentId int = NULL, @RemunerationDefinitionId int = NULL, @WorkPatternId int = NULL,
    @Offset int = 0, @PageSize int = 50
AS
BEGIN
    SET NOCOUNT ON;
    IF @Offset < 0 OR @PageSize < 1 OR @PageSize > 100 THROW 50001, 'Invalid paging parameters.', 1;
    SELECT CONVERT(bit, 0) IsComparison, p.* INTO #Population FROM hr.EmployeeWorkforceAt(@AsOfDate) p
    UNION ALL SELECT CONVERT(bit, 1), p.* FROM hr.EmployeeWorkforceAt(@CompareDate) p;
    SELECT * INTO #Selected FROM #Population p
    WHERE p.DateEngaged <= p.SnapshotDate AND (@CompanyId IS NULL OR p.CompanyId = @CompanyId)
        AND (@StatusId IS NULL OR p.StatusId = @StatusId)
        AND (@CompanyRuleId IS NULL OR p.CompanyRuleId = @CompanyRuleId)
        AND (@CostCentreId IS NULL OR p.CostCentreId = @CostCentreId)
        AND (@DepartmentId IS NULL OR p.DepartmentId = @DepartmentId)
        AND (@RemunerationDefinitionId IS NULL OR p.RemunerationDefinitionId = @RemunerationDefinitionId)
        AND (@WorkPatternId IS NULL OR p.WorkPatternId = @WorkPatternId)
        AND (@Search IS NULL OR CHARINDEX(@Search, p.EmployeeCode) > 0 OR CHARINDEX(@Search, p.DisplayName) > 0);

    SELECT * FROM #Selected WHERE IsComparison = 0
    ORDER BY EmployeeCode, DateEngaged, EmploymentId OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT periods.IsComparison, periods.RequestedDate, coverage.FirstSnapshotDate, coverage.LastSnapshotDate, coverage.Companies,
        CASE WHEN coverage.LastSnapshotDate IS NOT NULL THEN counts.People END People,
        CASE WHEN coverage.LastSnapshotDate IS NOT NULL THEN counts.ActivePeople END ActivePeople,
        CASE WHEN coverage.LastSnapshotDate IS NOT NULL THEN counts.Engagements END Engagements
    FROM (VALUES (CONVERT(bit,0), @AsOfDate), (CONVERT(bit,1), @CompareDate)) periods(IsComparison, RequestedDate)
    OUTER APPLY (SELECT MIN(SnapshotDate) FirstSnapshotDate, MAX(SnapshotDate) LastSnapshotDate, COUNT(DISTINCT CompanyId) Companies
        FROM #Population WHERE IsComparison = periods.IsComparison AND (@CompanyId IS NULL OR CompanyId = @CompanyId)) coverage
    OUTER APPLY (SELECT COUNT(DISTINCT PersonId) People, COUNT(DISTINCT CASE WHEN IsActive = 1 THEN PersonId END) ActivePeople,
        COUNT(*) Engagements FROM #Selected WHERE IsComparison = periods.IsComparison) counts;

    SELECT p.IsComparison, groups.Dimension, groups.ValueId, COALESCE(groups.Name, 'Not supplied') Name,
        COUNT(DISTINCT p.PersonId) People
    FROM #Selected p
    CROSS APPLY (VALUES ('CompanyRule', p.CompanyRuleId, p.CompanyRuleName),
        ('Department', p.DepartmentId, p.DepartmentName), ('CostCentre', p.CostCentreId, p.CostCentreName),
        ('Remuneration', p.RemunerationDefinitionId, p.RemunerationDefinitionName), ('WorkPattern', p.WorkPatternId, p.WorkPatternName), ('Status', p.StatusId, p.StatusName)) groups(Dimension, ValueId, Name)
    GROUP BY p.IsComparison, groups.Dimension, groups.ValueId, groups.Name
    ORDER BY groups.Dimension, Name, p.IsComparison;

    -- Options come from both unfiltered source populations, not just this page.
    SELECT DISTINCT options.Dimension, options.Id, options.Name
    FROM #Population p
    CROSS APPLY (VALUES ('Company', p.CompanyId, p.CompanyName), ('Status', p.StatusId, p.StatusName),
        ('CompanyRule', p.CompanyRuleId, p.CompanyRuleName), ('Department', p.DepartmentId, p.DepartmentName),
        ('CostCentre', p.CostCentreId, p.CostCentreName), ('Remuneration', p.RemunerationDefinitionId, p.RemunerationDefinitionName), ('WorkPattern', p.WorkPatternId, p.WorkPatternName)) options(Dimension, Id, Name)
    WHERE options.Id IS NOT NULL ORDER BY options.Dimension, options.Name, options.Id;
END;
