using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClassLibrary.DataAccess;
using ClassLibrary.ImportAndStaging.Data;
using ClassLibrary.ImportAndStaging.Services;
using ClassLibrary.ImportAndStaging.Models;
using ClassLibrary.PeoplAndEmployment.Data;
using ClassLibrary.PeoplAndEmployment.Models;
using Dapper;
using Microsoft.Data.SqlClient;

// Opt-in runtime checks. Never use the development, Identity or production database.
var setting = Environment.GetEnvironmentVariable("HR_TEST_CONNECTION");
if (string.IsNullOrWhiteSpace(setting) || !new SqlConnectionStringBuilder(setting).InitialCatalog.StartsWith("HrDashboardTests_", StringComparison.Ordinal))
{
    Console.Error.WriteLine("Set HR_TEST_CONNECTION to a disposable database named HrDashboardTests_<suffix> after publishing the SQL project.");
    return 2;
}
var factory = new SqlConnectionFactory(setting);
var imports = new EmployeeImportRepository(factory);
var employees = new EmployeeRepository(factory);
var reader = new EmployeeCsvReader();
await using var sql = await factory.OpenAsync();
var tag = Guid.NewGuid().ToString("N")[..12];
var company = "CHECK" + tag;
var companyName = "Check Company " + tag;
var id1 = "PERSON-A-" + tag;
var id2 = "PERSON-B-" + tag;
var header = "Employee Code,First Name,Last Name,Date Engaged,Company,Employee Status,ID Number,Termination Date,Termination Reason,Job Title,DEPARTMENT - Department,Employment Type";
var rows = $"C001,Alex{tag},Example,01/01/2020,{company} - {companyName},T - Terminated,{id1},31/12/2025,END - Ended,A001 - Administrator,OPS - Operations,CON - Contract\n" +
           $"C002,Alex{tag},Example,01/02/2026,{company} - {companyName},A - Active,{id1},,,A001 - Administrator,OPS - Operations,PERM - Permanent\n" +
           $"C001,Jordan{tag},Sample,01/03/2026,{company} - {companyName},A - Active,{id2},,,A001 - Administrator,OPS - Operations,CON - Contract";
var firstDate = new DateTime(2026, 7, 31);
async Task<ClassLibrary.ImportAndStaging.Models.ImportBatch> Stage(string contents, DateTime date)
{
    var preview = reader.Read(contents, date);
    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(contents)));
    return await imports.StageAsync("database-check.csv", hash, date, "database-checks", preview);
}
async Task<int> EngagementCount() => await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Employment e JOIN hr.Company c ON c.CompanyId=e.CompanyId WHERE c.Code=@company", new { company });
async Task<int> SnapshotCount() => await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot s JOIN hr.Employment e ON e.EmploymentId=s.EmploymentId JOIN hr.Company c ON c.CompanyId=e.CompanyId WHERE c.Code=@company", new { company });
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}
async Task Rejected(long batchId, string expectedReason, string message)
{
    try { await imports.PublishAsync(batchId); }
    catch (SqlException ex) when (ex.Number == 50001 && ex.Message.Contains(expectedReason, StringComparison.OrdinalIgnoreCase)) { Console.WriteLine("PASS " + message); return; }
    throw new InvalidOperationException(message);
}
var first = await Stage(header + "\n" + rows, firstDate);
Check(first.Status == "Staged", "Valid employee file stages successfully");
var stagedSummary = await imports.GetBatchAsync(first.ImportBatchId);
Check(stagedSummary is { RowCount: 3, ValidRowCount: 3, IssueCount: 0 }, "Batch review summarises validated employee records");
var previewRows = await imports.GetRowsAsync(first.ImportBatchId, 0, 50, "Valid");
Check(previewRows.Count == 3 && previewRows[0].SourceRowNumber == 2, "Batch preview returns source rows in order");
Check((await imports.GetRowsAsync(first.ImportBatchId, 1, 1)).Count == 1, "Batch preview supports paging");
await imports.PublishAsync(first.ImportBatchId);
Check((await imports.GetBatchAsync(first.ImportBatchId))?.PublishedRowCount == 3, "Published batch review shows published records");
Check(await EngagementCount() == 3, "New codes create separate engagements and recycled codes do not collapse them");
var people = await sql.ExecuteScalarAsync<int>("SELECT COUNT(DISTINCT e.PersonId) FROM hr.Employment e JOIN hr.Company c ON c.CompanyId=e.CompanyId WHERE c.Code=@company", new { company });
Check(people == 2, "Re-employed person keeps one PersonId while the recycled-code holder has a different PersonId");
Check(await SnapshotCount() == 3, "Baseline contains one snapshot per engagement");
var duplicate = await Stage(header + "\n" + rows, firstDate);
Check(duplicate.ImportBatchId == first.ImportBatchId, "Exact file/date reimport returns the original batch");
await imports.PublishAsync(duplicate.ImportBatchId);
Check(await EngagementCount() == 3 && await SnapshotCount() == 3, "Republishing creates no duplicate engagements or snapshots");
var laterRows = rows.Replace($"C002,Alex{tag},Example,01/02/2026,{company} - {companyName},A - Active,{id1},,,A001 - Administrator", $"C002,Alex{tag},Example,01/02/2026,{company} - {companyName},A - Active,{id1},,,M001 - Manager");
var later = await Stage(header + "\n" + laterRows, firstDate.AddMonths(1));
await imports.PublishAsync(later.ImportBatchId);
var employmentId = await sql.ExecuteScalarAsync<long>("SELECT e.EmploymentId FROM hr.Employment e JOIN hr.Company c ON c.CompanyId=e.CompanyId WHERE c.Code=@company AND e.EmployeeCode='C002'", new { company });
var overview = await employees.GetOverviewAsync(employmentId);
Check(overview is { Engagements.Count: 2, History.Count: 2 }, "Overview links both engagements and retains both snapshots");
Check(overview!.Changes.Any(c => c.FieldName == "Job title" && c.OldValue == "Administrator" && c.NewValue == "Manager" && !c.IsConfirmed && c.EffectiveDate is null), "Job-title change has readable values and is not labelled a confirmed promotion");
var list = await employees.GetAsync(firstDate, "Alex" + tag);
var asOfRecords = list.Where(e => e.CompanyName == companyName).ToArray();
Check(asOfRecords.Length == 2 && asOfRecords.Any(e => e.EmploymentId == employmentId) && asOfRecords.All(e => e.JobTitleName == "Administrator"), "As-of query returns both engagements using the earlier job title");
var beforePeople = await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Person");
var overlap = header + $"\nC001,Another,Person,01/10/2026,{company} - {companyName},A - Active,PERSON-C-{tag},,,A001 - Administrator,OPS - Operations,CON - Contract";
var bad = await Stage(overlap, new DateTime(2026, 10, 31));
await Rejected(bad.ImportBatchId, "overlaps an existing engagement", "Overlapping recycled code is rejected");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Person") == beforePeople && await EngagementCount() == 3, "Failed publication rolls back newly inserted people and engagements");
var correction = await Stage(header + "\n" + laterRows.Replace("Alex", "Changed"), firstDate.AddMonths(1));
await Rejected(correction.ImportBatchId, "already has a snapshot for that date", "Different file cannot silently replace an existing same-date snapshot");
Check(await sql.ExecuteScalarAsync<string>("SELECT FirstName FROM hr.Person WHERE NationalId=@id1", new { id1 }) == "Alex" + tag && await SnapshotCount() == 6, "Rejected correction rolls back personal details and preserves all snapshots");
var older = await Stage(header + "\n" + rows, firstDate.AddDays(-1));
await Rejected(older.ImportBatchId, "older export cannot overwrite", "Older export cannot overwrite newer history");
var invalid = await Stage(header + $"\nBAD,Missing,Identity,01/01/2026,{company} - {companyName},A - Active,,,,A001 - Administrator,OPS - Operations,CON - Contract", firstDate);
Check(invalid.Status == "Review" && (await imports.GetIssuesAsync(invalid.ImportBatchId)).Count > 0, "Invalid source rows remain staged with review issues");
await Rejected(invalid.ImportBatchId, "Resolve the source validation errors", "Validation errors block publication");
var dashboard = await imports.GetDashboardAsync();
Check(dashboard.EmployeeRecords >= 3 && dashboard.PublishedImports >= 2, "Workspace totals reflect persisted records and imports");
Check((await imports.GetBatchAsync(invalid.ImportBatchId)) is { InvalidRowCount: 1, IssueCount: > 0 }, "Invalid batch review reports blocked rows and issues");

