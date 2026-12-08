using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClassLibrary.DataAccess;
using ClassLibrary.ImportAndStaging.Data;
using ClassLibrary.ImportAndStaging.Models;
using ClassLibrary.ImportAndStaging.Services;
using ClassLibrary.PeoplAndEmployment.Data;
using ClassLibrary.PeoplAndEmployment.Models;
using ClassLibrary.Reporting;
using Dapper;
using Microsoft.Data.SqlClient;

// Synthetic fixtures only. Never point this harness at the working HR/Identity DB.
var setting = Environment.GetEnvironmentVariable("HR_TEST_CONNECTION");
if (string.IsNullOrWhiteSpace(setting) || !new SqlConnectionStringBuilder(setting).InitialCatalog.StartsWith("HrDashboardTests_", StringComparison.Ordinal))
{
    Console.Error.WriteLine("Use a disposable HrDashboardTests_<suffix> database with the current schema.");
    return 2;
}
var factory = new SqlConnectionFactory(setting);
var imports = new EmployeeImportRepository(factory);
var employees = new EmployeeRepository(factory);
var reader = new EmployeeCsvReader();
await using var sql = await factory.OpenAsync();
var tag = Guid.NewGuid().ToString("N")[..8];
string E(string code) => tag + "-" + code;
string Id(string person) => "SYNTHETIC-" + tag + "-" + person;
const string Header = "Employee Code,First Name,Last Name,Date Engaged,Employee Status,ID Number,Passport No,Date of Birth,Termination Date,Job Title,DEPARTMENT - Department,COST_CENTRE - Cost Centre,Company Rule,Remuneration Definition Header,Transfer Date";
string Row(string code, string person, string engaged, string status = "A - Active", string end = "", string job = "J1 - Administrator", string department = "OPS - Operations", string rule = "PERM - Permanent", string remuneration = "SAL - Salaried", string transfer = "", string? passport = null)
    => string.Join(",", new[] { E(code), "Example" + tag, "Person", engaged, status, passport is null ? Id(person) : "N/A", passport ?? "N/A", "1980/01/01", end, job, department, "COST - Operations", rule, remuneration, transfer });
var july = new DateTime(2026, 7, 31);
var august = new DateTime(2026, 8, 31);
async Task<ImportBatch> Stage(string csv, DateTime date, bool historical = false)
    => await imports.StageAsync("synthetic.csv", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(csv))), date, "database-checks", reader.Read(csv, date, isHistorical: historical), isHistorical: historical);
void Check(bool valid, string message)
{
    if (!valid)
        throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}
async Task Rejected(Func<Task> operation, string expected, string message)
{
    try
    {
        await operation();
    }
    catch (SqlException ex) when (ex.Number == 50001 && ex.Message.Contains(expected, StringComparison.OrdinalIgnoreCase))
    {
        Console.WriteLine("PASS " + message);
        return;
    }

    throw new InvalidOperationException(message);
}
Task<int> People() => sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Person");
Task<int> Snapshots() => sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot");
var firstCsv = Header + "\n" + Row("C1", "P1", "2020/01/01", "T - Terminated", "2025/12/31", rule: "CON - Contract") + "\n" +
    Row("C2", "P1", "2026/02/01", "N - New", rule: "LEARN - Learner", remuneration: "SHIFT - Salaried 0.5") + "\n" + Row("C1", "P2", "2026/03/01", rule: "SEAS - Seasonal");
var first = await Stage(firstCsv, july);
await imports.PublishAsync(first.ImportBatchId);
var c2 = await sql.ExecuteScalarAsync<long>("SELECT EmploymentId FROM hr.Employment WHERE EmployeeCode=@code AND DateEngaged='20260201'", new { code = E("C2") });
var oldC1 = await sql.ExecuteScalarAsync<long>("SELECT EmploymentId FROM hr.Employment WHERE EmployeeCode=@code AND DateEngaged='20200101'", new { code = E("C1") });
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(DISTINCT PersonId) FROM hr.Employment WHERE EmployeeCode IN (@c1,@c2)", new
{
    c1 = E("C1"),
    c2 = E("C2")
}) == 2,
    "Reappointments share PersonId while a recycled employee code belongs to a different person");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot s JOIN hr.EmployeeStatus es ON es.EmployeeStatusId=s.EmployeeStatusId WHERE s.SourceBatchId=@id AND es.Code='A'", new
{
    id = first.ImportBatchId
}) == 2
    && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeStatus WHERE Code NOT IN ('A','T')") == 0,
    "New is stored as Active; only Active and Terminated are operational statuses");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeImportRow WHERE ImportBatchId=@id AND JSON_VALUE(RawDataJson,'$.\"Employee Status\"')='N - New' AND JSON_VALUE(NormalizedDataJson,'$.EmployeeStatusCode')='A'", new
{
    id = first.ImportBatchId
}) == 1,
    "Original New source status is retained in raw import evidence");
