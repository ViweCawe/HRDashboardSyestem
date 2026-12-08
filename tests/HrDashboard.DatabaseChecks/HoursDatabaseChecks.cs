using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using ClassLibrary.DataAccess;
using ClassLibrary.HoursAndLeave.Data;
using ClassLibrary.ImportAndStaging.Data;
using ClassLibrary.ImportAndStaging.Models;
using ClassLibrary.ImportAndStaging.Services;
using Dapper;
using Microsoft.Data.SqlClient;

internal static class HoursDatabaseChecks
{
    public static async Task RunAsync(ISqlConnectionFactory factory)
    {
        var employees = new EmployeeImportRepository(factory);
        var employeeReader = new EmployeeCsvReader();
        var imports = new HoursImportRepository(factory);
        var reader = new HoursCsvReader();
        var hours = new HoursRepository(factory);
        await using var sql = await factory.OpenAsync();
        await CheckPrecisionMigrationAsync(sql);
        var tag = "H" + Guid.NewGuid().ToString("N")[..8];
        string Code(string suffix) => tag + suffix;
        const string employeeHeader = "Employee Code,First Name,Last Name,Date Engaged,Employee Status,ID Number,Termination Date";
        string Employee(string code, string person, string engaged, string status = "Active", string end = "")
            => $"{Code(code)},Synthetic,Hours,{engaged},{status},HOURS-{tag}-{person},{end}";
        var baseline = employeeHeader + "\n"
            + Employee("OLD", "P1", "2020/01/01", "Terminated", "2025/12/31") + "\n"
            + Employee("NEW", "P1", "2026/02/01", end: "2026/06/30") + "\n"
            + Employee("REC", "P2", "2020/01/01", "Terminated", "2026/07/15") + "\n"
            + Employee("REC", "P3", "2026/07/16") + "\n"
            + Employee("SINGLE", "P4", "2020/01/01");
        async Task PublishEmployees(string csv)
        {
            var batch = await employees.StageAsync("synthetic-hours-employees.csv", Hash(csv), new DateTime(2026, 8, 31),
                "database-checks", employeeReader.Read(csv, new DateTime(2026, 8, 31)));
            await employees.PublishAsync(batch.ImportBatchId);
        }

        await PublishEmployees(baseline);
        Task<long> Employment(string suffix, string engaged) => sql.ExecuteScalarAsync<long>(
            "SELECT EmploymentId FROM hr.Employment WHERE EmployeeCode=@code AND DateEngaged=@engaged",
            new { code = Code(suffix), engaged = DateTime.Parse(engaged, System.Globalization.CultureInfo.InvariantCulture) });
        var newId = await Employment("NEW", "2026-02-01");
        var oldId = await Employment("OLD", "2020-01-01");
        var recycledNewId = await Employment("REC", "2026-07-16");
        var recycledOldId = await Employment("REC", "2020-01-01");
        var singleId = await Employment("SINGLE", "2020-01-01");
        const string header = "Employee Code,Normal Hours,Over Time_15,Sunday_15,Sunday_2";
        var july = new HoursImportOptions(new(2026, 7, 1), new(2026, 7, 31), "Clocking", "HoursMinutes");
        Task<ImportBatch> Stage(string csv, HoursImportOptions? options = null) => imports.StageAsync(
            "synthetic-hours.csv", Hash(csv), options ?? july, "hours-checks", reader.Read(csv, options ?? july));
        Task<int> FactCount(long batchId) => sql.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM hr.HoursEntry WHERE SourceBatchId=@batchId", new { batchId });
        var csv = header + "\n" + Code("NEW") + ",138.02,0.38,15.07,0";
        var first = await Stage(csv);
        Check(first.Status == "Staged" && (await imports.GetRowsAsync(first.ImportBatchId)).Single().ResolvedEmploymentId == newId,
            "Hours link the current engagement without requiring identity documents or inferring termination from a planned end");
        await imports.PublishAsync(first.ImportBatchId);
        var records = await hours.GetForEmploymentAsync(newId);
        Check(records.Count == 4 && records.Single(row => row.CategoryName == "Normal Hours") is
        { SourceQuantity: 138.02m, MinutesQuantity: 8282m }, "H.MM source quantities and exact minutes are retained on the linked employee");
        Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.HoursEntry h JOIN hr.HoursImportRow r ON r.StagingRowId=h.SourceStagingRowId WHERE h.SourceBatchId=@id AND r.ImportBatchId=h.SourceBatchId", new { id = first.ImportBatchId }) == 4,
            "Every imported hours quantity retains its original staging-row and batch lineage");
        Check((await hours.GetForEmploymentAsync(oldId)).Count == 0,
            "A reappointed person's earlier engagement does not inherit their new employee code's hours");
        var organization = await hours.GetOverviewAsync(new(july.PeriodStart, july.PeriodEnd, Search: Code("NEW"), PageSize: 1));
        Check(organization.Employees.Count == 1 && organization.Summary.Records == 4
            && organization.Summary.Employees == 1
            && organization.Summary.NormalHours is decimal normalHours && Math.Abs(normalHours - 8282m / 60m) < 0.000001m,
            "Organization hours page by source record while keeping totals across all matching records");
        var personId = await sql.ExecuteScalarAsync<long>("SELECT PersonId FROM hr.Employment WHERE EmployeeCode=@code", new { code = Code("NEW") });
        var breakdown = await hours.GetForPersonAsync(personId, new(july.PeriodStart, july.PeriodEnd, Search: Code("NEW")));
        Check(breakdown.Records == 4 && breakdown.Rows.Count == 4 && organization.Employees.Single().PersonId == personId,
            "Hours summary pages people while the drill-down retains every category record");
        Check(breakdown.Rows.All(row => row.EmployeeCode == Code("NEW") && row.AssignmentSnapshotDate is null),
            "Organization hours never use a future employee snapshot to classify earlier hours");
        var unknownAssignment = await hours.GetOverviewAsync(new(july.PeriodStart, july.PeriodEnd, Search: Code("NEW"), DepartmentId: 0));
        Check(unknownAssignment.Summary.Records == 4,
            "Unclassified historical hours remain visible and can be filtered explicitly");
        var normalCategoryId = await sql.ExecuteScalarAsync<int>("SELECT HoursCategoryId FROM hr.HoursCategory WHERE Code='CLOCK_NORMAL'");
        var normalOnly = await hours.GetOverviewAsync(new(july.PeriodStart, july.PeriodEnd, Search: Code("NEW"), CategoryId: normalCategoryId));
        Check(normalOnly.Summary.Records == 1 && normalOnly.Summary.OvertimeHours is null,
            "Hours category filters apply to the summary as well as rows without inventing missing overtime");
        var wrongLayout = await hours.GetOverviewAsync(new(july.PeriodStart, july.PeriodEnd, Search: Code("NEW"), Layout: "Salaried"));
        Check(wrongLayout.Summary.Records == 0 && wrongLayout.Summary.NormalHours is null,
            "Organization hours layout filters exclude other source layouts");
        var duplicate = await Stage(csv);
        await imports.PublishAsync(duplicate.ImportBatchId);
        Check(duplicate.ImportBatchId == first.ImportBatchId && await FactCount(first.ImportBatchId) == 4,
            "Exact hours file/period reimport and republication are idempotent");
        await Rejected(() => Stage(csv, july with { HoursFormat = "DecimalHours" }), "different period/format",
            "A published file cannot silently change its hour interpretation");
        await Rejected(() => Stage(csv, july with { PeriodStart = new(2026, 7, 2) }), "different period/format",
            "A published file cannot silently change its reporting range");
        var replacement = await Stage(csv.Replace("138.02", "138.03"));
        await Rejected(() => imports.PublishAsync(replacement.ImportBatchId), "overlap existing",
            "Another file cannot duplicate an existing employee/category period");
        Check(await FactCount(replacement.ImportBatchId) == 0, "Rejected hours publication inserts no partial quantities");
        var overlap = await Stage(header + "\n" + Code("NEW") + ",1,,,", july with
        {
            PeriodStart = new(2026, 7, 15),
            PeriodEnd = new(2026, 8, 15)
        });
        await Rejected(() => imports.PublishAsync(overlap.ImportBatchId), "overlap existing",
            "Overlapping custom periods cannot duplicate a monthly total under a different period key");