// Simulate the earlier parser rejecting yyyy/MM/dd, then revalidate the exact
// same bytes after upgrading. No private export is used in these fixtures.
EmployeeImportPreview LegacyDateResult(EmployeeImportPreview current)
{
    var source = current.Rows.Single();
    var record = JsonSerializer.Deserialize<EmployeeImportRecord>(source.NormalizedDataJson)!;
    record.DateEngaged = null;
    return new([source with { NormalizedDataJson = JsonSerializer.Serialize(record), ValidationStatus = "Invalid" }],
        [..current.Issues,
            new() { SourceRowNumber = 2, SourceField = "Date Engaged", RuleCode = "InvalidDate", Message = "Legacy date format issue", Severity = "Error" },
            new() { SourceRowNumber = 2, SourceField = "Date Engaged", RuleCode = "Required", Message = "Legacy duplicate required issue", Severity = "Error" }]);
}
var yearFirstCsv = header + $"\nDATE01,YearFirst,Example,2026/07/01,{company} - {companyName},A - Active,YEAR-ID-{tag},,,A001 - Administrator,OPS - Operations,CON - Contract";
var currentDates = reader.Read(yearFirstCsv, firstDate);
var dateHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(yearFirstCsv)));
var legacy = await imports.StageAsync("year-first.csv", dateHash, firstDate, "database-checks", LegacyDateResult(currentDates));
var sourceRowId = await sql.ExecuteScalarAsync<long>("SELECT StagingRowId FROM hr.EmployeeImportRow WHERE ImportBatchId=@id", new { id = legacy.ImportBatchId });
Check(legacy.Status == "Review" && (await imports.GetIssuesAsync(legacy.ImportBatchId)).Count == 2, "Earlier date-format failure remains an unpublished review batch");
var revalidated = await imports.StageAsync("year-first.csv", dateHash, firstDate, "database-checks", currentDates);
Check(revalidated.ImportBatchId == legacy.ImportBatchId && revalidated.Status == "Staged" && (await imports.GetIssuesAsync(legacy.ImportBatchId)).Count == 0, "Same file revalidation clears obsolete date errors without creating another batch");
Check(await sql.ExecuteScalarAsync<long>("SELECT StagingRowId FROM hr.EmployeeImportRow WHERE ImportBatchId=@id AND RawDataJson=@raw", new { id = legacy.ImportBatchId, raw = currentDates.Rows[0].RawDataJson }) == sourceRowId
    && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.ImportIssue WHERE ImportBatchId=@id AND ResolvedOn IS NOT NULL", new { id = legacy.ImportBatchId }) == 2,
    "Revalidation preserves the original source row and earlier issue history");
await imports.PublishAsync(revalidated.ImportBatchId);
await imports.StageAsync("year-first.csv", dateHash, firstDate, "database-checks", LegacyDateResult(currentDates));
Check((await imports.GetBatchAsync(revalidated.ImportBatchId)) is { Status: "Published", PublishedRowCount: 1, IssueCount: 0 }, "Revalidation never changes published rows even if another parser supplies different results");

var partialCsv = yearFirstCsv.Replace("DATE01", "DATE02").Replace("YEAR-ID-" + tag, "");
var partialDates = reader.Read(partialCsv, firstDate);
var partialHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(partialCsv)));
var partial = await imports.StageAsync("remaining-issue.csv", partialHash, firstDate, "database-checks", LegacyDateResult(partialDates));
var revisedPartial = await imports.StageAsync("remaining-issue.csv", partialHash, firstDate, "database-checks", partialDates);
var remaining = await imports.GetIssuesAsync(partial.ImportBatchId);
Check(revisedPartial.Status == "Review" && remaining.Count == 1 && remaining[0].RuleCode == "MissingIdentity", "Revalidation removes obsolete date errors while preserving other publication blockers");
var issueCount = await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.ImportIssue WHERE ImportBatchId=@id", new { id = partial.ImportBatchId });
await imports.StageAsync("remaining-issue.csv", partialHash, firstDate, "database-checks", partialDates);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.ImportIssue WHERE ImportBatchId=@id", new { id = partial.ImportBatchId }) == issueCount, "Identical review results do not duplicate validation history");
try
{
    var tampered = partialDates.Rows[0] with { RawDataJson = partialDates.Rows[0].RawDataJson.Replace("YearFirst", "Changed") };
    await imports.StageAsync("remaining-issue.csv", partialHash, firstDate, "database-checks", new([tampered], partialDates.Issues));
    throw new InvalidOperationException("A revalidation changed the original source rows.");
}
catch (SqlException ex) when (ex.Number == 50001 && ex.Message.Contains("retain the original unpublished source rows", StringComparison.Ordinal))
{
    Check((await imports.GetIssuesAsync(partial.ImportBatchId)).Count == 1, "Changed raw rows cannot replace a review batch under the same file hash");
}
// HR supplies planned contract ends while status remains Active. Unused identity
// fields contain N/A; these values must never be stored as person match keys.
var planHeader = header + ",Passport No,Passport Country Code";
var planId = "PLAN-ID-" + tag;
var planPassport = "PLAN-PASS-" + tag;
var planRow = $"CON01,Plan{tag},Example,2026/07/01,{company} - {companyName},A - Active,{planId},2026/09/30,END - Contract end,A001 - Administrator,OPS - Operations,CON - Contract,N/A,N/A";
var passportRow = $"PASS01,Plan{tag},Passport,2026/07/01,{company} - {companyName},A - Active,N/A,2026/09/30,END - Contract end,A001 - Administrator,OPS - Operations,CON - Contract,{planPassport},ZA";
var planned = await Stage(planHeader + "\n" + planRow + "\n" + passportRow, firstDate);
await imports.PublishAsync(planned.ImportBatchId);
Check((await imports.GetBatchAsync(planned.ImportBatchId))?.PublishedRowCount == 2, "Active employees with planned end dates and unused N/A identities publish successfully");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Person WHERE NationalId=@planId AND PassportNumber IS NULL AND PassportCountryCode IS NULL", new { planId }) == 1,
    "An ID-based person never stores unused passport N/A as a match key");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Person WHERE PassportNumber=@planPassport AND PassportCountryCode='ZA' AND NationalId IS NULL", new { planPassport }) == 1,
    "A passport-based person never stores unused ID N/A as a match key");