var beforeSnapshots = await Snapshots();
var duplicate = await Stage(firstCsv, july);
await imports.PublishAsync(duplicate.ImportBatchId);
Check(duplicate.ImportBatchId == first.ImportBatchId && await Snapshots() == beforeSnapshots, "Exact file/date reimport and republication are idempotent");
Check((await imports.GetBatchAsync(first.ImportBatchId)) is { PublishedRowCount: 3, IssueCount: 0 }
    && (await imports.GetRowsAsync(first.ImportBatchId, pageSize: 1)).Count == 1, "Batch review and paging describe persisted records without identity fields");

var nextCsv = Header + "\n" + Row("C1", "P1", "2020/01/01", "T - Terminated", "2025/12/31", rule: "CON - Contract") + "\n" +
    Row("C2", "P1", "2026/02/01", job: "J2 - Manager", department: "RET - Retail", transfer: "2026/08/15") + "\n" + Row("C1", "P2", "2026/03/01", "T - Terminated", "2026/08/15", rule: "SEAS - Seasonal");
var next = await Stage(nextCsv, august);
await imports.PublishAsync(next.ImportBatchId);
var overview = await employees.GetOverviewAsync(c2);
Check(overview is { Engagements.Count: 2, History.Count: 2 } && overview.Employee.CompanyRuleName == "Permanent",
    "Company Rule is the single employee type in current records and linked history");
Check(overview!.Changes.Any(c => c.FieldName == "Job title" && c.OldValue == "Administrator" && c.NewValue == "Manager" && !c.IsConfirmed), "A changed job title is not fabricated into a confirmed promotion");
Check(overview.Changes.Any(c => c.FieldName == "Department" && c.IsConfirmed && c.EffectiveDate == new DateTime(2026, 8, 15)), "A source transfer date confirms a valid adjacent department change");
var query = new EmployeeWorkforceQuery { AsOfDate = august, CompareDate = july, Search = tag, PageSize = 1 };
var report = await employees.GetWorkforceAsync(query);
Check(report.Employees.Count == 1 && report.Periods.Single(p => !p.IsComparison) is { People: 2, ActivePeople: 1, Engagements: 3 }
    && report.Periods.Single(p => p.IsComparison).ActivePeople == 2, "Workforce totals cover the full population beyond the page and use dated statuses");
Check(!report.Options.Any(o => o.Dimension == "Company") && report.Breakdowns.Any(g => g.Dimension == "CompanyRule" && g.IsComparison && g.Name == "Learner" && g.People == 1), "Company selection is removed and historical learner classifications are retained");
var active = await sql.ExecuteScalarAsync<int>("SELECT EmployeeStatusId FROM hr.EmployeeStatus WHERE Code='A'");
var permanent = await sql.ExecuteScalarAsync<int>("SELECT CompanyRuleId FROM hr.CompanyRule WHERE Code='PERM'");
var retail = await sql.ExecuteScalarAsync<int>("SELECT DepartmentId FROM hr.Department WHERE Code='RET'");
var centre = await sql.ExecuteScalarAsync<int>("SELECT CostCentreId FROM hr.CostCentre WHERE Code='COST'");
var salary = await sql.ExecuteScalarAsync<int>("SELECT RemunerationDefinitionId FROM hr.RemunerationDefinition WHERE Code='SAL'");
var filtered = await employees.GetWorkforceAsync(query with { StatusId = active, CompanyRuleId = permanent, DepartmentId = retail, CostCentreId = centre, RemunerationDefinitionId = salary, WorkPatternId = 1 });
Check(filtered.Periods.Single(p => !p.IsComparison).People == 1 && filtered.Periods.Single(p => p.IsComparison).People == 0, "All filters combine identically in both periods; a known empty cohort is zero");
Check((await employees.GetWorkforceAsync(query with { AsOfDate = new DateTime(2040, 1, 31) })).Periods.Single(p => !p.IsComparison).People is null, "A missing imported month is unavailable rather than carried forward");
var workforceTrend = await employees.GetWorkforceTrendAsync(query, new DateTime(2026, 7, 1));
Check(workforceTrend.Count == 2 && workforceTrend[0] is { People: 2, ActivePeople: 2 }
    && workforceTrend[1] is { People: 2, ActivePeople: 1 },
    "Monthly workforce trend uses the same frozen statuses and distinct people as period comparisons");
