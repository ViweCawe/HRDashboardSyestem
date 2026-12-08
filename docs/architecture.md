# Architecture and development conventions

## Projects and dependencies

- **HrDashboard**: Blazor pages, authentication, role policies, configuration and DI composition. Existing EF Core usage stays confined to ASP.NET Core Identity.
- **ClassLibrary**: domain/table models, import parsing and orchestration, repository interfaces and Dapper implementations. It does not reference Blazor or the web project.
- **DashboardDatabase**: declarative `hr` schema, tables, indexes and stored procedures. Application code calls named stored procedures rather than building SQL strings.
- **tests**: pure import-contract tests, a portable SQL model build, and opt-in checks against a disposable SQL database.

Dependencies are HrDashboard → ClassLibrary and database-check/test projects → ClassLibrary. The SQL project deploys independently. No additional API is required for this server-side UI.

## Class-library folders

Keep the user's existing feature grouping:

| Folder | Responsibility |
| --- | --- |
| PeoplAndEmployment | Person and engagement models, history queries and employee repositories. Existing folder spelling is retained. |
| ImportAndStaging | Staging/batch models, CSV parsing, validation, orchestration and import repositories. |
| HoursAndLeave | Period/hours/leave models and the hours read repository; hours ingestion uses ImportAndStaging. |
| ReferenceData | Source-code lookup models. |
| DataAccess | SQL connection creation and its interface. |

Within a feature, use Models, Data and Services only when needed. Use one named table model per file. Avoid generic repository layers or additional solution projects until a concrete need appears. Open a short-lived SQL connection per repository operation; never share a live connection across Blazor circuits. Pass cancellation tokens through repository/service methods.

The original `HoursAndLeave` compile exclusion has been removed. The original SSDT project type and currently selected Sql150 target are preserved, with explicit SQL build items.

## Delivery approach

Implement small end-to-end slices. Keep changes on feature branches and inspect the SQL deployment diff before publishing. Build the web project, run contract tests and compile the SQL model. Run the database behaviour checks on an isolated database before accepting changes to identity matching, import publication or history.

## Next slices

1. Run the database behaviour checks and HR's real export contract against an authorised development database.
2. Same-date corrections still require a reviewed workflow. Explicit historical imports now link existing engagements without changing current person/engagement details; confirmed movement predecessor changes remain blocked for HR review.
3. Confirm permanent/contract/learnership mappings and add maintained reference mappings rather than guessing from company-rule text.
4. Hours import supports explicit layout/format/period selection; confirm work/pay basis and cost-centre allocation before adding derived hours metrics.
5. Leave Days/Period import, days-taken reporting and dashboard analytics are implemented; run the expanded SQL checks and validate source coverage with HR.
6. Workforce filters, comparisons and category charts are implemented; validate the actual source labels and complete employee populations with HR. See workforce-reporting.md.
7. Add the remaining profile/ER modules separately.

## SQL project visibility in Visual Studio

DashboardDatabase is an original-style SSDT project. Its Sql150 target matches the portable validation project. Its project file lists each
SQL script with an explicit Build Include and lists the physical folders. Keep
those entries when adding tables or procedures so Solution Explorer displays them.
After pulling a project-file update, reload DashboardDatabase or close and reopen
HrDashboardApp.slnx from the same working folder. Tables, StoredProcedures and
Schemas should appear in the project. Reloading the project does not require
publishing or recreating the database.

## Blazor import workflow

The import centre selects a file and source date, then delegates validation and
staging to EmployeeImportService. A durable batch route queries its summary,
validation issues and paged preview via stored procedures. Publication is explicit
and remains protected by the HRAdmin policy and SQL transaction. The employee link
carries the batch's source date into the directory's as-of filter.

Shared Razor components and shared CSS keep the sidebar, headings, status badges,
metrics and empty/error states consistent. Identity's existing authentication
logic is retained. The optional administrator bootstrap is a local command gated
to Development, never a public route or automatic first-user grant.

## Monthly employee history

The import centre at `/imports` (with `/imports/employees` retained) separates
Employee Snapshot, Leave and Hours in its document dropdown. Employee, Hours and Leave ingestion use separate readers, services, staging procedures
and review routes. HR confirmed leave units are Days and Taken is for the reporting Period. An upload
cannot be staged through an unsupported source selection.
The snapshot as-of date has no default and must be chosen explicitly.

Historical mode is persisted on ImportBatch and may be changed only before
publication. The reader permits missing identities/names; SQL binds an existing
engagement by employee code and engagement date and checks any comparable
identifiers supplied. It never creates a person/engagement or updates the current
person, latest employment end details or existing lookup labels. Snapshot fields
missing from the source remain null. Same-date replacement is still blocked.

Publication refreshes only missing/stale adjacent snapshot comparisons. Existing
valid comparisons retain their detection dates. A confirmed change whose previous
snapshot would change blocks the transaction for HR review. All historical writes
remain within the existing atomic publication transaction.

