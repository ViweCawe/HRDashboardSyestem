CREATE PROCEDURE [hr].[spDashboard_Overview]
    @FromDate date, @AsOfDate date, @LeaveTypeCode nvarchar(30) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF @FromDate IS NULL OR @AsOfDate IS NULL OR @FromDate > @AsOfDate OR DATEDIFF(month, @FromDate, @AsOfDate) > 23
        THROW 50001, 'Choose a reporting range of up to 24 calendar months.', 1;
    SELECT * INTO #People FROM hr.EmployeeWorkforceAt(@AsOfDate) WHERE DateEngaged <= SnapshotDate;
    DECLARE @Snapshot date = (SELECT MAX(SnapshotDate) FROM #People);
    SELECT r.*, e.PersonId, t.Code LeaveTypeCode,
        CONVERT(date, r.CreatedOn AT TIME ZONE 'UTC' AT TIME ZONE 'South Africa Standard Time') CapturedDate INTO #Requests
    FROM hr.LeaveRequest r JOIN hr.Employment e ON e.EmploymentId = r.EmploymentId
    JOIN hr.LeaveType t ON t.LeaveTypeId = r.LeaveTypeId
    WHERE @LeaveTypeCode IS NULL OR t.Code = @LeaveTypeCode;

    -- Requests and Sage balance reports remain separate sources; never add them together.
    SELECT @Snapshot SnapshotDate,
        CASE WHEN @Snapshot IS NOT NULL THEN (SELECT COUNT(DISTINCT PersonId) FROM #People) END TotalEmployees,
        CASE WHEN @Snapshot IS NOT NULL THEN (SELECT COUNT(DISTINCT PersonId) FROM #People WHERE IsActive = 1) END ActiveEmployees,
        CASE WHEN @Snapshot IS NOT NULL THEN (SELECT COUNT(DISTINCT p.PersonId) FROM #People p
            WHERE p.IsActive = 1 AND EXISTS (SELECT 1 FROM #Requests r JOIN hr.LeaveRequestDay d ON d.LeaveRequestId = r.LeaveRequestId
                WHERE r.EmploymentId = p.EmploymentId AND r.Status = 'Approved' AND d.LeaveDate = @AsOfDate)) END OnLeave,
        (SELECT COUNT(*) FROM #Requests WHERE Status = 'Pending') PendingRequests,
        (SELECT SUM(l.Taken) FROM hr.LeaveBalance l
            JOIN hr.LeaveType t ON t.LeaveTypeId = l.LeaveTypeId AND t.UnitCode = 'Days'
            JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = l.ReportingPeriodId
            JOIN hr.ImportBatch b ON b.ImportBatchId = l.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'LeaveBalances'
            WHERE l.TakenBasis = 'Period' AND p.StartDate >= @FromDate AND p.EndDate <= @AsOfDate
                AND (@LeaveTypeCode IS NULL OR t.Code = @LeaveTypeCode)) LeaveDaysTaken,
        latest.PeriodEnd LeaveSnapshotDate, utilization.AverageUtilization
    FROM (SELECT 1 OneRow) anchor
    OUTER APPLY
    (
        SELECT TOP (1) p.StartDate PeriodStart, p.EndDate PeriodEnd FROM hr.LeaveBalance l
        JOIN hr.LeaveType t ON t.LeaveTypeId = l.LeaveTypeId AND t.UnitCode = 'Days'
        JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = l.ReportingPeriodId
        JOIN hr.ImportBatch b ON b.ImportBatchId = l.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'LeaveBalances'
        WHERE l.TakenBasis = 'Period' AND p.StartDate >= @FromDate AND p.EndDate <= @AsOfDate
            AND (@LeaveTypeCode IS NULL OR t.Code = @LeaveTypeCode)
        ORDER BY p.EndDate DESC, p.StartDate DESC
    ) latest
    OUTER APPLY
    (
        SELECT AVG(CONVERT(decimal(28,4), 100.0 * employee.Taken / NULLIF(employee.Available, 0))) AverageUtilization
        FROM
        (
            SELECT e.PersonId, SUM(l.Taken) Taken, SUM(l.BalanceBroughtForward + l.AccruedThisPeriod) Available
            FROM hr.LeaveBalance l JOIN hr.Employment e ON e.EmploymentId = l.EmploymentId
            JOIN hr.LeaveType t ON t.LeaveTypeId = l.LeaveTypeId AND t.UnitCode = 'Days'
            JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = l.ReportingPeriodId AND p.StartDate = latest.PeriodStart AND p.EndDate = latest.PeriodEnd
            JOIN hr.ImportBatch b ON b.ImportBatchId = l.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'LeaveBalances'
            WHERE l.TakenBasis = 'Period' AND (@LeaveTypeCode IS NULL OR t.Code = @LeaveTypeCode)
            GROUP BY e.PersonId HAVING SUM(l.BalanceBroughtForward + l.AccruedThisPeriod) > 0
        ) employee
    ) utilization;

    ;WITH Months AS
    (
        SELECT DATEFROMPARTS(YEAR(@FromDate), MONTH(@FromDate), 1) Month
        UNION ALL SELECT DATEADD(month, 1, Month) FROM Months WHERE DATEADD(month, 1, Month) <= @AsOfDate
    )
    SELECT m.Month, staff.ActiveEmployees,
        (SELECT COUNT(*) FROM #Requests r WHERE r.CapturedDate >= m.Month AND r.CapturedDate < DATEADD(month, 1, m.Month) AND r.CapturedDate >= @FromDate
            AND r.CapturedDate <= @AsOfDate) LeaveRequests,
        COALESCE(leaveDays.Days, 0) LeaveDaysTaken, COALESCE(leaveDays.People, 0) EmployeesAbsent,
        sage.Days SageLeaveDaysTaken, hours.WorkingHours, hours.OvertimeHours
    FROM Months m
    OUTER APPLY (SELECT COUNT(DISTINCT CASE WHEN p.IsActive = 1 THEN p.PersonId END) ActiveEmployees
        FROM hr.EmployeeWorkforceAt(CASE WHEN EOMONTH(m.Month) < @AsOfDate THEN EOMONTH(m.Month) ELSE @AsOfDate END) p
        WHERE p.DateEngaged <= p.SnapshotDate HAVING COUNT(*) > 0) staff
    OUTER APPLY (SELECT SUM(d.Days) Days, COUNT(DISTINCT r.PersonId) People
        FROM #Requests r JOIN hr.LeaveRequestDay d ON d.LeaveRequestId = r.LeaveRequestId
        WHERE r.Status = 'Approved' AND d.LeaveDate >= m.Month AND d.LeaveDate < DATEADD(month, 1, m.Month)
            AND d.LeaveDate BETWEEN @FromDate AND @AsOfDate) leaveDays
    OUTER APPLY (SELECT SUM(l.Taken) Days FROM hr.LeaveBalance l
        JOIN hr.LeaveType t ON t.LeaveTypeId = l.LeaveTypeId AND t.UnitCode = 'Days'
        JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = l.ReportingPeriodId
        JOIN hr.ImportBatch b ON b.ImportBatchId = l.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'LeaveBalances'
        WHERE l.TakenBasis = 'Period' AND p.StartDate = m.Month AND p.EndDate = EOMONTH(m.Month)
            AND p.StartDate >= @FromDate AND p.EndDate <= @AsOfDate
            AND (@LeaveTypeCode IS NULL OR t.Code = @LeaveTypeCode)) sage
    OUTER APPLY (SELECT
        SUM(CASE WHEN c.Code IN ('CLOCK_NORMAL','SAL_NORMAL') THEN h.MinutesQuantity / 60.0 END) WorkingHours,
        SUM(CASE WHEN c.Code IN ('CLOCK_OT15','SAL_OT1') THEN h.MinutesQuantity / 60.0 END) OvertimeHours
        FROM hr.HoursEntry h JOIN hr.HoursCategory c ON c.HoursCategoryId = h.HoursCategoryId
        JOIN hr.ImportBatch b ON b.ImportBatchId = h.SourceBatchId AND b.Status = 'Published' AND b.SourceType = 'Hours'
        JOIN hr.ReportingPeriod p ON p.ReportingPeriodId = h.ReportingPeriodId
        WHERE (h.WorkDate >= m.Month AND h.WorkDate < DATEADD(month, 1, m.Month) AND h.WorkDate BETWEEN @FromDate AND @AsOfDate)
            OR (h.WorkDate IS NULL AND p.StartDate >= m.Month AND p.EndDate < DATEADD(month, 1, m.Month)
                AND p.StartDate >= @FromDate AND p.EndDate <= @AsOfDate)) hours
    ORDER BY m.Month OPTION (MAXRECURSION 24);
END;