        var ambiguous = await Stage(header + "\n" + Code("REC") + ",1,,,");
        Check(ambiguous.Status == "Review" && (await imports.GetIssuesAsync(ambiguous.ImportBatchId)).Any(issue => issue.RuleCode == "HoursAmbiguousEmployee"),
            "A recycled code shared by two engagements in the month requires review");
        await Rejected(() => imports.PublishAsync(ambiguous.ImportBatchId), "Resolve validation", "Ambiguous hours cannot publish");
        var disambiguated = await Stage(header + ",Date Engaged\n" + Code("REC") + ",1,,,,2026/07/16");
        await imports.PublishAsync(disambiguated.ImportBatchId);
        Check((await hours.GetForEmploymentAsync(recycledNewId)).Count == 1,
            "Date Engaged safely identifies the recycled code's new holder");
        var oldDated = await Stage(header + ",Work Date\n" + Code("REC") + ",1,,,,2026/07/10");
        await imports.PublishAsync(oldDated.ImportBatchId);
        Check((await hours.GetForEmploymentAsync(recycledOldId)).Single().WorkDate == new DateTime(2026, 7, 10),
            "Work Date safely identifies the recycled code's earlier holder");
        var duplicateBindings = await Stage(header + ",Date Engaged\n" + Code("SINGLE") + ",1,,,,\n"
            + Code("SINGLE") + ",2,,,,2020/01/01");
        Check(duplicateBindings.Status == "Review"
            && (await imports.GetIssuesAsync(duplicateBindings.ImportBatchId)).Any(issue => issue.RuleCode == "HoursDuplicateBinding"),
            "Different source keys cannot conceal duplicate rows for the same resolved employment");
        var wrongBinding = await Stage(header + ",Date Engaged,Work Date\n" + Code("REC") + ",1,,,,2020/01/01,2026/07/20");
        Check(wrongBinding.Status == "Review", "An explicit engagement date cannot override an out-of-employment work date");