The overview compares the chosen month with its predecessor using the latest
actual imported snapshot date within each calendar month. It counts distinct
PersonIds marked Active and engaged by that date. It does not carry today's status
backward, use a planned end to infer termination, or report a missing month as zero.
Counts describe records at those imported dates; complete lists are required for
company headcount comparisons. Different source dates or partial files cannot
establish a full board-reporting population automatically.

A transfer is automatically confirmed only when both snapshot values are known
and the supplied effective date falls after the previous snapshot and on/before
the new one. Missing historical fields or an effective date outside that interval
produce an unconfirmed detected change, never a fabricated confirmed transfer.

## Workforce reporting and removal

The employee page calls `spEmployee_Workforce` through the feature repository.
`EmployeeWorkforceAt` centralizes single-company monthly source selection for this
report and the home monthly comparison. Filters/totals/breakdowns use both dated
populations before paging. Source Company Rule and remuneration remain visible.

Import deletion is audited and reversible. Only HRAdmin can confirm removal or
restoration; the event handler rechecks authorization. SQL marks the batch Deleted
and refreshes unconfirmed comparisons transactionally. Confirmed movement evidence
is protected. Published source selection excludes deleted batches; physical source
records and identities remain retained. See [workforce-reporting.md](workforce-reporting.md).

## Single-company employee model

Company Rule is the only employee-type dimension; there is no separate Company or
EmploymentType table/FK/filter. Company in a source file is optional raw metadata.
A legacy Employment Type heading is accepted only as a Company Rule alias when
Company Rule is absent. Canonical statuses are A / Active and T / Terminated; Sage
New maps to Active while raw source evidence remains intact. Unknown statuses need
HR mapping. Reporting defaults to the July-start financial year; older data is
retained and explicitly selectable. See [upgrade instructions](single-company-upgrade.md)
before deploying this schema over the legacy database.

## Code readability

Follow `.editorconfig`: four-space C#/Razor/SQL indentation and consistent LF source
line endings. Use one statement per line, expand executable blocks, keep ordinary
auto-properties compact, and separate methods with a blank line. Expand nested
Razor sections and control flow; short text elements may stay on one line. Wrap
long component attributes and method argument lists where it improves scanning.
Keep domain/import rules in ClassLibrary and UI handlers in their feature page.

Run `bash scripts/format-code.sh` for authored C# whitespace formatting, or add
`--check` to verify without edits. The formatter intentionally excludes generated
Identity migrations and account-template files. For Razor markup, use Visual Studio
**Format Document** (Ctrl+K, Ctrl+D) and inspect the diff; the C# CLI does not format
Razor markup. SQL cleanup must preserve comments, literals and query behaviour.

`bash scripts/check-code-quality.sh` rejects unmerged files, conflict markers in
tracked/untracked source, and staged/unstaged whitespace errors. The complete
`bash scripts/verify-phase-one.sh` includes that check and C# format verification
before builds/tests. Resolve merge conflicts by combining the intended changes;
never remove only the marker lines or automatically accept both implementations.

## Hours ingestion

HoursCsvReader and HoursImportService use the existing feature folders. The hours
repository stages source evidence, validates date-aware engagement links and
publishes in one SQL transaction. EmploymentId is the fact FK; employee codes and
optional engagement/work dates resolve candidates without creating people.
MinutesQuantity is decimal(18,4); original SourceQuantity and SourceStagingRowId
preserve precision/lineage. Salaried office/shift and contract retain their selected source layout and share
OT/Sunday/PPH category codes; contract also retains Norm. Legacy clocking keeps its
existing separate codes. All categories remain source-reported; no worked-time or premium-rate inference is made. Hours have their own
review/recheck/remove/restore UI and a paged component on employee profiles. See
[hours-import.md](hours-import.md) for contracts, overlap guards and deployment.

## Leave management and page separation

DashboardContent owns organization metrics and monthly line charts through IDashboardRepository. WorkforceAnalytics uses EmployeeWorkforceAt for dated comparisons and a separately filtered monthly trend. Reusable SVG components render workforce pies (employee type/schedule), grouped bars (department/cost centre/remuneration) and a distinct-person line graph. Engagement counts keep pie slices exclusive even when a person has multiple appointments.

Employees contains only the filtered directory and employee KPIs; records have Details/Leave/Hours tabs. EmployeeLeave shares the days-taken matrix with Leave Management and exposes source balance history on demand. `/hours` pages person-level summaries and loads filtered engagement/category details on expansion. `/reports` owns department leave/hours pies, bars and trends through IVisualReportRepository. Shared HoursReportFacts/LeaveReportFacts keep source selection consistent without denormalizing tables. EmployeeAssignmentAt classifies leave/hours using published assignment evidence on/before the fact date.

LeaveRepository and HoursRepository use named SQL procedures, with no HR EF context or parallel API. LeaveCsvReader/LeaveImportService preserve staged evidence; LeaveBalance remains normalized. Request capture/status UI and repository methods are retired; existing SQL request/audit definitions and records remain preserved. See leave-management.md and workforce-reporting.md for definitions, limits and database publication.