var planRecords = (await employees.GetAsync(firstDate, "Plan" + tag)).Where(e => e.CompanyName == companyName).ToArray();
Check(planRecords.Length == 2 && planRecords.All(e => e.StatusName == "Active" && e.PlannedEndDate == new DateTime(2026, 9, 30) && e.TerminationDate is null),
    "As-of records retain Active status with planned dates and no actual termination");
var earlyRecycle = header + $"\nCON01,Another,Holder,2026/10/01,{company} - {companyName},A - Active,EARLY-{tag},,,A001 - Administrator,OPS - Operations,CON - Contract";
var early = await Stage(earlyRecycle, new DateTime(2026, 10, 31));
await Rejected(early.ImportBatchId, "overlaps an existing engagement", "A planned end does not release an active employee code for recycling");
var renewal = await Stage(planHeader + "\n" + planRow.Replace("2026/09/30", "2026/11/30"), firstDate.AddMonths(1));
await imports.PublishAsync(renewal.ImportBatchId);
var planEmploymentId = planRecords.Single(e => e.EmployeeCode == "CON01").EmploymentId;
var renewed = await employees.GetOverviewAsync(planEmploymentId);
Check(renewed is { History.Count: 2 } && renewed.Employee.PlannedEndDate == new DateTime(2026, 11, 30)
    && renewed.Changes.Any(c => c.FieldName == "Planned end date" && c.OldValue == "2026-09-30" && c.NewValue == "2026-11-30"),
    "An extended planned end has its own readable change and retains both snapshots");
var terminatedPlan = await Stage(planHeader + "\n" + planRow.Replace("A - Active", "T - Terminated").Replace("2026/09/30", "2026/11/30"), new DateTime(2026, 11, 30));
await imports.PublishAsync(terminatedPlan.ImportBatchId);
var ended = await employees.GetOverviewAsync(planEmploymentId);
Check(ended is { History.Count: 3 } && ended.Employee.StatusName == "Terminated" && ended.Employee.PlannedEndDate is null
    && ended.Employee.TerminationDate == new DateTime(2026, 11, 30), "A subsequent Sage termination records the actual end and preserves earlier planned history");
Check((await employees.GetAsync(firstDate, "Plan" + tag)).Any(e => e.EmploymentId == planEmploymentId && e.StatusName == "Active"
    && e.PlannedEndDate == new DateTime(2026, 9, 30) && e.TerminationDate is null), "Earlier as-of reporting keeps the original active planned-end snapshot after termination");
// ESS_APPR approvers are the only HR-approved missing-document exception.
var approverHeader = header + ",Company Rule";
var approverCells = new[] { "CNS01", "Approver" + tag, "Example", "2026/07/01", company + " - " + companyName,
    "A - Active", "N/A", "", "", "A001 - Administrator", "OPS - Operations", "", "4 - ESS_APPR - ESS Approvers" };
var approverCsv = approverHeader + "\n" + string.Join(',', approverCells);
var approverPreview = reader.Read(approverCsv, firstDate);
var approverHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(approverCsv)));
var oldApproverPreview = new EmployeeImportPreview([approverPreview.Rows[0] with { ValidationStatus = "Invalid" }],
    [new() { SourceRowNumber = 2, SourceField = "ID Number", RuleCode = "MissingIdentity", Message = "Earlier missing identity rule", Severity = "Error" }]);
var oldApprover = await imports.StageAsync("approver.csv", approverHash, firstDate, "database-checks", oldApproverPreview);
var approver = await Stage(approverCsv, firstDate);
Check(approver.ImportBatchId == oldApprover.ImportBatchId && approver.Status == "Staged", "An existing ESS approver review batch revalidates under the approved identity exception");
await imports.PublishAsync(approver.ImportBatchId);
var approverPerson = await sql.ExecuteScalarAsync<long>("SELECT e.PersonId FROM hr.Employment e JOIN hr.Company c ON c.CompanyId=e.CompanyId WHERE c.Code=@company AND e.EmployeeCode='CNS01'", new { company });
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Person WHERE PersonId=@approverPerson AND NationalId IS NULL AND PassportNumber IS NULL", new { approverPerson }) == 1,
    "A document-free ESS approver receives an internal PersonId without an invented identity");
var approverLater = await Stage(approverCsv, firstDate.AddMonths(1));
await imports.PublishAsync(approverLater.ImportBatchId);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Employment e JOIN hr.Company c ON c.CompanyId=e.CompanyId WHERE c.Code=@company AND e.EmployeeCode='CNS01' AND e.PersonId=@approverPerson", new { company, approverPerson }) == 1,
    "Repeated document-free approver exports reuse the same person and engagement");
var anotherApprover = await Stage(approverCsv.Replace("CNS01", "CNS02"), firstDate.AddMonths(1));
await imports.PublishAsync(anotherApprover.ImportBatchId);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(DISTINCT e.PersonId) FROM hr.Employment e JOIN hr.Company c ON c.CompanyId=e.CompanyId WHERE c.Code=@company AND e.EmployeeCode IN ('CNS01','CNS02')", new { company }) == 2,
    "Identical names on different undocumented approver engagements do not merge people");
var ordinaryMissingCsv = approverCsv.Replace("CNS01", "CNSBAD").Replace("4 - ESS_APPR - ESS Approvers", "1 - MP - Monthly Permanent");
var ordinaryMissing = reader.Read(ordinaryMissingCsv, firstDate);
var forgedValid = new EmployeeImportPreview([ordinaryMissing.Rows[0] with { ValidationStatus = "Valid" }], []);
var ordinaryBatch = await imports.StageAsync("ordinary-no-id.csv", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ordinaryMissingCsv))), firstDate, "database-checks", forgedValid);
await Rejected(ordinaryBatch.ImportBatchId, "no reliable person identifier", "SQL publication enforces the missing-ID exception even if client validation is bypassed");
var noCountryPassportCsv = approverHeader + ",Passport No\n" + string.Join(',', approverCells).Replace("CNS01", "CNSPASS") + ",NO-COUNTRY-" + tag;
var passportBatch = await Stage(noCountryPassportCsv, firstDate);
await imports.PublishAsync(passportBatch.ImportBatchId);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Person WHERE PassportNumber=@number AND PassportCountryCode IS NULL", new { number = "NO-COUNTRY-" + tag }) == 1,
    "An HR-validated approver passport publishes without an issuing country");