Check(report.Breakdowns.Where(row => !row.IsComparison && row.Dimension == "CompanyRule").Sum(row => row.Engagements) == 3,
    "Pie-chart category shares count engagements without treating them as distinct people");
var filteredTrend = await employees.GetWorkforceTrendAsync(query with
{
    StatusId = active,
    CompanyRuleId = permanent,
    DepartmentId = retail,
    CostCentreId = centre,
    RemunerationDefinitionId = salary,
    WorkPatternId = 1
}, new DateTime(2026, 7, 1));
Check(filteredTrend[0].People == 0 && filteredTrend[1].People == 1,
    "Every workforce slicer applies to the monthly trend; a known empty cohort remains zero");
Check((await employees.GetWorkforceTrendAsync(query with { AsOfDate = new DateTime(2040, 1, 31) }, new DateTime(2040, 1, 1)))
    .Single() is { People: null, ActivePeople: null }, "A missing workforce month stays a gap in the line graph");
var months = await employees.GetMonthlyCountsAsync(august, FinancialYear.Start(august));
Check(months[0].ActivePeople >= 2 && months[1].ActivePeople >= 1, "Home monthly summaries include New as Active through the canonical snapshots");
var originalDob = await sql.ExecuteScalarAsync<DateTime>("SELECT DateOfBirth FROM hr.Person WHERE NationalId=@id", new { id = Id("P1") });
const string HistoricalHeader = "Employee Code,Date Engaged,Employee Status,Company Rule";
var historic = await Stage(HistoricalHeader + "\n" + E("C2") + ",2026/02/01,New,LEARN - Learner", new DateTime(2026, 6, 30), true);
await imports.PublishAsync(historic.ImportBatchId);
Check((await employees.GetOverviewAsync(c2))?.History.Count == 3 && (await employees.GetOverviewAsync(c2, historyFromDate: new DateTime(2026, 7, 1)))?.History.Count == 2,
    "July history filtering hides older snapshots without deleting them");
Check(await sql.ExecuteScalarAsync<DateTime>("SELECT DateOfBirth FROM hr.Person WHERE NationalId=@id", new
{
    id = Id("P1")
}) == originalDob
    && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeImportRow WHERE ImportBatchId=@id AND JSON_VALUE(NormalizedDataJson,'$.NationalId') IS NULL AND JSON_VALUE(NormalizedDataJson,'$.DateOfBirth') IS NULL", new
    {
        id = historic.ImportBatchId
    }) == 1,
    "Old snapshots without ID, company or DOB bind existing employment and preserve master DOB without fabrication");
var december = await Stage(HistoricalHeader + "\n" + E("C1") + ",2020/01/01,New,SEAS - Seasonal", new DateTime(2025, 12, 31), true);
await imports.PublishAsync(december.ImportBatchId);
Check((await employees.GetOverviewAsync(oldC1, historyFromDate: new DateTime(2026, 7, 1)))?.History.Count == 1
    && (await employees.GetOverviewAsync(oldC1))?.History.Count == 2, "Previous-financial-year history is retained and available on explicit selection");
