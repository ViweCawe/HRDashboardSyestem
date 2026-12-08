using System.Security.Cryptography;
using System.Text;
using ClassLibrary.DataAccess;
using ClassLibrary.HoursAndLeave.Data;
using ClassLibrary.HoursAndLeave.Models;
using ClassLibrary.ImportAndStaging.Data;
using ClassLibrary.ImportAndStaging.Models;
using ClassLibrary.ImportAndStaging.Services;
using ClassLibrary.Reporting;
using Dapper;
using Microsoft.Data.SqlClient;

internal static class LeaveDatabaseChecks
{
    public static async Task RunAsync(ISqlConnectionFactory factory)
    {
        var tag = "LV" + Guid.NewGuid().ToString("N")[..8];
        var code = tag + "EMP";
        var oldCode = tag + "OLD";
        var otherCode = tag + "OTHER";
        var oldDepartment = tag + "D1";
        var newDepartment = tag + "D2";
        var oldCostCentre = tag + "C1";
        var newCostCentre = tag + "C2";
        var type = tag + "ANN";
        var employees = new EmployeeImportRepository(factory);
        var reader = new LeaveCsvReader();
        var imports = new LeaveImportRepository(factory);
        var leave = new LeaveRepository(factory);
        var reports = new DashboardRepository(factory);
        await using var sql = await factory.OpenAsync();
        const string employeeHeader = "Employee Code,First Name,Last Name,Date Engaged,Employee Status,ID Number,Termination Date";
        var assignmentHeader = employeeHeader + ",DEPARTMENT - Department,COST_CENTRE - Cost Centre";
        var employeeCsv = assignmentHeader + $"\n{code},Synthetic,Leave,2026/01/01,Active,LEAVE-{tag},2026/06/30,{oldDepartment} - Historical department,{oldCostCentre} - Historical cost centre" + $"\n{oldCode},Synthetic,Leave,2020/01/01,Terminated,LEAVE-{tag},2025/12/31,{oldDepartment} - Historical department,{oldCostCentre} - Historical cost centre"
            + $"\n{otherCode},Synthetic,Other,2026/01/01,Active,LEAVE-{tag}-OTHER,,{oldDepartment} - Historical department,{oldCostCentre} - Historical cost centre";
        var baseline = await employees.StageAsync("synthetic-leave-employees.csv", Hash(employeeCsv), new(2026, 7, 31), "leave-checks", new EmployeeCsvReader().Read(employeeCsv, new(2026, 7, 31)));
        await employees.PublishAsync(baseline.ImportBatchId);
        var employmentId = await sql.ExecuteScalarAsync<long>("SELECT EmploymentId FROM hr.Employment WHERE EmployeeCode=@code", new { code });
        var oldEmploymentId = await sql.ExecuteScalarAsync<long>("SELECT EmploymentId FROM hr.Employment WHERE EmployeeCode=@oldCode", new { oldCode });
        const string header = "EmployeeCode,Leave Definition Code,Entitlement,Balance Brought Forward,Accrued This Period,Taken,Balance Carried Forward";
        var options = new LeaveImportOptions(new(2026, 7, 1), new(2026, 7, 31));
        var csv = header + $"\nPeriod End Date,31/07/2026,,,,,\n{code},{type},15,10,1.25,2,9.25";
        Task<ImportBatch> Stage(string source, LeaveImportOptions? settings = null) => imports.StageAsync("synthetic-leave.csv", Hash(source), settings ?? options, "leave-checks", reader.Read(source, settings ?? options));
        var batch = await Stage(csv);
        Check(batch.Status == "Staged" && (await imports.GetRowsAsync(batch.ImportBatchId)).Single().ResolvedEmploymentId == employmentId, "Leave balance rows bind to the published employment engagement without identity documents");
        await imports.PublishAsync(batch.ImportBatchId);
        var balances = await leave.GetBalancesAsync(options.PeriodEnd, employmentId);
        Check(balances.Single() is { Taken: 2, BalanceCarriedForward: 9.25m, UnitCode: "Days", TakenBasis: "Period" }, "Leave snapshots retain source precision and the HR-confirmed Days/Period interpretation");
        Check((await leave.GetBalancesAsync(options.PeriodEnd, oldEmploymentId)).Count == 0, "A reappointed person's previous engagement does not inherit the new engagement's leave balance");
        var otherCsv = header + $"\n{otherCode},{tag}OTHER,15,10,0,3,7";
        var otherBatch = await Stage(otherCsv);
        await imports.PublishAsync(otherBatch.ImportBatchId);
        var same = await Stage(csv);
        await imports.PublishAsync(same.ImportBatchId);
        Check(same.ImportBatchId == batch.ImportBatchId && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.LeaveBalance WHERE SourceBatchId=@id", new { id = batch.ImportBatchId }) == 1, "Exact leave reimport and republication do not duplicate source balances");
        var replacement = await Stage(csv.Replace(",2,9.25", ",3,8.25"));
        await Rejected(() => imports.PublishAsync(replacement.ImportBatchId), 50001, "A different leave file cannot replace an existing or overlapping employee/type period");
        Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.LeaveBalance WHERE SourceBatchId=@id", new { id = replacement.ImportBatchId }) == 0, "Rejected leave publication inserts no partial balances");
        var unknown = await Stage(header + $"\n{tag}MISSING,{type},15,0,0,0,0");
        Check(unknown.Status == "Review" && (await imports.GetIssuesAsync(unknown.ImportBatchId)).Any(issue => issue.RuleCode == "LeaveUnknownEmployee"), "Unknown employee codes remain staged with review issues instead of creating people");
        var august = options with
        {
            PeriodStart = new(2026, 8, 1),
            PeriodEnd = new(2026, 8, 31)
        };
        var multi = await Stage(header + $"\n{code},{type},15,9.25,1.25,1,9.5\n{code},{tag}SICK,30,20,0,0,20", august);
        Check(multi.Status == "Staged", "Different leave types for one engagement are not mistaken for duplicate employee rows");
        await imports.PublishAsync(multi.ImportBatchId);
        Check((await leave.GetBalancesAsync(august.PeriodEnd, employmentId, history: true)).Count == 3, "Leave history preserves earlier and later monthly snapshots");

        var september = new LeaveImportOptions(new(2026, 9, 1), new(2026, 9, 30));
        var commaCsv = header.Replace(',', ';') + $"\n{code};{type};15;9,5;1,25;0,5;10,25";
        var commaBatch = await imports.StageAsync("synthetic-comma-leave.csv", Hash(commaCsv), september,
            "leave-checks", reader.Read(commaCsv, september, ";"));
        await imports.PublishAsync(commaBatch.ImportBatchId);
        Check((await leave.GetBalancesAsync(september.PeriodEnd, employmentId)).Single(row => row.LeaveTypeCode == type)
            is { Taken: 0.5m, AccruedThisPeriod: 1.25m, BalanceCarriedForward: 10.25m },
            "Decimal-comma source days publish with exact decimal values through the existing SQL contract");

        var movedCsv = assignmentHeader + $"\n{code},Synthetic,Leave,2026/01/01,Active,LEAVE-{tag},,{newDepartment} - Current department,{newCostCentre} - Current cost centre";
        var movedBatch = await employees.StageAsync("synthetic-moved-employee.csv", Hash(movedCsv), new(2026, 9, 30),
            "leave-checks", new EmployeeCsvReader().Read(movedCsv, new(2026, 9, 30)));
        await employees.PublishAsync(movedBatch.ImportBatchId);
        var oldDepartmentId = await sql.ExecuteScalarAsync<int>("SELECT DepartmentId FROM hr.Department WHERE Code=@oldDepartment", new { oldDepartment });
        var newDepartmentId = await sql.ExecuteScalarAsync<int>("SELECT DepartmentId FROM hr.Department WHERE Code=@newDepartment", new { newDepartment });
        var oldCostCentreId = await sql.ExecuteScalarAsync<int>("SELECT CostCentreId FROM hr.CostCentre WHERE Code=@oldCostCentre", new { oldCostCentre });
        var visual = new VisualReportRepository(factory);
        var departmentReport = await visual.GetAsync(new(options.PeriodStart, september.PeriodEnd, oldDepartmentId, oldCostCentreId, type));
        Check(departmentReport.Summary.LeaveDaysTaken == 3 && departmentReport.Summary.HoursRecords == 0
            && departmentReport.Summary.NormalHours is null,
            "Department visual reports use published historical assignments and do not invent missing hours");
        Check(departmentReport.Months.Single(row => row.Month == options.PeriodStart).LeaveDaysTaken == 2
            && departmentReport.Months.Single(row => row.Month == new DateTime(2026, 8, 1)).LeaveDaysTaken == 1
            && departmentReport.Months.Single(row => row.Month == september.PeriodStart).LeaveDaysTaken is null,
            "Department trend preserves actual monthly leave quantities and gaps after an employee transfer");
        Check((await visual.GetAsync(new(september.PeriodStart, september.PeriodEnd, newDepartmentId, LeaveTypeCode: type)))
            .Summary.LeaveDaysTaken == 0.5m, "Visual report filters retain decimal-comma leave precision in the new department");
        var overview = await leave.GetOverviewAsync(new(options.PeriodStart, options.PeriodEnd, Search: tag, PageSize: 1));
        Check(overview.Employees.Count == 1 && overview.Summary.Employees == 2 && overview.Summary.DaysTaken == 5,
            "Leave overview pages employee engagements while retaining full-population days-taken totals");
        var nextPage = await leave.GetOverviewAsync(new(options.PeriodStart, options.PeriodEnd, Search: tag, Offset: 1, PageSize: 1));
        Check(nextPage.Employees.Count == 1 && nextPage.Employees[0].EmploymentId != overview.Employees[0].EmploymentId
            && nextPage.Columns.Select(column => column.Code).SequenceEqual(overview.Columns.Select(column => column.Code)),
            "Leave matrix columns remain stable across employee pages");
        var historic = await leave.GetOverviewAsync(new(options.PeriodStart, options.PeriodEnd, Search: code,
            DepartmentId: oldDepartmentId, CostCentreId: oldCostCentreId));
        Check(historic.Summary.DaysTaken == 2,
            "Historical leave remains under its source-period employee classification after a later transfer");
        var futureClassification = await leave.GetOverviewAsync(new(options.PeriodStart, options.PeriodEnd, Search: code, DepartmentId: newDepartmentId));
        Check(futureClassification.Summary.SourceRecords == 0,
            "A later department cannot relabel earlier imported leave");
        var currentClassification = await leave.GetOverviewAsync(new(september.PeriodStart, september.PeriodEnd, Search: code, DepartmentId: newDepartmentId));
        Check(currentClassification.Summary.DaysTaken == 0.5m,
            "Department filters use the later classification for the corresponding later source period");
        var partial = await leave.GetOverviewAsync(new(new(2026, 7, 15), options.PeriodEnd, Search: tag));
        Check(partial.Summary.SourceRecords == 0 && partial.Summary.DaysTaken is null,
            "Leave overview does not prorate a monthly source report into a partial period");
        var unmappedCsv = header + $",\n{code},{type},15,10,0,0,10,0";
        var october = new LeaveImportOptions(new(2026, 10, 1), new(2026, 10, 31));
        var unmappedBatch = await Stage(unmappedCsv, october);
        Check(unmappedBatch.Status == "Review" && (await imports.GetIssuesAsync(unmappedBatch.ImportBatchId))
            .Any(issue => issue.RuleCode == "UnmappedLeaveColumn"),
            "Values under unnamed export columns remain staged with review issues");
        await Rejected(() => imports.PublishAsync(unmappedBatch.ImportBatchId), 50001,
            "Unmapped source values cannot be silently discarded during leave publication");
        var report = await reports.GetAsync(options.PeriodStart, options.PeriodEnd, type);
        Check(report.Summary.LeaveDaysTaken == 2 && report.Months.Single().SageLeaveDaysTaken == 2,
            "Dashboard leave totals come exclusively from published Sage period reports");
        Check(report.Months.Single().EmployeesWithLeave == 1,
            "Monthly reported-leave headcount uses Sage Taken without inferring daily absence");
        await imports.SetDeletedAsync(batch.ImportBatchId, true, "leave-checks");
        Check((await leave.GetOverviewAsync(new(options.PeriodStart, options.PeriodEnd, Search: code))).Summary.SourceRecords == 0,
            "Audited leave import removal also excludes the employee-by-type overview");
        Check((await leave.GetBalancesAsync(options.PeriodEnd, employmentId)).Count == 0 && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.LeaveBalance WHERE SourceBatchId=@id", new { id = batch.ImportBatchId }) == 1, "Deleted leave imports disappear from reporting while retaining source balances for audit");
        await Rejected(() => imports.PublishAsync(replacement.ImportBatchId), 50001, "Deleted leave imports keep their reserved period keys and cannot be replaced by a new file");
        await imports.SetDeletedAsync(batch.ImportBatchId, false, "leave-checks");
        Check((await leave.GetBalancesAsync(options.PeriodEnd, employmentId)).Single().Taken == 2, "Restoring a leave import restores its reporting evidence without duplication");
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static void Check(bool passed, string message)
    {
        if (!passed)
        {
            throw new InvalidOperationException(message);
        }

        Console.WriteLine("PASS " + message);
    }

    private static async Task Rejected(Func<Task> action, int number, string message)
    {
        try
        {
            await action();
        }
        catch (SqlException exception) when (exception.Number == number)
        {
            Console.WriteLine("PASS " + message);
            return;
        }

        throw new InvalidOperationException(message);
    }
}