var verifiedApprover = await Stage(approverCsv.Replace(",N/A,", ",VERIFIED-" + tag + ","), new DateTime(2026, 9, 15));
await imports.PublishAsync(verifiedApprover.ImportBatchId);
Check(await sql.ExecuteScalarAsync<string>("SELECT NationalId FROM hr.Person WHERE PersonId=@approverPerson", new { approverPerson }) == "VERIFIED-" + tag,
    "A later verified identifier enriches the same ESS approver person for that engagement");
var endedApproverCells = (string[])approverCells.Clone(); endedApproverCells[5] = "T - Terminated"; endedApproverCells[7] = "2026/09/30";
var endedApprover = await Stage(approverHeader + "\n" + string.Join(',', endedApproverCells), new DateTime(2026, 9, 30));
await imports.PublishAsync(endedApprover.ImportBatchId);
var recycledApproverCells = (string[])approverCells.Clone(); recycledApproverCells[3] = "2026/10/01";
var recycledApprover = await Stage(approverHeader + "\n" + string.Join(',', recycledApproverCells), new DateTime(2026, 10, 31));
await imports.PublishAsync(recycledApprover.ImportBatchId);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(DISTINCT e.PersonId) FROM hr.Employment e JOIN hr.Company c ON c.CompanyId=e.CompanyId WHERE c.Code=@company AND e.EmployeeCode='CNS01'", new { company }) == 2,
    "A recycled undocumented approver code gets a separate PersonId for its new engagement");
// Historical files can lack identity/name/attribute columns. Bind only an exact
// already identified engagement, without rewriting current person/employment data.
var historicalCompany = "HIST" + tag;
var historicalCompanyCell = historicalCompany + " - Historical test company";
var historicalId = "HIST-ID-" + tag;
var currentMonth = new DateTime(2026, 11, 30);
var historyBaseline = header + $"\nH001,Current{tag},Name,2020/01/01,{historicalCompanyCell},A - Active,{historicalId},2026/12/31,END - Planned,JH{tag} - Current Manager,EXEC - Executive,PERM - Permanent" +
    $"\nH002,Second{tag},Name,2020/03/01,{historicalCompanyCell},T - Terminated,HIST-OTHER-{tag},2026/11/15,END - Ended,JH{tag} - Current Manager,OPS - Operations,PERM - Permanent";
var currentBaseline = await Stage(historyBaseline, currentMonth);
await imports.PublishAsync(currentBaseline.ImportBatchId);
var historicalEmployment = await sql.ExecuteScalarAsync<long>("SELECT e.EmploymentId FROM hr.Employment e JOIN hr.Company c ON c.CompanyId=e.CompanyId WHERE c.Code=@historicalCompany AND e.EmployeeCode='H001'", new { historicalCompany });
async Task<ImportBatch> Historical(string csv, DateTime date)
    => await imports.StageAsync("historical-check.csv", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(csv))), date, "database-checks", reader.Read(csv, date, isHistorical: true), isHistorical: true);
var oldHeader = "Employee Code,Company,Date Engaged,Employee Status,First Name,Last Name,DEPARTMENT - Department";
var septemberCsv = oldHeader + $"\nH001,{historicalCompanyCell},2020/01/01,A - Active,Former,OlderName,RET - Retail\nH002,{historicalCompanyCell},2020/03/01,A - Active,Former,OtherName,OPS - Old Operations";
var failedOldMode = await Stage(septemberCsv, new DateTime(2026, 9, 30));
var september = await Historical(septemberCsv, new DateTime(2026, 9, 30));
Check(failedOldMode.Status == "Review" && september.Status == "Staged" && september.ImportBatchId == failedOldMode.ImportBatchId
    && (await imports.GetBatchAsync(september.ImportBatchId))?.IsHistorical == true, "An older missing-ID file can be explicitly revalidated as a historical snapshot in the same batch");
await imports.PublishAsync(september.ImportBatchId);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Employment e JOIN hr.Person p ON p.PersonId=e.PersonId WHERE e.EmploymentId=@historicalEmployment AND p.NationalId=@historicalId AND p.FirstName=@currentName AND e.TerminationDate IS NULL AND e.PlannedEndDate='20261231'", new { historicalEmployment, historicalId, currentName = "Current" + tag }) == 1,
    "Historical backfill preserves the identified person and latest engagement end details");
var oldMinimalHeader = "Employee Code,Company,Date Engaged,Employee Status";
var octoberCsv = oldMinimalHeader + $"\nH001,{historicalCompanyCell},2020/01/01,A - Active\nH002,{historicalCompanyCell},2020/03/01,A - Active";
var october = await Historical(octoberCsv, new DateTime(2026, 10, 31));
await imports.PublishAsync(october.ImportBatchId);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot WHERE EmploymentId=@historicalEmployment AND SnapshotDate='20261031' AND DepartmentId IS NULL AND JobTitleId IS NULL AND EmploymentTypeId IS NULL", new { historicalEmployment }) == 1,
    "Missing historical columns remain unknown rather than being filled from today's employee data");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeImportRow WHERE ImportBatchId=@id AND JSON_VALUE(NormalizedDataJson,'$.NationalId') IS NULL AND JSON_VALUE(RawDataJson,'$.\"ID Number\"') IS NULL", new { id = october.ImportBatchId }) == 2,
    "Historical rows retain their original missing-ID source shape without fabricated identities");
var currentOverview = await employees.GetOverviewAsync(historicalEmployment);
Check(currentOverview is { History.Count: 3 } && currentOverview.Employee.SnapshotDate == currentMonth && currentOverview.Employee.DepartmentName == "Executive",
    "The latest employee view remains current after inserting older snapshots");
Check(await sql.ExecuteScalarAsync<int>("WITH pairs AS (SELECT SnapshotId,LAG(SnapshotId) OVER (ORDER BY SnapshotDate) PreviousId FROM hr.EmployeeSnapshot WHERE EmploymentId=@historicalEmployment) SELECT COUNT(*) FROM hr.EmploymentChange c JOIN pairs p ON p.SnapshotId=c.NewSnapshotId WHERE c.EmploymentId=@historicalEmployment AND c.PreviousSnapshotId<>p.PreviousId", new { historicalEmployment }) == 0,
    "Backfill between two snapshots repairs unconfirmed changes to compare adjacent dates");
var monthCounts = await employees.GetMonthlyCountsAsync(currentMonth, historicalCompany);
Check(monthCounts.Count == 2 && monthCounts[0].ActivePeople == 2 && monthCounts[1].ActivePeople == 1
    && monthCounts[0].SnapshotDate == new DateTime(2026, 10, 31) && monthCounts[1].SnapshotDate == currentMonth,
    "Monthly comparison uses each month's frozen status instead of today's status");
Check((await employees.GetMonthlyCountsAsync(new DateTime(2026, 8, 1), historicalCompany)).All(m => m.SnapshotDate is null && m.ActivePeople is null),
    "Months without imported snapshots are unavailable and are not reported as zero");
var repeatHistorical = await Historical(octoberCsv, new DateTime(2026, 10, 31));
await imports.PublishAsync(repeatHistorical.ImportBatchId);
Check(repeatHistorical.ImportBatchId == october.ImportBatchId && (await employees.GetOverviewAsync(historicalEmployment))?.History.Count == 3,
    "Repeating a historical file creates no duplicate snapshot");