var backfill = await Stage(HistoricalHeader + "\n" + E("C2") + ",2026/02/01,Active,PERM - Permanent", new DateTime(2026, 8, 1), true);
await Rejected(() => imports.PublishAsync(backfill.ImportBatchId), "confirmed movement comparison", "Historical backfill cannot rewrite confirmed transfer evidence");
var unknown = await Stage(HistoricalHeader + "\n" + E("UNKNOWN") + ",2020/01/01,Active,PERM - Permanent", july, true);
await Rejected(() => imports.PublishAsync(unknown.ImportBatchId), "no existing code/engagement-date match", "Unidentified historical people are not created or matched by names");
var conflicting = await Stage(HistoricalHeader + ",ID Number\n" + E("C2") + ",2026/02/01,Active,PERM - Permanent,WRONG-ID", new DateTime(2026, 5, 31), true);
await Rejected(() => imports.PublishAsync(conflicting.ImportBatchId), "identity details conflict", "Comparable identities on historical files must match the bound person");
var beforePeople = await People();
var overlap = await Stage(Header + "\n" + Row("C2", "OTHER", "2026/09/01"), new DateTime(2026, 9, 30));
await Rejected(() => imports.PublishAsync(overlap.ImportBatchId), "overlaps an existing engagement", "Recycled employee-code overlaps are rejected");
Check(await People() == beforePeople, "Failed publication rolls back newly created people");
var correction = await Stage(nextCsv.Replace("J2 - Manager", "J3 - Director"), august);
await Rejected(() => imports.PublishAsync(correction.ImportBatchId), "already has a snapshot for that date", "Another file cannot overwrite a published same-date snapshot");
var oldNormal = await Stage(firstCsv, new DateTime(2026, 7, 30));
await Rejected(() => imports.PublishAsync(oldNormal.ImportBatchId), "older export cannot overwrite", "Normal imports cannot overwrite current master details with older files");
var invalid = await Stage(Header + "\n" + Row("NOID", "P3", "2020/01/01").Replace(Id("P3"), "N/A"), july);
Check(invalid.Status == "Review" && (await imports.GetIssuesAsync(invalid.ImportBatchId)).Any(i => i.RuleCode == "MissingIdentity"), "Missing identities remain staged for review");
await Rejected(() => imports.PublishAsync(invalid.ImportBatchId), "Resolve the source validation errors", "Review errors block publication");

var passport = "000pA-01/" + tag;
var ppCsv = Header + "\n" + Row("PPOLD", "PP", "2020/01/01", "T - Terminated", "2025/12/31", passport: passport) + "\n" + Row("PPNEW", "PP", "2026/02/01", "New", passport: passport);
var pp = await Stage(ppCsv, july);
await imports.PublishAsync(pp.ImportBatchId);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Person WHERE PassportNumber=@passport AND NationalId IS NULL AND PassportCountryCode IS NULL", new { passport }) == 1, "HR passport text is preserved and links reappointments without a country");
var ppEmployment = await sql.ExecuteScalarAsync<long>("SELECT EmploymentId FROM hr.Employment WHERE EmployeeCode=@code", new { code = E("PPNEW") });
await imports.SetDeletedAsync(pp.ImportBatchId, true, "test-admin");
var deletedAt = (await imports.GetBatchAsync(pp.ImportBatchId))!.DeletedOn;
await imports.SetDeletedAsync(pp.ImportBatchId, true, "another-admin");
Check((await imports.GetBatchAsync(pp.ImportBatchId)) is { Status: "Deleted", DeletedBy: "test-admin" } && (await imports.GetBatchAsync(pp.ImportBatchId))!.DeletedOn == deletedAt,
    "Deletion is audited and idempotent");
