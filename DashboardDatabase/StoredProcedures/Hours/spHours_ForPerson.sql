CREATE PROCEDURE [hr].[spHours_ForPerson]
    @PersonId bigint, @FromDate date, @ToDate date, @Search nvarchar(200) = NULL,
    @DepartmentId int = NULL, @CostCentreId int = NULL, @CategoryId int = NULL,
    @Layout nvarchar(20) = NULL, @Offset int = 0, @PageSize int = 50
AS
BEGIN
    SET NOCOUNT ON;
    IF @PersonId IS NULL OR @PersonId <= 0 OR @FromDate IS NULL OR @ToDate IS NULL OR @FromDate > @ToDate
        OR @Offset < 0 OR @PageSize NOT BETWEEN 1 AND 100 OR @DepartmentId < 0 OR @CostCentreId < 0 OR @CategoryId <= 0
        OR (@Layout IS NOT NULL AND @Layout NOT IN ('Clocking','Salaried','SalariedShift','Contract'))
        THROW 50001, 'Choose a valid employee, hours period, filters and page.', 1;

    SELECT * INTO #Selected FROM hr.HoursReportFacts(@FromDate, @ToDate) f
    WHERE f.PersonId = @PersonId
        AND (@Search IS NULL OR CHARINDEX(@Search, f.EmployeeCode) > 0 OR CHARINDEX(@Search, f.DisplayName) > 0)
        AND (@DepartmentId IS NULL OR ISNULL(f.DepartmentId, 0) = @DepartmentId)
        AND (@CostCentreId IS NULL OR ISNULL(f.CostCentreId, 0) = @CostCentreId)
        AND (@CategoryId IS NULL OR f.HoursCategoryId = @CategoryId)
        AND (@Layout IS NULL OR f.HoursLayout = @Layout);

    SELECT COUNT(*) FROM #Selected;
    SELECT * FROM #Selected
    ORDER BY PeriodEnd DESC, EmployeeCode, EmploymentId, WorkDate DESC, CategoryName, HoursEntryId
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END;