var unknownHistorical = await Historical(oldMinimalHeader + $"\nUNKNOWN,{historicalCompanyCell},2020/01/01,A - Active", new DateTime(2026, 8, 31));
await Rejected(unknownHistorical.ImportBatchId, "no existing company/code/engagement-date match", "Unknown historical bindings block publication rather than creating an unidentified person");
var conflictHistorical = await Historical(oldMinimalHeader + $",ID Number\nH001,{historicalCompanyCell},2020/01/01,A - Active,WRONG-{tag}", new DateTime(2026, 8, 31));
await Rejected(conflictHistorical.ImportBatchId, "identity details conflict", "Supplied historical identities cannot conflict with the bound person");
var sameDateHistorical = await Historical(oldMinimalHeader + $"\nH001,{historicalCompanyCell},2020/01/01,T - Terminated", new DateTime(2026, 10, 31));
await Rejected(sameDateHistorical.ImportBatchId, "already has a snapshot for that date", "Historical mode cannot silently replace an existing same-date snapshot");
var confirmedTransferCsv = historyBaseline.Split('\n')[0] + ",Transfer Date\n" + historyBaseline.Split('\n')[1].Replace("EXEC - Executive", "NEW - New department") + ",2026/12/15";
var confirmedTransfer = await Stage(confirmedTransferCsv, new DateTime(2026, 12, 31));
await imports.PublishAsync(confirmedTransfer.ImportBatchId);
var beforeConfirmedBackfill = await Historical(oldMinimalHeader + $"\nH001,{historicalCompanyCell},2020/01/01,A - Active", new DateTime(2026, 12, 1));
await Rejected(beforeConfirmedBackfill.ImportBatchId, "confirmed movement comparison", "Backfill cannot rewrite a confirmed movement's predecessor without HR review");
Check((await employees.GetOverviewAsync(historicalEmployment)) is { History.Count: 4 }
    && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot WHERE EmploymentId=@historicalEmployment AND SnapshotDate='20261201'", new { historicalEmployment }) == 0,
    "Rejected confirmed-movement backfill rolls back the inserted historical snapshot");
var transferEdges = header + ",Transfer Date" +
    $"\nH003,Unknown{tag},Prior,2020/01/01,{historicalCompanyCell},A - Active,EDGE-UNKNOWN-{tag},,,JH{tag} - Current Manager,EXEC - Executive,PERM - Permanent,2026/11/15" +
    $"\nH004,Outside{tag},Interval,2020/01/01,{historicalCompanyCell},A - Active,EDGE-OUTSIDE-{tag},,,JH{tag} - Current Manager,EXEC - Executive,PERM - Permanent,2026/08/15";
var edges = await Stage(transferEdges, currentMonth);
await imports.PublishAsync(edges.ImportBatchId);
var missingPriorDepartment = await Historical(oldMinimalHeader + $"\nH003,{historicalCompanyCell},2020/01/01,A - Active", new DateTime(2026, 10, 31));
await imports.PublishAsync(missingPriorDepartment.ImportBatchId);
var outsideInterval = await Historical(oldMinimalHeader + $",DEPARTMENT - Department\nH004,{historicalCompanyCell},2020/01/01,A - Active,RET - Retail", new DateTime(2026, 10, 31));
await imports.PublishAsync(outsideInterval.ImportBatchId);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmploymentChange ch JOIN hr.Employment e ON e.EmploymentId=ch.EmploymentId JOIN hr.Company c ON c.CompanyId=e.CompanyId WHERE c.Code=@historicalCompany AND e.EmployeeCode IN ('H003','H004') AND ch.ChangedField='DepartmentId' AND ch.IsConfirmed=0 AND ch.EffectiveDate IS NULL", new { historicalCompany }) == 2,
    "Unknown historical departments and out-of-interval dates do not fabricate confirmed transfers");
// HR owns document validation. Store the passport text as supplied and permit a
// missing country in ordinary imports, reappointments and repeated exports.
var hrPassport = "000pA-12/34 " + tag;
var passportOnlyHeader = header + ",Passport No";
var passportOnlyRows = $"PPOLD,Passport{tag},Example,2020/01/01,{company} - {companyName},T - Terminated,N/A,2025/12/31,END - Ended,A001 - Administrator,OPS - Operations,CON - Contract,{hrPassport}\n" +
    $"PPNEW,Passport{tag},Example,2026/07/01,{company} - {companyName},A - Active,N/A,,,A001 - Administrator,OPS - Operations,CON - Contract,{hrPassport}";
var passportOnly = await Stage(passportOnlyHeader + "\n" + passportOnlyRows, firstDate);
await imports.PublishAsync(passportOnly.ImportBatchId);
Check(await sql.ExecuteScalarAsync<string>("SELECT PassportNumber FROM hr.Person WHERE PassportNumber=@hrPassport", new { hrPassport }) == hrPassport,
    "Ordinary HR passport-only imports preserve case, leading zeros, punctuation and internal spaces with no country");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(DISTINCT e.PersonId) FROM hr.Employment e JOIN hr.Company c ON c.CompanyId=e.CompanyId WHERE c.Code=@company AND e.EmployeeCode IN ('PPOLD','PPNEW')", new { company }) == 1,
    "A unique HR passport number links reappointments without requiring a country");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Person WHERE PassportNumber=@hrPassport AND PassportCountryCode IS NULL AND NationalId IS NULL", new { hrPassport }) == 1,
    "No issuing country or national ID is invented for a passport holder");
var laterPassport = await Stage(passportOnlyHeader + "\n" + passportOnlyRows, firstDate.AddMonths(1));
await imports.PublishAsync(laterPassport.ImportBatchId);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.Person WHERE PassportNumber=@hrPassport", new { hrPassport }) == 1,
    "Repeated passport-only exports reuse the same person");
var passportMetadata = await Stage(passportOnlyHeader + ",Passport Country Code\n" + passportOnlyRows.Replace("\n", ",south africa\n") + ",south africa", firstDate.AddMonths(2));
await imports.PublishAsync(passportMetadata.ImportBatchId);
Check(await sql.ExecuteScalarAsync<string>("SELECT PassportCountryCode FROM hr.Person WHERE PassportNumber=@hrPassport", new { hrPassport }) == "south africa",
    "Optional HR country text is retained without uppercasing or two-letter validation");
