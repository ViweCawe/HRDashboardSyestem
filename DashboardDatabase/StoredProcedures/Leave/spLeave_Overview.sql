CREATE PROCEDURE [hr].[spLeave_Overview]
    @FromDate date, @ToDate date, @Search nvarchar(200) = NULL,
    @DepartmentId int = NULL, @CostCentreId int = NULL, @EmploymentId bigint = NULL,
    @Offset int = 0, @PageSize int = 50
AS
BEGIN
    SET NOCOUNT ON;
    IF @FromDate IS NULL OR @ToDate IS NULL OR @FromDate > @ToDate OR @Offset < 0 OR @PageSize NOT BETWEEN 1 AND 100
        OR @DepartmentId < 0 OR @CostCentreId < 0 OR @EmploymentId <= 0
        THROW 50001, 'Choose a valid leave reporting period, filters and page.', 1;

    SELECT l.EmploymentId, e.EmployeeCode, e.DateEngaged,
        COALESCE(person.DisplayName, CONCAT(person.FirstName, ' ', person.LastName)) DisplayName,
        t.Code LeaveTypeCode, p.StartDate PeriodStart, p.EndDate PeriodEnd, l.Taken DaysTaken,
        assignment.DepartmentId, assignment.DepartmentName, assignment.CostCentreId, assignment.CostCentreName
    INTO #Facts
    FROM hr.LeaveBalance l
    JOIN hr.ImportBatch b ON b.ImportBatchId = l.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'LeaveBalances'
    JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = l.ReportingPeriodId
    JOIN hr.LeaveType t ON t.LeaveTypeId = l.LeaveTypeId AND t.UnitCode = 'Days'
    JOIN hr.Employment e ON e.EmploymentId = l.EmploymentId
    JOIN hr.Person person ON person.PersonId = e.PersonId
    OUTER APPLY hr.EmployeeAssignmentAt(l.EmploymentId, p.EndDate) assignment
    WHERE l.TakenBasis = 'Period' AND p.StartDate >= @FromDate AND p.EndDate <= @ToDate
        AND (@EmploymentId IS NULL OR l.EmploymentId = @EmploymentId);

    SELECT * INTO #Selected FROM #Facts f
    WHERE (@Search IS NULL OR CHARINDEX(@Search, f.EmployeeCode) > 0 OR CHARINDEX(@Search, f.DisplayName) > 0)
        AND (@DepartmentId IS NULL OR ISNULL(f.DepartmentId, 0) = @DepartmentId)
        AND (@CostCentreId IS NULL OR ISNULL(f.CostCentreId, 0) = @CostCentreId);

    SELECT COUNT(DISTINCT EmploymentId) Employees, COUNT(*) SourceRecords, SUM(DaysTaken) DaysTaken,
        MIN(PeriodStart) FirstPeriodStart, MAX(PeriodEnd) LastPeriodEnd FROM #Selected;

    SELECT DISTINCT EmploymentId, EmployeeCode, DisplayName, DateEngaged INTO #Page
    FROM #Selected
    ORDER BY EmployeeCode, DateEngaged, EmploymentId
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
    SELECT * FROM #Page ORDER BY EmployeeCode, DateEngaged, EmploymentId;

    SELECT f.EmploymentId, f.LeaveTypeCode, SUM(f.DaysTaken) DaysTaken, COUNT(*) SourcePeriods,
        MIN(f.PeriodStart) FirstPeriodStart, MAX(f.PeriodEnd) LastPeriodEnd
    FROM #Selected f JOIN #Page page ON page.EmploymentId = f.EmploymentId
    GROUP BY f.EmploymentId, f.LeaveTypeCode;

    -- Totals and column choices cover the full filtered population, not one page.
    SELECT 'LeaveType' Dimension, LeaveTypeCode Code, LeaveTypeCode Name, SUM(DaysTaken) DaysTaken
    FROM #Selected GROUP BY LeaveTypeCode
    UNION ALL
    SELECT 'Department', CONVERT(nvarchar(30), ISNULL(DepartmentId, 0)),
        COALESCE(DepartmentName, 'Not supplied'), SUM(DaysTaken)
    FROM #Selected GROUP BY DepartmentId, DepartmentName;

    SELECT DISTINCT options.Dimension, options.Id, options.Name
    FROM #Facts f
    CROSS APPLY (VALUES
        ('Department', ISNULL(f.DepartmentId, 0), COALESCE(f.DepartmentName, 'Not supplied')),
        ('CostCentre', ISNULL(f.CostCentreId, 0), COALESCE(f.CostCentreName, 'Not supplied'))) options(Dimension, Id, Name)
    ORDER BY options.Dimension, options.Name, options.Id;
END;