Check(!(await imports.GetRecentAsync()).Any(b => b.ImportBatchId == pp.ImportBatchId) && (await imports.GetRecentAsync(includeDeleted: true)).Any(b => b.ImportBatchId == pp.ImportBatchId), "Deleted imports are hidden normally and available for restoration");
Check((await employees.GetOverviewAsync(ppEmployment))?.History.Count == 0 && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot WHERE SourceBatchId=@id", new { id = pp.ImportBatchId }) == 2, "Deletion excludes profile history while retaining source snapshots");
Check((await Stage(ppCsv, july)).Status == "Deleted", "Re-upload does not silently restore a deleted batch");
await imports.SetDeletedAsync(pp.ImportBatchId, false, "test-admin");
Check((await employees.GetOverviewAsync(ppEmployment))?.History.Count == 1, "Restoration restores published facts without duplicates");
await Rejected(() => imports.SetDeletedAsync(next.ImportBatchId, true, "test-admin"), "confirmed movement comparison", "Confirmed movement evidence prevents deleting its import");
Check((await imports.GetBatchAsync(next.ImportBatchId))?.Status == "Published", "Rejected deletion rolls the batch status back");
await imports.SetDeletedAsync(invalid.ImportBatchId, true, "test-admin");
await imports.SetDeletedAsync(invalid.ImportBatchId, false, "test-admin");
Check((await imports.GetBatchAsync(invalid.ImportBatchId)) is { Status: "Review", IssueCount: > 0 }, "Restoring invalid data does not bypass validation");
var shared = "SHARED-" + tag;
var boundPerson = await sql.ExecuteScalarAsync<long>("INSERT hr.Person(PassportNumber,FirstName,LastName) OUTPUT inserted.PersonId VALUES(@shared,'One','Example')", new { shared });
await sql.ExecuteAsync("INSERT hr.Person(PassportNumber,FirstName,LastName) VALUES(@shared,'Two','Example')", new { shared });
var ambiguous = await Stage(Header + "\n" + Row("AMB", "X", "2020/01/01", passport: shared), july);
await Rejected(() => imports.PublishAsync(ambiguous.ImportBatchId), "matches multiple people", "Ambiguous passports never silently merge people");
await sql.ExecuteAsync("INSERT hr.Employment(PersonId,EmployeeCode,DateEngaged,CreatedBatchId) VALUES(@boundPerson,@code,'20200101',@batch)", new { boundPerson, code = E("BOUND"), batch = first.ImportBatchId });
var bound = await Stage(Header + "\n" + Row("BOUND", "X", "2020/01/01", passport: shared), july);
await imports.PublishAsync(bound.ImportBatchId);
Check(await sql.ExecuteScalarAsync<long>("SELECT PersonId FROM hr.Employment WHERE EmployeeCode=@code", new { code = E("BOUND") }) == boundPerson, "An exact employment binding disambiguates an HR passport");
var planCsv = Header + "\n" + Row("PLAN", "PLAN", "2026/01/01", "New", "2026/12/31");
var planBatch = await Stage(planCsv, july);
await imports.PublishAsync(planBatch.ImportBatchId);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot s JOIN hr.EmployeeStatus es ON es.EmployeeStatusId=s.EmployeeStatusId WHERE s.SourceBatchId=@id AND es.Code='A' AND s.TerminationDate IS NULL AND s.PlannedEndDate='20261231'", new
{
    id = planBatch.ImportBatchId
}) == 1,
    "New with an end date is Active with a planned end rather than an actual termination");
var futureBatch = await Stage(Header + "\n" + Row("FUTURE", "FUTURE", "2027/01/01"), july);
await imports.PublishAsync(futureBatch.ImportBatchId);
Check((await employees.GetWorkforceAsync(new()
{
    AsOfDate = july,
    CompareDate = july,
    Search = E("FUTURE")
})).Periods.All(p => p is { People: 0, ActivePeople: 0, LastSnapshotDate: not null }),
    "An imported future-only cohort is a known zero");
var missingFields = await Stage(HistoricalHeader + "\n" + E("C2") + ",2026/02/01,Active,", new DateTime(2026, 4, 30), true);
await imports.PublishAsync(missingFields.ImportBatchId);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot WHERE SourceBatchId=@id AND DepartmentId IS NULL AND CompanyRuleId IS NULL", new
{
    id = missingFields.ImportBatchId
}) == 1,
    "Missing historical classifications stay unknown instead of copying current details");
var essCsv = Header + "\n" + Row("ESS", "ESS", "2020/01/01", rule: "ESS_APPR - ESS Approvers").Replace(Id("ESS"), "N/A");
var ess = await Stage(essCsv, july);
await imports.PublishAsync(ess.ImportBatchId);
var essPerson = await sql.ExecuteScalarAsync<long>("SELECT PersonId FROM hr.Employment WHERE EmployeeCode=@code", new { code = E("ESS") });
var essNext = await Stage(essCsv, august);
await imports.PublishAsync(essNext.ImportBatchId);
Check(await sql.ExecuteScalarAsync<long>("SELECT PersonId FROM hr.Employment WHERE EmployeeCode=@code", new { code = E("ESS") }) == essPerson, "Document-free ESS approvers reuse the exact employment binding");

// Upgrade an existing Review batch without asking HR to alter or re-upload it.
// Execute the same post-deployment script packaged in both database projects.
EmployeeImportPreview LegacyPassportResult(EmployeeImportPreview current) => new(
    current.Rows.Select(r => r with { ValidationStatus = "Invalid" }).ToArray(),
    [..current.Issues, ..current.Rows.Where(r => JsonSerializer.Deserialize<EmployeeImportRecord>(r.NormalizedDataJson)!.PassportNumber is not null)
        .Select(r => new ImportIssue { SourceRowNumber = r.SourceRowNumber, SourceField = "Passport Country Code", RuleCode = "MissingPassportCountry", Message = "Retired country requirement", Severity = "Error" })]);