var conflictingDocuments = await Stage(passportOnlyHeader + $"\nPPCONFLICT,Another,Person,2026/07/01,{company} - {companyName},A - Active,{planId},,,A001 - Administrator,OPS - Operations,CON - Contract,{hrPassport}", firstDate);
await Rejected(conflictingDocuments.ImportBatchId, "ID and passport match different people", "Accepting HR passport text does not merge conflicting identified people");
var sharedPassport = "SHARED-" + tag;
var boundPerson = await sql.ExecuteScalarAsync<long>("INSERT hr.Person (PassportNumber,FirstName,LastName) OUTPUT inserted.PersonId VALUES (@sharedPassport,'AmbiguousOne','Example')", new { sharedPassport });
await sql.ExecuteAsync("INSERT hr.Person (PassportNumber,FirstName,LastName) VALUES (@sharedPassport,'AmbiguousTwo','Example')", new { sharedPassport });
var ambiguousPassport = await Stage(passportOnlyHeader + $"\nPPAMB,Another,Person,2020/01/01,{company} - {companyName},A - Active,N/A,,,A001 - Administrator,OPS - Operations,CON - Contract,{sharedPassport}", firstDate);
await Rejected(ambiguousPassport.ImportBatchId, "matches multiple people", "An ambiguous passport number requires a known person binding rather than an automatic merge");
await sql.ExecuteAsync("INSERT hr.Employment (PersonId,CompanyId,EmployeeCode,DateEngaged,CreatedBatchId) SELECT @boundPerson,CompanyId,'PPBOUND','20200101',@batch FROM hr.Company WHERE Code=@company", new { boundPerson, company, batch = first.ImportBatchId });
var boundPassport = await Stage(passportOnlyHeader + $"\nPPBOUND,Known,Person,2020/01/01,{company} - {companyName},A - Active,N/A,,,A001 - Administrator,OPS - Operations,CON - Contract,{sharedPassport}", firstDate);
await imports.PublishAsync(boundPassport.ImportBatchId);
Check(await sql.ExecuteScalarAsync<long>("SELECT e.PersonId FROM hr.EmployeeImportRow r JOIN hr.Employment e ON e.EmploymentId=r.ResolvedEmploymentId WHERE r.ImportBatchId=@batch", new { batch = boundPassport.ImportBatchId }) == boundPerson,
    "The exact existing engagement disambiguates an HR passport without a country requirement");
// Upgrade an existing Review batch without asking HR to alter or re-upload it.
// Execute the same post-deployment script packaged in both database projects.
EmployeeImportPreview LegacyPassportResult(EmployeeImportPreview current) => new(
    current.Rows.Select(r => r with { ValidationStatus = "Invalid" }).ToArray(),
    [..current.Issues, ..current.Rows.Where(r => JsonSerializer.Deserialize<EmployeeImportRecord>(r.NormalizedDataJson)!.PassportNumber is not null)
        .Select(r => new ImportIssue { SourceRowNumber = r.SourceRowNumber, SourceField = "Passport Country Code", RuleCode = "MissingPassportCountry", Message = "Retired country requirement", Severity = "Error" })]);
async Task<ImportBatch> StageOldPassport(string csv, EmployeeImportPreview preview) => await imports.StageAsync(
    "legacy-passports.csv", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(csv))), firstDate, "database-checks", preview);
var upgradeCsv = passportOnlyHeader + $"\nPPFIX,Accepted,Passport,2020/01/01,{company} - {companyName},A - Active,N/A,,,A001 - Administrator,OPS - Operations,CON - Contract,000pA-Fix/{tag}";
var upgradePreview = reader.Read(upgradeCsv, firstDate);
var upgradeBatch = await StageOldPassport(upgradeCsv, LegacyPassportResult(upgradePreview));
var originalStagingId = await sql.ExecuteScalarAsync<long>("SELECT StagingRowId FROM hr.EmployeeImportRow WHERE ImportBatchId=@id", new { id = upgradeBatch.ImportBatchId });
var mixedCsv = upgradeCsv.Replace("PPFIX", "PPMIX") + $"\nPPNOID,Missing,Identity,2020/01/01,{company} - {companyName},A - Active,N/A,,,A001 - Administrator,OPS - Operations,CON - Contract,N/A";
var mixedBatch = await StageOldPassport(mixedCsv, LegacyPassportResult(reader.Read(mixedCsv, firstDate)));
var blockedCsv = upgradeCsv.Replace("PPFIX", "PPBLOCK");
var blockedPreview = LegacyPassportResult(reader.Read(blockedCsv, firstDate));
var blockedBatch = await StageOldPassport(blockedCsv, new(blockedPreview.Rows, [..blockedPreview.Issues,
    new() { SourceRowNumber = null, SourceField = null, RuleCode = "OtherBatchRule", Message = "Independent batch error", Severity = "Error" }]));
var otherCsv = upgradeCsv.Replace("PPFIX", "PPOTHER");
var otherBatch = await StageOldPassport(otherCsv, LegacyPassportResult(reader.Read(otherCsv, firstDate)));
await sql.ExecuteAsync("UPDATE hr.ImportBatch SET SourceType='Hours' WHERE ImportBatchId=@id", new { id = otherBatch.ImportBatchId });
var publishedAuditId = await sql.ExecuteScalarAsync<long>("INSERT hr.ImportIssue (ImportBatchId,SourceRowNumber,SourceField,RuleCode,Message,Severity) OUTPUT inserted.ImportIssueId VALUES (@id,2,'Passport Country Code','MissingPassportCountry','Published audit finding','Error')", new { id = passportOnly.ImportBatchId });
var snapshotCountBeforeUpgrade = await SnapshotCount();
var upgradeScript = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "PostDeployment.sql"));
await sql.ExecuteAsync(upgradeScript);
Check((await imports.GetBatchAsync(upgradeBatch.ImportBatchId)) is { Status: "Staged", ValidRowCount: 1, InvalidRowCount: 0, IssueCount: 0 },
    "Database upgrade clears retired passport-country errors and makes the existing batch ready without re-upload");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeImportRow WHERE ImportBatchId=@id AND StagingRowId=@rowId AND RawDataJson=@raw AND NormalizedDataJson=@normalized AND ResolvedEmploymentId IS NULL", new { id = upgradeBatch.ImportBatchId, rowId = originalStagingId, raw = upgradePreview.Rows[0].RawDataJson, normalized = upgradePreview.Rows[0].NormalizedDataJson }) == 1,
    "Passport upgrade preserves source text, normalized values, staging IDs and unpublished bindings");
var resolvedAt = await sql.ExecuteScalarAsync<DateTime>("SELECT ResolvedOn FROM hr.ImportIssue WHERE ImportBatchId=@id AND RuleCode='MissingPassportCountry'", new { id = upgradeBatch.ImportBatchId });
Check((await imports.GetBatchAsync(mixedBatch.ImportBatchId)) is { Status: "Review", ValidRowCount: 1, InvalidRowCount: 1, IssueCount: 1 }
    && (await imports.GetIssuesAsync(mixedBatch.ImportBatchId)).Single().RuleCode == "MissingIdentity",
    "Passport upgrade leaves unrelated identity issues blocking their rows and batch");
Check((await imports.GetBatchAsync(blockedBatch.ImportBatchId)) is { Status: "Review", InvalidRowCount: 1, IssueCount: 1 },
    "Passport upgrade retains batch-level blockers rather than releasing affected rows");
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.ImportIssue WHERE ImportBatchId=@id AND ResolvedOn IS NULL", new { id = otherBatch.ImportBatchId }) == 1
    && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.ImportIssue WHERE ImportIssueId=@publishedAuditId AND ResolvedOn IS NULL", new { publishedAuditId }) == 1
    && await SnapshotCount() == snapshotCountBeforeUpgrade,
    "Passport upgrade does not touch other source types, published audit findings or employee snapshots");
