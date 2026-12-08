CREATE PROCEDURE [hr].[spHours_Overview]
    @FromDate date, @ToDate date, @Search nvarchar(200) = NULL,
    @DepartmentId int = NULL, @CostCentreId int = NULL, @CategoryId int = NULL,
    @Layout nvarchar(20) = NULL, @Offset int = 0, @PageSize int = 50
AS
BEGIN
    SET NOCOUNT ON;
    IF @FromDate IS NULL OR @ToDate IS NULL OR @FromDate > @ToDate OR @Offset < 0 OR @PageSize NOT BETWEEN 1 AND 100
        OR @DepartmentId < 0 OR @CostCentreId < 0 OR @CategoryId <= 0
        OR (@Layout IS NOT NULL AND @Layout NOT IN ('Clocking','Salaried','SalariedShift','Contract'))
        THROW 50001, 'Choose a valid hours reporting period, filters and page.', 1;

    SELECT * INTO #Facts FROM hr.HoursReportFacts(@FromDate, @ToDate);

    SELECT * INTO #Selected FROM #Facts f
    WHERE (@Search IS NULL OR CHARINDEX(@Search, f.EmployeeCode) > 0 OR CHARINDEX(@Search, f.DisplayName) > 0)
        AND (@DepartmentId IS NULL OR ISNULL(f.DepartmentId, 0) = @DepartmentId)
        AND (@CostCentreId IS NULL OR ISNULL(f.CostCentreId, 0) = @CostCentreId)
        AND (@CategoryId IS NULL OR f.HoursCategoryId = @CategoryId)
        AND (@Layout IS NULL OR f.HoursLayout = @Layout);

    SELECT COUNT(DISTINCT PersonId) Employees, COUNT(*) Records,
        SUM(CASE WHEN CategoryCode IN ('CLOCK_NORMAL','SAL_NORMAL') THEN MinutesQuantity / 60.0 END) NormalHours,
        SUM(CASE WHEN CategoryCode IN ('CLOCK_OT15','SAL_OT1') THEN MinutesQuantity / 60.0 END) OvertimeHours
    FROM #Selected;

    SELECT f.PersonId, MAX(f.DisplayName) DisplayName, codes.EmployeeCodes,
        COUNT(DISTINCT f.EmploymentId) Engagements, COUNT(*) Records,
        SUM(CASE WHEN f.CategoryCode IN ('CLOCK_NORMAL','SAL_NORMAL') THEN f.MinutesQuantity / 60.0 END) NormalHours,
        SUM(CASE WHEN f.CategoryCode IN ('CLOCK_OT15','SAL_OT1') THEN f.MinutesQuantity / 60.0 END) OvertimeHours,
        MIN(f.PeriodStart) FirstPeriodStart, MAX(f.PeriodEnd) LastPeriodEnd
    FROM #Selected f
    CROSS APPLY
    (
        SELECT STRING_AGG(CONVERT(nvarchar(max), code.EmployeeCode), ', ') WITHIN GROUP (ORDER BY code.EmployeeCode) EmployeeCodes
        FROM (SELECT DISTINCT EmployeeCode FROM #Selected WHERE PersonId = f.PersonId) code
    ) codes
    GROUP BY f.PersonId, codes.EmployeeCodes
    ORDER BY MAX(f.DisplayName), f.PersonId
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;

    SELECT DISTINCT options.Dimension, options.Id, options.Name
    FROM #Facts f
    CROSS APPLY (VALUES
        ('Department', ISNULL(f.DepartmentId, 0), COALESCE(f.DepartmentName, 'Not supplied')),
        ('CostCentre', ISNULL(f.CostCentreId, 0), COALESCE(f.CostCentreName, 'Not supplied')),
        ('HoursCategory', f.HoursCategoryId, f.CategoryName)) options(Dimension, Id, Name)
    ORDER BY options.Dimension, options.Name, options.Id;
END;