async Task<ImportBatch> StageOldPassport(string csv, EmployeeImportPreview preview) => await imports.StageAsync(
    "legacy-passports.csv", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(csv))), july, "database-checks", preview);
var upgradeCsv = Header + "\n" + Row("PPFIX", "FIX", "2020/01/01", passport: "000pA-Fix/" + tag);
var upgradePreview = reader.Read(upgradeCsv, july);
var upgradeBatch = await StageOldPassport(upgradeCsv, LegacyPassportResult(upgradePreview));
var originalStagingId = await sql.ExecuteScalarAsync<long>("SELECT StagingRowId FROM hr.EmployeeImportRow WHERE ImportBatchId=@id", new { id = upgradeBatch.ImportBatchId });
var mixedCsv = upgradeCsv.Replace(E("PPFIX"), E("PPMIX")) + "\n" + Row("PPNOID", "NOID", "2020/01/01").Replace(Id("NOID"), "N/A");
var mixedBatch = await StageOldPassport(mixedCsv, LegacyPassportResult(reader.Read(mixedCsv, july)));
var blockedCsv = upgradeCsv.Replace("PPFIX", "PPBLOCK");
var blockedPreview = LegacyPassportResult(reader.Read(blockedCsv, july));
var blockedBatch = await StageOldPassport(blockedCsv, new(blockedPreview.Rows, [..blockedPreview.Issues,
    new() { SourceRowNumber = null, SourceField = null, RuleCode = "OtherBatchRule", Message = "Independent batch error", Severity = "Error" }]));
var otherCsv = upgradeCsv.Replace("PPFIX", "PPOTHER");
var otherBatch = await StageOldPassport(otherCsv, LegacyPassportResult(reader.Read(otherCsv, july)));
await sql.ExecuteAsync("UPDATE hr.ImportBatch SET SourceType='Hours' WHERE ImportBatchId=@id", new { id = otherBatch.ImportBatchId });
var publishedAuditId = await sql.ExecuteScalarAsync<long>("INSERT hr.ImportIssue (ImportBatchId,SourceRowNumber,SourceField,RuleCode,Message,Severity) OUTPUT inserted.ImportIssueId VALUES (@id,2,'Passport Country Code','MissingPassportCountry','Published audit finding','Error')", new { id = pp.ImportBatchId });
var snapshotCountBeforeUpgrade = await Snapshots();
var upgradeScript = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "PostDeployment.sql"));
await sql.ExecuteAsync(upgradeScript);
Check((await imports.GetBatchAsync(upgradeBatch.ImportBatchId)) is { Status: "Staged", ValidRowCount: 1, InvalidRowCount: 0, IssueCount: 0 },
    "Database upgrade clears retired passport-country errors and makes the existing batch ready without re-upload");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeImportRow WHERE ImportBatchId=@id AND StagingRowId=@rowId AND RawDataJson=@raw AND NormalizedDataJson=@normalized AND ResolvedEmploymentId IS NULL", new
{
    id = upgradeBatch.ImportBatchId,
    rowId = originalStagingId,
    raw = upgradePreview.Rows[0].RawDataJson,
    normalized = upgradePreview.Rows[0].NormalizedDataJson
}) == 1,
    "Passport upgrade preserves source text, normalized values, staging IDs and unpublished bindings");
var resolvedAt = await sql.ExecuteScalarAsync<DateTime>("SELECT ResolvedOn FROM hr.ImportIssue WHERE ImportBatchId=@id AND RuleCode='MissingPassportCountry'", new { id = upgradeBatch.ImportBatchId });
Check((await imports.GetBatchAsync(mixedBatch.ImportBatchId)) is { Status: "Review", ValidRowCount: 1, InvalidRowCount: 1, IssueCount: 1 }
    && (await imports.GetIssuesAsync(mixedBatch.ImportBatchId)).Single().RuleCode == "MissingIdentity",
    "Passport upgrade leaves unrelated identity issues blocking their rows and batch");