await sql.ExecuteAsync(upgradeScript);
Check(await sql.ExecuteScalarAsync<DateTime>("SELECT ResolvedOn FROM hr.ImportIssue WHERE ImportBatchId=@id AND RuleCode='MissingPassportCountry'", new { id = upgradeBatch.ImportBatchId }) == resolvedAt,
    "Repeated database publication does not rewrite retired validation history");
await imports.PublishAsync(upgradeBatch.ImportBatchId);
Check((await imports.GetBatchAsync(upgradeBatch.ImportBatchId)) is { Status: "Published", PublishedRowCount: 1 }
    && await sql.ExecuteScalarAsync<string>("SELECT p.PassportNumber FROM hr.EmployeeImportRow r JOIN hr.Employment e ON e.EmploymentId=r.ResolvedEmploymentId JOIN hr.Person p ON p.PersonId=e.PersonId WHERE r.ImportBatchId=@id", new { id = upgradeBatch.ImportBatchId }) == "000pA-Fix/" + tag,
    "An upgraded passport-only batch publishes with its original HR passport value");
// Workforce filters and comparisons use the full dated population, never one page.
var wfCompany = "WF" + tag;
var wfHeader = header + ",Company Rule,Remuneration Definition Header,COST_CENTRE - Cost Centre";
string WorkforceRow(string code, string rule, string department, string costCentre, string remuneration, bool terminated = false) => string.Join(",", new[] {
    code, "Workforce" + code, "Example", "2020/01/01", wfCompany + " - Workforce examples", terminated ? "T - Terminated" : "A - Active",
    "WF-ID-" + code + "-" + tag, terminated ? "2026/11/15" : "", "", "WJ" + tag + " - Example job",
    department, "", rule, remuneration, costCentre });
var wfOps = "WO" + tag + " - Workforce Operations";
var wfRetail = "WR" + tag + " - Workforce Retail";
var wfCost = "WC" + tag + " - Workforce Cost Centre";
var wfPriorRows = WorkforceRow("WF001", "SEAS - Seasonal", wfOps, wfCost, "SHIFT - Salaried 0.5") + "\n" +
    WorkforceRow("WF002", "SEAS - Seasonal", wfOps, wfCost, "SHIFT - Salaried 0.5") + "\n" +
    WorkforceRow("WF003", "LEARN - Learner", wfOps, wfCost, "SHIFT - Salaried 0.5");
var wfCurrentRows = WorkforceRow("WF001", "SEAS - Seasonal", wfRetail, wfCost, "SHIFT - Salaried 0.5") + "\n" +
    WorkforceRow("WF002", "PERM - Permanent", wfOps, wfCost, "OFFICE - Salaried", true) + "\n" +
    WorkforceRow("WF003", "PERM - Permanent", wfOps, wfCost, "OFFICE - Salaried");
var wfPriorDate = new DateTime(2025, 12, 31);
var wfCurrentDate = new DateTime(2026, 11, 30);
var wfPrior = await Stage(wfHeader + "\n" + wfPriorRows, wfPriorDate);
await imports.PublishAsync(wfPrior.ImportBatchId);
var wfMidMonth = await Stage(wfHeader + "\n" + wfPriorRows, new DateTime(2026, 11, 15));
await imports.PublishAsync(wfMidMonth.ImportBatchId);
var wfCurrent = await Stage(wfHeader + "\n" + wfCurrentRows, wfCurrentDate);
await imports.PublishAsync(wfCurrent.ImportBatchId);
var wfCompanyId = await sql.ExecuteScalarAsync<int>("SELECT CompanyId FROM hr.Company WHERE Code=@wfCompany", new { wfCompany });
var wfQuery = new EmployeeWorkforceQuery { AsOfDate = wfCurrentDate, CompareDate = wfPriorDate, CompanyId = wfCompanyId, PageSize = 1 };
var wfReport = await employees.GetWorkforceAsync(wfQuery);
Check(wfReport.Employees.Count == 1 && wfReport.Periods.Single(p => !p.IsComparison) is { People: 3, ActivePeople: 2, Engagements: 3 }
    && wfReport.Periods.Single(p => p.IsComparison) is { People: 3, ActivePeople: 3 },
    "Workforce totals cover all filtered people beyond the paged rows and compare frozen statuses");
Check(wfReport.Breakdowns.Single(g => g.Dimension == "CompanyRule" && g.IsComparison && g.Name == "Seasonal").People == 2
    && wfReport.Breakdowns.Single(g => g.Dimension == "CompanyRule" && !g.IsComparison && g.Name == "Seasonal").People == 1
    && wfReport.Breakdowns.Single(g => g.Dimension == "CompanyRule" && g.IsComparison && g.Name == "Learner").People == 1,
    "Seasonal and learner comparisons use the company rule recorded in each source snapshot");
var wfPermanent = await sql.ExecuteScalarAsync<int>("SELECT CompanyRuleId FROM hr.CompanyRule WHERE CompanyId=@wfCompanyId AND Code='PERM'", new { wfCompanyId });
var wfActive = await sql.ExecuteScalarAsync<int>("SELECT EmployeeStatusId FROM hr.EmployeeStatus WHERE Code='A'");
var wfDepartment = await sql.ExecuteScalarAsync<int>("SELECT DepartmentId FROM hr.Department WHERE Code=@code", new { code = "WO" + tag });
var wfCentre = await sql.ExecuteScalarAsync<int>("SELECT CostCentreId FROM hr.CostCentre WHERE Code=@code", new { code = "WC" + tag });
var wfOffice = await sql.ExecuteScalarAsync<int>("SELECT RemunerationDefinitionId FROM hr.RemunerationDefinition WHERE CompanyId=@wfCompanyId AND Code='OFFICE'", new { wfCompanyId });
var wfFiltered = await employees.GetWorkforceAsync(wfQuery with { StatusId = wfActive, CompanyRuleId = wfPermanent, DepartmentId = wfDepartment, CostCentreId = wfCentre, RemunerationDefinitionId = wfOffice, WorkPatternId = 1, Search = "WF003" });
Check(wfFiltered.Employees.Single() is { EmployeeCode: "WF003", CompanyRuleName: "Permanent", RemunerationDefinitionName: "Salaried", WorkPatternName: "Office workers (Monday–Friday)", CostCentreName: "Workforce Cost Centre" }
    && wfFiltered.Periods.Single(p => !p.IsComparison).People == 1 && wfFiltered.Periods.Single(p => p.IsComparison).People == 0,
    "All workforce dimensions and search combine identically in both periods; a known empty cohort is zero");
var wfBeforeLatest = await employees.GetWorkforceAsync(wfQuery with { AsOfDate = new DateTime(2026, 11, 20) });
Check(wfBeforeLatest.Periods.Single(p => !p.IsComparison) is { ActivePeople: 3, LastSnapshotDate: not null }
    && wfBeforeLatest.Periods.Single(p => !p.IsComparison).LastSnapshotDate == new DateTime(2026, 11, 15),
    "Workforce date filtering never takes an export after the requested date");
var wfMissing = await employees.GetWorkforceAsync(wfQuery with { AsOfDate = new DateTime(2026, 10, 31) });
Check(wfMissing.Employees.Count == 0 && wfMissing.Periods.Single(p => !p.IsComparison) is { People: null, ActivePeople: null, LastSnapshotDate: null },
    "Missing workforce months remain unavailable instead of carrying a previous status or inventing zero");
