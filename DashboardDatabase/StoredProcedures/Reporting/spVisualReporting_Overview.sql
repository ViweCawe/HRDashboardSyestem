CREATE PROCEDURE [hr].[spVisualReporting_Overview]
    @FromDate date, @ToDate date, @DepartmentId int = NULL, @CostCentreId int = NULL,
    @LeaveTypeCode nvarchar(30) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF @FromDate IS NULL OR @ToDate IS NULL OR @FromDate > @ToDate OR DATEDIFF(month, @FromDate, @ToDate) > 23
        OR @DepartmentId < 0 OR @CostCentreId < 0
        THROW 50001, 'Choose a valid visual reporting range of up to 24 months and report filters.', 1;

    -- Separate units and source categories; do not infer daily absence or payroll multipliers.
    SELECT ISNULL(f.DepartmentId, 0) DepartmentId, COALESCE(f.DepartmentName, 'Not supplied') DepartmentName,
        ISNULL(f.CostCentreId, 0) CostCentreId, COALESCE(f.CostCentreName, 'Not supplied') CostCentreName,
        f.LeaveTypeCode, f.DaysTaken LeaveDaysTaken,
        CONVERT(decimal(28,8), NULL) NormalHours, CONVERT(decimal(28,8), NULL) OvertimeHours,
        CASE WHEN f.PeriodStart = DATEFROMPARTS(YEAR(f.PeriodEnd), MONTH(f.PeriodEnd), 1)
            AND f.PeriodEnd = EOMONTH(f.PeriodEnd) THEN f.PeriodStart END ReportMonth,
        1 LeaveRecords, 0 HoursRecords
    INTO #Facts FROM hr.LeaveReportFacts(@FromDate, @ToDate) f
    UNION ALL
    SELECT ISNULL(f.DepartmentId, 0), COALESCE(f.DepartmentName, 'Not supplied'),
        ISNULL(f.CostCentreId, 0), COALESCE(f.CostCentreName, 'Not supplied'), NULL, NULL,
        CASE WHEN f.CategoryCode IN ('CLOCK_NORMAL','SAL_NORMAL') THEN f.MinutesQuantity / 60.0 END,
        CASE WHEN f.CategoryCode IN ('CLOCK_OT15','SAL_OT1') THEN f.MinutesQuantity / 60.0 END,
        CASE WHEN f.WorkDate IS NOT NULL THEN DATEFROMPARTS(YEAR(f.WorkDate), MONTH(f.WorkDate), 1)
            WHEN DATEDIFF(month, f.PeriodStart, f.PeriodEnd) = 0
                THEN DATEFROMPARTS(YEAR(f.PeriodEnd), MONTH(f.PeriodEnd), 1) END,
        0, 1
    FROM hr.HoursReportFacts(@FromDate, @ToDate) f;

    SELECT * INTO #Selected FROM #Facts f
    WHERE (@DepartmentId IS NULL OR f.DepartmentId = @DepartmentId)
        AND (@CostCentreId IS NULL OR f.CostCentreId = @CostCentreId)
        AND (f.LeaveRecords = 0 OR @LeaveTypeCode IS NULL OR f.LeaveTypeCode = @LeaveTypeCode);

    SELECT SUM(LeaveDaysTaken) LeaveDaysTaken, SUM(NormalHours) NormalHours, SUM(OvertimeHours) OvertimeHours,
        COUNT(DISTINCT DepartmentId) Departments,
        COALESCE(SUM(LeaveRecords), 0) LeaveRecords, COALESCE(SUM(HoursRecords), 0) HoursRecords
    FROM #Selected;

    SELECT DepartmentId, DepartmentName, SUM(LeaveDaysTaken) LeaveDaysTaken,
        SUM(NormalHours) NormalHours, SUM(OvertimeHours) OvertimeHours
    FROM #Selected GROUP BY DepartmentId, DepartmentName ORDER BY DepartmentName, DepartmentId;

    ;WITH Months AS
    (
        SELECT DATEFROMPARTS(YEAR(@FromDate), MONTH(@FromDate), 1) Month
        UNION ALL SELECT DATEADD(month, 1, Month) FROM Months
        WHERE Month < DATEFROMPARTS(YEAR(@ToDate), MONTH(@ToDate), 1)
    ), Departments AS
    (
        SELECT DISTINCT DepartmentId, DepartmentName FROM #Selected
    )
    SELECT m.Month, d.DepartmentId, d.DepartmentName, SUM(f.LeaveDaysTaken) LeaveDaysTaken,
        SUM(f.NormalHours) NormalHours, SUM(f.OvertimeHours) OvertimeHours
    FROM Months m CROSS JOIN Departments d
    LEFT JOIN #Selected f ON f.DepartmentId = d.DepartmentId AND f.ReportMonth = m.Month
    GROUP BY m.Month, d.DepartmentId, d.DepartmentName
    ORDER BY d.DepartmentName, d.DepartmentId, m.Month OPTION (MAXRECURSION 24);

    SELECT DISTINCT options.Dimension, options.Id, options.Name
    FROM #Facts f
    CROSS APPLY (VALUES ('Department', f.DepartmentId, f.DepartmentName),
        ('CostCentre', f.CostCentreId, f.CostCentreName)) options(Dimension, Id, Name)
    ORDER BY options.Dimension, options.Name, options.Id;
    SELECT DISTINCT LeaveTypeCode FROM #Facts WHERE LeaveTypeCode IS NOT NULL ORDER BY LeaveTypeCode;
END;