Check((await imports.GetBatchAsync(blockedBatch.ImportBatchId)) is { Status: "Review", InvalidRowCount: 1, IssueCount: 1 },
    "Passport upgrade retains batch-level blockers rather than releasing affected rows");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.ImportIssue WHERE ImportBatchId=@id AND ResolvedOn IS NULL", new
{
    id = otherBatch.ImportBatchId
}) == 1
    && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.ImportIssue WHERE ImportIssueId=@publishedAuditId AND ResolvedOn IS NULL", new
    {
        publishedAuditId
    }) == 1
    && await Snapshots() == snapshotCountBeforeUpgrade,
    "Passport upgrade does not touch other source types, published audit findings or employee snapshots");
await sql.ExecuteAsync(upgradeScript);
Check(await sql.ExecuteScalarAsync<DateTime>("SELECT ResolvedOn FROM hr.ImportIssue WHERE ImportBatchId=@id AND RuleCode='MissingPassportCountry'", new
{
    id = upgradeBatch.ImportBatchId
}) == resolvedAt,
    "Repeated database publication does not rewrite retired validation history");
await imports.PublishAsync(upgradeBatch.ImportBatchId);
Check((await imports.GetBatchAsync(upgradeBatch.ImportBatchId)) is { Status: "Published", PublishedRowCount: 1 }
    && await sql.ExecuteScalarAsync<string>("SELECT p.PassportNumber FROM hr.EmployeeImportRow r JOIN hr.Employment e ON e.EmploymentId=r.ResolvedEmploymentId JOIN hr.Person p ON p.PersonId=e.PersonId WHERE r.ImportBatchId=@id", new
    {
        id = upgradeBatch.ImportBatchId
    }) == "000pA-Fix/" + tag,
    "An upgraded passport-only batch publishes with its original HR passport value");

await HoursDatabaseChecks.RunAsync(factory);
await LeaveDatabaseChecks.RunAsync(factory);

// Execute the actual legacy migration against synthetic legacy columns, then
// restore the current constraint/derived comparisons as DACPAC publication does.
var migrationBatch = await Stage(Header + "\n" + Row("MIG", "MIG", "2020/01/01", rule: ""), july);
await imports.PublishAsync(migrationBatch.ImportBatchId);
await sql.ExecuteAsync("CREATE TABLE hr.Company(CompanyId int PRIMARY KEY,Code nvarchar(30),Name nvarchar(200)); INSERT hr.Company VALUES(1,'EXAMPLE','Synthetic Company'); CREATE TABLE hr.EmploymentType(EmploymentTypeId int PRIMARY KEY,Code nvarchar(30),Name nvarchar(200)); INSERT hr.EmploymentType VALUES(1,@code,'Legacy learner');", new { code = "LEG" + tag });
await sql.ExecuteAsync("ALTER TABLE hr.EmployeeSnapshot ADD EmploymentTypeId int NULL");
await sql.ExecuteAsync("ALTER TABLE hr.EmployeeSnapshot ADD CONSTRAINT FK_EmployeeSnapshot_6 FOREIGN KEY(EmploymentTypeId) REFERENCES hr.EmploymentType(EmploymentTypeId); UPDATE hr.EmployeeSnapshot SET EmploymentTypeId=1 WHERE SourceBatchId=@batch", new { batch = migrationBatch.ImportBatchId });
foreach (var table in new[] { "Employment", "CompanyRule", "Department", "CostCentre", "JobTitle", "Position", "RemunerationDefinition" })
{
    var constraint = "UQ_" + table + "_0";
    await sql.ExecuteAsync($"ALTER TABLE hr.[{table}] ADD CompanyId int NULL");
    await sql.ExecuteAsync($"UPDATE hr.[{table}] SET CompanyId=1; ALTER TABLE hr.[{table}] ALTER COLUMN CompanyId int NOT NULL; ALTER TABLE hr.[{table}] ADD CONSTRAINT FK_Legacy_{table} FOREIGN KEY(CompanyId) REFERENCES hr.Company(CompanyId); ALTER TABLE hr.[{table}] DROP CONSTRAINT [{constraint}]; ALTER TABLE hr.[{table}] ADD CONSTRAINT [{constraint}] UNIQUE(CompanyId," + (table == "Employment" ? "EmployeeCode,DateEngaged" : "Code") + ");");
}
await sql.ExecuteAsync("ALTER TABLE hr.EmployeeStatus DROP CONSTRAINT CK_EmployeeStatus_Canonical; INSERT hr.EmployeeStatus(Code,Name) VALUES('N','New'); UPDATE hr.EmployeeSnapshot SET EmployeeStatusId=(SELECT EmployeeStatusId FROM hr.EmployeeStatus WHERE Code='N') WHERE SourceBatchId=@id", new { id = migrationBatch.ImportBatchId });
await sql.ExecuteAsync("UPDATE hr.EmployeeSnapshot SET TerminationDate='20261231',PlannedEndDate=NULL WHERE SourceBatchId=@id; UPDATE e SET TerminationDate='20261231',PlannedEndDate=NULL FROM hr.Employment e JOIN hr.EmployeeSnapshot s ON s.EmploymentId=e.EmploymentId WHERE s.SourceBatchId=@id", new { id = migrationBatch.ImportBatchId });
var beforeMigrationPeople = await People();
var beforeMigrationSnapshots = await Snapshots();
var rawBefore = await sql.ExecuteScalarAsync<string>("SELECT RawDataJson FROM hr.EmployeeImportRow WHERE ImportBatchId=@id", new { id = migrationBatch.ImportBatchId });
const string KeysSql = "SELECT (SELECT PersonId FROM hr.Person ORDER BY PersonId FOR JSON PATH) People, (SELECT EmploymentId,PersonId,EmployeeCode,DateEngaged FROM hr.Employment ORDER BY EmploymentId FOR JSON PATH) Employments, (SELECT SnapshotId,EmploymentId,SnapshotDate,SourceBatchId FROM hr.EmployeeSnapshot ORDER BY SnapshotId FOR JSON PATH) Snapshots FOR JSON PATH";
var keysBefore = await sql.ExecuteScalarAsync<string>(KeysSql);
var migration = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "SingleCompanyMigration.sql"));
await sql.ExecuteAsync("INSERT hr.Company VALUES(2,'OTHER','Second synthetic company')");
await Rejected(() => sql.ExecuteAsync(migration, commandTimeout: 120), "multiple companies", "Multi-company data blocks the conversion without committing schema changes");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('hr.Employment') AND name='CompanyId'") == 1 && await sql.ExecuteScalarAsync<string>(KeysSql) == keysBefore,
    "A rejected migration leaves legacy columns and all employee/snapshot keys intact");