Check(wfReport.Options.Any(o => o.Dimension == "CompanyRule" && o.Name == "Learner")
    && wfReport.Options.Any(o => o.Dimension == "Remuneration" && o.Name == "Salaried 0.5"),
    "Filter options include comparison-period categories and unpaged remuneration values");
var wfUnknown = await employees.GetWorkforceAsync(wfQuery with { CompanyId = await sql.ExecuteScalarAsync<int>("SELECT CompanyId FROM hr.Company WHERE Code=@historicalCompany", new { historicalCompany }), AsOfDate = new DateTime(2026, 10, 31) });
Check(wfUnknown.Breakdowns.Any(g => !g.IsComparison && g.Dimension == "CompanyRule" && g.ValueId is null && g.Name == "Not supplied" && g.People == 2),
    "Missing historical company rules remain an unknown category rather than guessed permanent/contract types");
Check(wfReport.Breakdowns.Single(g => g.Dimension == "WorkPattern" && !g.IsComparison && g.ValueId == 1).People == 2
    && wfReport.Breakdowns.Single(g => g.Dimension == "WorkPattern" && g.IsComparison && g.ValueId == 2).People == 3
    && wfUnknown.Breakdowns.Any(g => !g.IsComparison && g.Dimension == "WorkPattern" && g.ValueId == 0),
    "Office/shift groups follow the supplied remuneration mapping; absent remuneration stays unclassified");

var wfSecondCsv = wfHeader + "\n" + WorkforceRow("WF999", "SEAS - Seasonal", wfOps, wfCost, "SHIFT - Salaried 0.5").Replace(wfCompany + " - Workforce examples", "WFSECOND" + tag + " - Second workforce company").Replace("2020/01/01", "2027/01/01");
var wfSecondBatch = await Stage(wfSecondCsv, new DateTime(2026, 11, 20));
await imports.PublishAsync(wfSecondBatch.ImportBatchId);
Check(await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeWorkforceAt(@date) WHERE CompanyId=@wfCompanyId OR CompanyId IN (SELECT CompanyId FROM hr.Company WHERE Code=@second)", new { date = wfCurrentDate, wfCompanyId, second = "WFSECOND" + tag }) == 4,
    "Companies exported on different dates each retain their own latest monthly source rows");
var wfFutureCompany = await sql.ExecuteScalarAsync<int>("SELECT CompanyId FROM hr.Company WHERE Code=@second", new { second = "WFSECOND" + tag });
Check((await employees.GetWorkforceAsync(wfQuery with { CompanyId = wfFutureCompany })).Periods.Single(p => !p.IsComparison) is { People: 0, ActivePeople: 0, LastSnapshotDate: not null },
    "An imported month containing only future engagements is a known zero, not a missing export");

// Deletion excludes reports while retaining sources and identity; restoration is explicit.
var wfSnapshotCount = await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot WHERE SourceBatchId=@id", new { id = wfCurrent.ImportBatchId });
await imports.SetDeletedAsync(wfCurrent.ImportBatchId, true, "test-admin");
Check((await imports.GetBatchAsync(wfCurrent.ImportBatchId)) is { Status: "Deleted", DeletedBy: "test-admin", DeletedOn: not null }
    && !(await imports.GetRecentAsync()).Any(b => b.ImportBatchId == wfCurrent.ImportBatchId)
    && (await imports.GetRecentAsync(includeDeleted: true)).Any(b => b.ImportBatchId == wfCurrent.ImportBatchId),
    "Admin deletion records the actor, hides normal imports and permits audited restoration");
var wfAfterDelete = await employees.GetWorkforceAsync(wfQuery);
Check(wfAfterDelete.Periods.Single(p => !p.IsComparison).ActivePeople == 3
    && wfAfterDelete.Periods.Single(p => !p.IsComparison).LastSnapshotDate == new DateTime(2026, 11, 15),
    "Deleting the latest published export uses the remaining actual snapshot in that month");
var wfPersonEmployment = await sql.ExecuteScalarAsync<long>("SELECT EmploymentId FROM hr.EmployeeSnapshot WHERE SourceBatchId=@id AND EmploymentId IN (SELECT EmploymentId FROM hr.Employment WHERE EmployeeCode='WF002')", new { id = wfCurrent.ImportBatchId });
Check((await employees.GetOverviewAsync(wfPersonEmployment)) is { Employee.StatusName: "Active", History.Count: 2 }
    && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot WHERE SourceBatchId=@id", new { id = wfCurrent.ImportBatchId }) == wfSnapshotCount,
    "Deleted snapshots leave profile/report history while source snapshot rows remain retained");
var wfDeletedOn = (await imports.GetBatchAsync(wfCurrent.ImportBatchId))!.DeletedOn;
await imports.SetDeletedAsync(wfCurrent.ImportBatchId, true, "another-admin");
Check((await imports.GetBatchAsync(wfCurrent.ImportBatchId))!.DeletedOn == wfDeletedOn,
    "Repeated deletion is idempotent and preserves the original deletion audit");
await Rejected(wfCurrent.ImportBatchId, "Resolve the source validation errors", "A deleted batch cannot be published accidentally");
Check((await Stage(wfHeader + "\n" + wfCurrentRows, wfCurrentDate)).Status == "Deleted",
    "Re-uploading the same deleted file does not silently restore or duplicate its records");
await imports.SetDeletedAsync(wfMidMonth.ImportBatchId, true, "test-admin");
Check((await employees.GetWorkforceAsync(wfQuery)).Periods.Single(p => !p.IsComparison).People is null,
    "Removing all exports from a month makes it unavailable instead of carrying old employees forward");
await imports.SetDeletedAsync(wfCurrent.ImportBatchId, false, "test-admin");
Check((await employees.GetWorkforceAsync(wfQuery)).Periods.Single(p => !p.IsComparison).ActivePeople == 2
    && await sql.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM hr.EmployeeSnapshot WHERE SourceBatchId=@id", new { id = wfCurrent.ImportBatchId }) == wfSnapshotCount,
    "Restoring a published batch restores workforce counts without duplicate snapshots");
try
{
    await imports.SetDeletedAsync(confirmedTransfer.ImportBatchId, true, "test-admin");
    throw new InvalidOperationException("Deleted evidence for a confirmed movement.");
}
catch (SqlException ex) when (ex.Number == 50001 && ex.Message.Contains("confirmed movement comparison", StringComparison.OrdinalIgnoreCase))
{
    Check((await imports.GetBatchAsync(confirmedTransfer.ImportBatchId))?.Status == "Published",
        "Confirmed movement evidence blocks deletion and rolls the batch status back");
}
await imports.SetDeletedAsync(invalid.ImportBatchId, true, "test-admin");
await imports.SetDeletedAsync(invalid.ImportBatchId, false, "test-admin");
Check((await imports.GetBatchAsync(invalid.ImportBatchId)) is { Status: "Review", IssueCount: > 0 },
    "Restoring an invalid unpublished import retains its review errors and cannot bypass validation");
Console.WriteLine("Database behaviour checks completed. Drop the disposable database after review.");
return 0;