        var peopleBefore = await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Person");
        var missingCsv = header + "\n" + Code("LATER") + ",1,,,";
        var missing = await Stage(missingCsv);
        var stagingId = await sql.ExecuteScalarAsync<long>("SELECT StagingRowId FROM hr.HoursImportRow WHERE ImportBatchId=@id", new { id = missing.ImportBatchId });
        Check(missing.Status == "Review" && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Person") == peopleBefore,
            "Unknown hours codes are staged without creating or guessing people");
        await PublishEmployees(employeeHeader + "\n" + Employee("LATER", "P5", "2020/01/01"));
        await imports.RevalidateLinksAsync(missing.ImportBatchId);
        Check((await imports.GetBatchAsync(missing.ImportBatchId)) is { Status: "Staged", IssueCount: 0 }
            && await sql.ExecuteScalarAsync<long>("SELECT StagingRowId FROM hr.HoursImportRow WHERE ImportBatchId=@id", new { id = missing.ImportBatchId }) == stagingId,
            "Importing the employee then rechecking resolves links without replacing the source row");
        Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.ImportIssue WHERE ImportBatchId=@id AND RuleCode='HoursUnknownEmployee' AND ResolvedOn IS NOT NULL", new { id = missing.ImportBatchId }) > 0,
            "Earlier employee-link findings remain as resolved audit history");
        await imports.PublishAsync(missing.ImportBatchId);

        var salaryOptions = july with { PeriodStart = new(2026, 8, 1), PeriodEnd = new(2026, 8, 31), Layout = "Salaried", HoursFormat = "DecimalHours" };
        var salary = await Stage("EmployeeCode,OT1,Sun15,SunOT,PPH1,PPH2\n" + Code("NEW") + ",0.53,0,0,4.5,0.0001", salaryOptions);
        await imports.PublishAsync(salary.ImportBatchId);
        var salaryRows = await hours.GetForEmploymentAsync(newId, salaryOptions.PeriodStart, salaryOptions.PeriodEnd);
        Check(salaryRows.Single(row => row.CategoryName == "OT1").MinutesQuantity == 31.8m
            && salaryRows.Single(row => row.CategoryName == "PPH2").MinutesQuantity == 0.006m,
            "Salaried decimal hours preserve fractional minutes without integer rounding");
        Check((await hours.GetForEmploymentAsync(newId, new DateTime(2026, 8, 15), new DateTime(2026, 8, 31))).Count == 0,
            "An aggregate monthly export is not prorated into a partial reporting range");

        var contractOptions = salaryOptions with { PeriodStart = new(2026, 9, 1), PeriodEnd = new(2026, 9, 30), Layout = "Contract" };
        var contract = await Stage("EmployeeCode,Norm,OT1,Sun15,SunOT,PPH1,PPH2\n" + Code("NEW") + ",74.70,2.62,21.23,0.72,0,6.05", contractOptions);
        await imports.PublishAsync(contract.ImportBatchId);
        var contractRows = await hours.GetForEmploymentAsync(newId, contractOptions.PeriodStart, contractOptions.PeriodEnd);
        Check(contractRows.Count == 6 && contractRows.All(row => row.HoursLayout == "Contract")
            && contractRows.Single(row => row.CategoryName == "Norm").MinutesQuantity == 4482m
            && contractRows.Single(row => row.CategoryName == "SunOT").MinutesQuantity == 43.2m
            && contractRows.Single(row => row.CategoryName == "PPH2").MinutesQuantity == 363m,
            "The Sage contract layout publishes all six categories linked to the employee with decimal precision");
        var officeOverlap = await Stage("EmployeeCode,OT1,Sun15,SunOT,PPH1,PPH2\n" + Code("NEW") + ",3,0,0,0,0",
            contractOptions with { Layout = "Salaried" });
        await Rejected(() => imports.PublishAsync(officeOverlap.ImportBatchId), "overlap existing",
            "Selecting salaried office cannot duplicate a contract employee's OT/Sunday/PPH quantities");
        Check(await FactCount(officeOverlap.ImportBatchId) == 0, "Cross-layout overlap rolls back without inserting partial facts");

        var shiftOptions = salaryOptions with { PeriodStart = new(2026, 10, 1), PeriodEnd = new(2026, 10, 31), Layout = "SalariedShift" };
        var shift = await Stage("EmployeeCode,OT1,Sun15,SunOT,PPH1,PPH2\n" + Code("NEW") + ",1,2,3,4,5", shiftOptions);
        await imports.PublishAsync(shift.ImportBatchId);
        var shiftRows = await hours.GetForEmploymentAsync(newId, shiftOptions.PeriodStart, shiftOptions.PeriodEnd);
        Check(shiftRows.Count == 5 && shiftRows.All(row => row.HoursLayout == "SalariedShift")
            && shiftRows.Single(row => row.CategoryName == "OT1").MinutesQuantity == 60m,
            "The salaried shift layout retains its selected source layout and the same five Sage categories");
        var shiftOverlap = await Stage("EmployeeCode,OT1,Sun15,SunOT,PPH1,PPH2\n" + Code("NEW") + ",2,0,0,0,0",
            shiftOptions with { Layout = "Salaried" });
        await Rejected(() => imports.PublishAsync(shiftOverlap.ImportBatchId), "overlap existing",
            "Office and shift layout choices cannot duplicate the same employee/category/period");

        var dailyOptions = salaryOptions with { Layout = "Clocking", HoursFormat = "HoursMinutes" };
        var daily = await Stage(header + ",Work Date\n" + Code("SINGLE") + ",1,,,,2026/08/01\n"
            + Code("SINGLE") + ",2,,,,2026/08/02", dailyOptions);
        await imports.PublishAsync(daily.ImportBatchId);
        Check(await FactCount(daily.ImportBatchId) == 2, "Separate dated rows in the same month can publish together");
        Check((await hours.GetForEmploymentAsync(singleId, new DateTime(2026, 8, 2), new DateTime(2026, 8, 2))).Single().MinutesQuantity == 120,
            "Dated hours support an exact day filter using Work Date");
        var dailyDuplicate = await Stage(header + ",Work Date\n" + Code("SINGLE") + ",1,,,,2026/08/02",
            dailyOptions with { PeriodStart = new(2026, 8, 2), PeriodEnd = new(2026, 8, 2) });
        await Rejected(() => imports.PublishAsync(dailyDuplicate.ImportBatchId), "overlap existing",
            "The same work date cannot duplicate through a different reporting-period key");
        var totalOverDaily = await Stage(header + "\n" + Code("SINGLE") + ",1,,,", dailyOptions);
        await Rejected(() => imports.PublishAsync(totalOverDaily.ImportBatchId), "overlap existing",
            "A period total cannot double-count existing dated hours");
        var mixed = await Stage(header + ",Work Date\n" + Code("SINGLE") + ",1,,,,\n" + Code("SINGLE") + ",2,,,,2026/10/05",
            dailyOptions with { PeriodStart = new(2026, 10, 1), PeriodEnd = new(2026, 10, 31) });
        await Rejected(() => imports.PublishAsync(mixed.ImportBatchId), "Do not mix period totals",
            "Mixed period-total/daily rows in one batch roll back atomically");
        Check(await FactCount(mixed.ImportBatchId) == 0, "A rejected mixed batch leaves no partial facts");

        var correctionOptions = july with { PeriodStart = new(2026, 12, 1), PeriodEnd = new(2026, 12, 31) };
        var invalidCsv = header + "\n" + Code("LATER") + ",6.62,,,";
        var invalid = await Stage(invalidCsv, correctionOptions);
        await imports.RevalidateLinksAsync(invalid.ImportBatchId);
        Check((await imports.GetIssuesAsync(invalid.ImportBatchId)).Any(issue => issue.RuleCode == "InvalidHours"),
            "Rechecking employee links cannot clear an unrelated quantity-format error");
        var revised = await Stage(invalidCsv, correctionOptions with { HoursFormat = "DecimalHours" });
        Check(revised.ImportBatchId == invalid.ImportBatchId && revised.Status == "Staged",
            "An unpublished batch can be revalidated with an explicitly corrected format");
        await imports.PublishAsync(revised.ImportBatchId);
        Check(await sql.ExecuteScalarAsync<decimal>("SELECT MinutesQuantity FROM hr.HoursEntry WHERE SourceBatchId=@id", new { id = revised.ImportBatchId }) == 397.2m,
            "The corrected decimal interpretation is saved without replacing raw source");

        var tampered = await Stage(header + "\n" + Code("NEW") + ",1,,,", july with { PeriodStart = new(2026, 11, 1), PeriodEnd = new(2026, 11, 30) });
        await sql.ExecuteAsync("UPDATE hr.HoursImportRow SET NormalizedDataJson=JSON_MODIFY(NormalizedDataJson,'$.Values[0].MinutesQuantity',1) WHERE ImportBatchId=@id", new { id = tampered.ImportBatchId });
        await Rejected(() => imports.PublishAsync(tampered.ImportBatchId), "do not match the selected format",
            "SQL publication independently rejects inconsistent normalized hour conversions");
        Check(await FactCount(tampered.ImportBatchId) == 0, "Failed conversion validation leaves no hours facts");

        await imports.SetDeletedAsync(first.ImportBatchId, true, "hours-admin");
        var deletedOn = (await imports.GetBatchAsync(first.ImportBatchId))!.DeletedOn;
        await imports.SetDeletedAsync(first.ImportBatchId, true, "another-admin");
        Check((await imports.GetBatchAsync(first.ImportBatchId)) is { Status: "Deleted", DeletedBy: "hours-admin" }
            && (await imports.GetBatchAsync(first.ImportBatchId))!.DeletedOn == deletedOn,
            "Hours deletion is audited and repeatable without replacing the original actor/time");
        Check((await hours.GetOverviewAsync(new(july.PeriodStart, july.PeriodEnd, Search: Code("NEW")))).Summary.Records == 0,
            "Audited hours removal also excludes the organization-wide report");
        Check((await hours.GetForEmploymentAsync(newId, july.PeriodStart, july.PeriodEnd)).Count == 0 && await FactCount(first.ImportBatchId) == 4,
            "Deleted hours disappear from employee history while source quantities remain retained");
        Check((await Stage(csv)).Status == "Deleted", "Re-uploading a deleted hours file does not silently restore it");
        await Rejected(() => imports.PublishAsync(replacement.ImportBatchId), "overlap existing",
            "Deleted source quantities keep their reserved keys and cannot be replaced by another file");
        Check(!(await imports.GetRecentAsync()).Any(batch => batch.ImportBatchId == first.ImportBatchId)
            && (await imports.GetRecentAsync(true)).Any(batch => batch.ImportBatchId == first.ImportBatchId),
            "Deleted hours imports require the explicit include-deleted view");
        await imports.SetDeletedAsync(first.ImportBatchId, false, "hours-admin");
        Check((await hours.GetForEmploymentAsync(newId, july.PeriodStart, july.PeriodEnd)).Count == 4,
            "Restoring an hours batch restores its employee-linked facts without duplicates");
        await imports.SetDeletedAsync(ambiguous.ImportBatchId, true, "hours-admin");
        await imports.SetDeletedAsync(ambiguous.ImportBatchId, false, "hours-admin");
        Check((await imports.GetBatchAsync(ambiguous.ImportBatchId)) is { Status: "Review", IssueCount: > 0 },
            "Restoring an invalid hours batch does not bypass review");
    }

    private static async Task CheckPrecisionMigrationAsync(DbConnection sql)
    {
        var migration = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "HoursPrecisionMigration.sql"));
        // The current table already has the new type; verify a safe no-op there.
        await sql.ExecuteAsync(migration);
        // Run the same script logic against an isolated synthetic legacy table.
        var fixtureMigration = migration.Replace("hr.HoursEntry", "hr.HoursPrecisionFixture", StringComparison.Ordinal)
            .Replace("CK_HoursEntry_0", "CK_HoursPrecisionFixture_0", StringComparison.Ordinal);
        await sql.ExecuteAsync("CREATE TABLE hr.HoursPrecisionFixture(HoursEntryId int IDENTITY PRIMARY KEY, MinutesQuantity int NOT NULL, Note nvarchar(30), CONSTRAINT CK_HoursPrecisionFixture_0 CHECK(MinutesQuantity>=0)); INSERT hr.HoursPrecisionFixture(MinutesQuantity,Note) VALUES(8282,'Synthetic source'),(2147483647,'Synthetic maximum')");
        try
        {
            var objectId = await sql.ExecuteScalarAsync<int>("SELECT OBJECT_ID('hr.HoursPrecisionFixture')");
            const string Evidence = "SELECT HoursEntryId,CONVERT(decimal(18,4),MinutesQuantity) MinutesQuantity,Note FROM hr.HoursPrecisionFixture ORDER BY HoursEntryId FOR JSON PATH";
            var before = await sql.ExecuteScalarAsync<string>(Evidence);
            await sql.ExecuteAsync(fixtureMigration);
            Check(await sql.ExecuteScalarAsync<int>("SELECT OBJECT_ID('hr.HoursPrecisionFixture')") == objectId
                && await sql.ExecuteScalarAsync<string>(Evidence) == before
                && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('hr.HoursPrecisionFixture') AND name='MinutesQuantity' AND TYPE_NAME(user_type_id)='decimal' AND precision=18 AND scale=4") == 1,
                "The hours precision migration alters legacy minutes in place while preserving keys, quantities and other columns");
            await sql.ExecuteAsync(fixtureMigration);
            Check(await sql.ExecuteScalarAsync<string>(Evidence) == before, "The hours precision migration is idempotent");
            await sql.ExecuteAsync("ALTER TABLE hr.HoursPrecisionFixture DROP CONSTRAINT CK_HoursPrecisionFixture_0; ALTER TABLE hr.HoursPrecisionFixture ALTER COLUMN MinutesQuantity int NOT NULL; UPDATE hr.HoursPrecisionFixture SET MinutesQuantity=-1 WHERE HoursEntryId=1");
            await Rejected(() => sql.ExecuteAsync(fixtureMigration), "Negative legacy hours", "Negative legacy minutes block the precision upgrade without being rewritten");
            Check(await sql.ExecuteScalarAsync<int>("SELECT MinutesQuantity FROM hr.HoursPrecisionFixture WHERE HoursEntryId=1") == -1,
                "A rejected precision migration preserves its legacy evidence");
        }
        finally
        {
            await sql.ExecuteAsync("DROP TABLE hr.HoursPrecisionFixture");
        }
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static void Check(bool valid, string message)
    {
        if (!valid)
        {
            throw new InvalidOperationException(message);
        }

        Console.WriteLine("PASS " + message);
    }

    private static async Task Rejected(Func<Task> operation, string expected, string message)
    {
        try
        {
            await operation();
        }
        catch (SqlException exception) when (exception.Number == 50001 && exception.Message.Contains(expected, StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("PASS " + message);
            return;
        }

        throw new InvalidOperationException(message);
    }
}