await sql.ExecuteAsync("DELETE hr.Company WHERE CompanyId=2");
await sql.ExecuteAsync(migration, commandTimeout: 120);
await sql.ExecuteAsync("ALTER TABLE hr.EmployeeStatus ADD CONSTRAINT CK_EmployeeStatus_Canonical CHECK(Code IN ('A','T') AND ((Code='A' AND Name='Active') OR (Code='T' AND Name='Terminated')))");
await sql.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "PostDeployment.sql")), commandTimeout: 120);
Check(await People() == beforeMigrationPeople && await Snapshots() == beforeMigrationSnapshots && await sql.ExecuteScalarAsync<string>(KeysSql) == keysBefore && await sql.ExecuteScalarAsync<string>("SELECT RawDataJson FROM hr.EmployeeImportRow WHERE ImportBatchId=@id", new
{
    id = migrationBatch.ImportBatchId
}) == rawBefore,
    "Single-company migration preserves people, snapshot dates/counts and raw source evidence");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot s JOIN hr.CompanyRule cr ON cr.CompanyRuleId=s.CompanyRuleId WHERE s.SourceBatchId=@id AND cr.Code=@code", new
{
    id = migrationBatch.ImportBatchId,
    code = "LEG" + tag
}) == 1,
    "A legacy Employment Type assignment is copied to Company Rule when no rule existed");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeStatus WHERE Code NOT IN ('A','T')") == 0
    && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID('hr') AND name IN ('Company','EmploymentType')") == 0,
    "Migration removes redundant company/type tables and normalizes stored New snapshots to Active");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot s JOIN hr.Employment e ON e.EmploymentId=s.EmploymentId WHERE s.SourceBatchId=@id AND s.TerminationDate IS NULL AND s.PlannedEndDate='20261231' AND e.TerminationDate IS NULL AND e.PlannedEndDate='20261231'", new
{
    id = migrationBatch.ImportBatchId
}) == 1,
    "A legacy New contract end becomes planned without closing its Active engagement");
await sql.ExecuteAsync(migration, commandTimeout: 120);
Check(await Snapshots() == beforeMigrationSnapshots, "The one-time migration safely returns when already applied");
Console.WriteLine("Single-company database behaviour checks completed in the disposable database.");
return 0;
