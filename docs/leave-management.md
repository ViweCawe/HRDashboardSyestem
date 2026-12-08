# Leave management, employee pages and reporting

## Confirmed source contract

HR confirmed that Sage leave quantities are **days** and **Taken is for the report's period**, for example 1–30 September. The main Leave Management grid shows **days taken only**, as confirmed against the Scope board’s New layout. Source balance snapshots remain retained for reconciliation.

## Page responsibilities

| Route | Purpose |
| --- | --- |
| `/` and `/dashboard` | Organization-wide KPIs, monthly line graphs and workforce pie/bar comparisons |
| `/employees` | Searchable/filterable employee list and Total, Active, Inactive and engagement KPIs |
| `/employees/{EmploymentId}` | Details tab, employment engagements, snapshots and detected changes |
| `/employees/{EmploymentId}?tab=leave` | Individual days-taken grid and optional detailed source balance history |
| `/employees/{EmploymentId}?tab=hours` | Linked source hours and employee history controls |
| `/leave` | Organization-wide days-taken matrix, period/department/cost-centre filters and totals |
| `/hours` | One summary row per person, expandable to their engagement/period/category source breakdown |
| `/reports` | Visual Reporting: department leave/hours pies, bars and monthly trends |
| `/imports/leave` | Sage balance upload and explicit validation |
| `/imports/leave/{BatchId}` | Review, recheck employee links, publish, remove and restore an import |

Shared navigation highlights the active section. Workforce analytics are visible on Dashboard; Employees contains only the list and employee KPIs. No new front-end, API or chart packages are required.

## New leave grid

One employment engagement appears per row, identified by code, name and engagement date. The custom Employee Code and Display Name headings are retained. Every leave column is the actual imported Leave Definition Code, such as ANN_15, ACC_ANN_15 or SICK_30. There is no fixed list of friendly leave names or absent-code placeholders. Codes are determined over all matching records before pagination; explicit zero-valued source types still appear. Accrual/annual variants are never silently combined. The Date Range Period, Departmental and Cost Center filter headings follow the New board.

Cells sum published Days/Period Taken for complete source periods inside the selected date range. Explicit imported zero is **0**; no source record is **—**. Hover a cell to see source-period coverage. Employee pagination happens before cell aggregation; column choices, footer totals and distribution charts cover all matching employees, independent of the page. Rows count engagements so recycled codes/reappointments remain separate.

Department and cost-centre filters use the latest published employee snapshot on or before each source period end. Future snapshots are not used. Missing assignment evidence is a selectable Not supplied category. This classifies the whole aggregate report at its end; it cannot allocate individual leave days across an intra-period transfer. Source balance history is available on demand below the matrix, without changing the normalized database or replacing source values.

## Hours overview

The Hours navigation item opens `/hours`. Period, employee search, department, cost centre, hours category and source layout filters apply to all records and KPI totals. Normal/overtime KPIs use their separate source categories; Sunday/PPH premium quantities are not added to normal worked time. The summary pages distinct PersonIds, with all matching employee codes and engagement counts. Expanding an employee loads a separately paged breakdown using the applied filters. It retains exact engagement links, source periods, quantities/format, equivalent hours computed from stored minutes and file lineage. Filtering or paging the summary closes the previous expansion; typing an unapplied filter does not change the breakdown’s scope. Salaried normal hours remain unavailable if absent from the export.

Historical assignment uses the latest published snapshot on/before WorkDate, or source-period end for aggregates. Aggregates must fit entirely inside the range; dated records use actual WorkDate. No prorating or clock-in/out attendance is inferred.

## Import leave balances

1. Publish the relevant employee baseline first.
2. Choose Leave balances in the Import centre, or open `/imports/leave`.
3. Enter the actual reporting start and end, then choose the CSV delimiter. Days/Period is the confirmed mapping; no guess is made from a filename or upload date.
4. Select a UTF-8 CSV, then click Validate leave. Selection alone reads only file metadata.
5. Review source rows, quantities and employee links. Import missing employees and Recheck employee links where needed. Source/quantity errors need a corrected file.
6. Publish when all rows are valid. Open the employee's Leave tab to review saved balances.

Required headings are EmployeeCode (or Employee Code), Leave Definition Code, Entitlement, Balance Brought Forward, Accrued This Period, Taken and Balance Carried Forward. Display Name is optional raw metadata. Optional Date Engaged disambiguates recycled codes. No ID/passport is needed for hours or leave linking.

Extra spaces, tabs and line breaks in headings are normalized for matching, while the raw named headings are retained. Multiple unnamed spacer columns are accepted when their cells are empty. A populated unnamed column, including a zero, creates an UnmappedLeaveColumn review issue: the reader does not discard it, shift values or fill missing required quantities. Raw data retains unnamed fields by their physical column position. Real duplicated named headings remain blocked, with the conflicting positions shown.

Decimal dots and commas both mean fractional days: `1,25` and `1.25` are 1.25 days. Thousands grouping, mixed separators and more than four decimal places are rejected. A semicolon-delimited file can contain unquoted decimal commas; a comma-delimited file must quote comma-containing values. Select the actual CSV delimiter. For example, a clean synthetic source row is:

```csv
Employee Code;Display Name;Leave Definition Code;Entitlement;Balance Brought Forward;Accrued This Period;Taken;Balance Carried Forward
EX002;Test Employee;EX_STUDY;10;10;0;0;10
```

Each of the five numeric values must be beneath its named heading. A pasted table or space-separated description cannot establish CSV field positions. Correct merged/misaligned export headers rather than deleting columns containing values.

The Sage `Period End Date,31/07/2026` metadata row is accepted before or after the header, and must agree with the selected end. A Period End Date column, if supplied on records, must also agree. Dates accept d/M/yyyy, dd/MM/yyyy, yyyy/MM/dd and yyyy-MM-dd. The reader retains physical source row numbers and raw JSON. Limits remain 5 MB and 20,000 records.

Source quantities retain decimal(18,4) precision. Missing/malformed quantities are review errors, not invented zeros. Entitlement and Taken cannot be negative; negative brought/accrued/carried adjustments are preserved. Balance equations are not recalculated or forced to balance because source adjustments may exist.

Matching uses an existing EmploymentId whose dates overlap the source period and which has a published employee snapshot. A planned end is not an actual termination. Multiple leave types for one engagement are valid; duplicate engagement/type rows are not. Ambiguous recycled codes need Date Engaged. Unknown codes never create people.

The import reuses exact file/end-date batches. Published settings cannot silently change. Another file cannot replace or overlap an existing employee/type Period report, including retained deleted batches. This prevents Period Taken being counted twice. Remove/restore is audited and retains staging/source balances and reserved keys. Publication is atomic. Same-period corrections still need a reviewed correction workflow.

## Access and retired request workflow

HRReader can read reports; HRAdmin can import/publish/remove/restore through existing protected workflows. Authorization is rechecked in data-loading handlers. Ordinary and anonymous users cannot access HR records.

Leave-request capture, approval/status controls, request lists and application repository methods have been removed at the user's request. `/leave/new` no longer exists. Request-only dashboard KPIs and charts are removed. Previously stored LeaveRequest, LeaveRequestDay and LeaveRequestEvent records and their SQL definitions remain retained for audit/compatibility; no deployed records are deleted by this change and these procedures are not called by the application.

## Dashboard definitions and coverage

The report defaults to the July-start financial year and supports earlier/custom ranges up to 24 calendar months. It uses named Dapper procedures and actual database records only. Missing imported data is unavailable; it is not manufactured as zero.

| Metric | Definition |
| --- | --- |
| Total/Active employees | Distinct PersonIds from the latest published snapshot within the selected month, up to the selected date; actual snapshot date displayed |
| Total leave days taken | Sum of Sage Days/Period Taken where the complete source period falls within the selected report range |
| Average utilization | Latest available leave period within the range; per-person Taken divided by brought forward plus accrual, averaged across people with positive available days; selected leave types only |
| Monthly days taken | Sage Days/Period Taken for complete calendar-month source periods |
| Employees with reported leave | Distinct PersonIds with positive Sage Taken in a complete source month; actual absence dates are not inferred |
| Monthly working hours | Published normal categories CLOCK_NORMAL and SAL_NORMAL, converted from stored minutes to hours |
| Monthly overtime | Published CLOCK_OT15/SAL_OT1 source quantities, without inferred multipliers |

Sage period totals cannot establish who is on leave today or actual daily absences. The dashboard therefore does not show request counts, pending approvals or currently-on-leave counts.

Utilization is explicitly a **period availability measure**, not an annual entitlement-consumption policy. It uses only the latest source period, avoids summing repeated available balances across months, and displays that period's end date. Choose a leave type for a focused measure. Employees with zero/negative available days are excluded because the ratio is undefined.

Monthly sums are not prorated: aggregate hours spanning months remain available in employee history but are excluded from monthly lines. A monthly source period partially outside a custom range is excluded. Imported ranges may be incomplete; the charts report the source quantities actually available, not certified calendar coverage. Salaried exports omit normal hours, so these graphs cannot establish all company working hours. Sunday/PPH premiums remain distinct and are not added to worked hours. Clock-in/out attendance and scheduled hours need their own source before they can be displayed as actual attendance.

Charts reuse existing panels/colours. SVG line series include monthly labels, legends, point tooltips, keyboard-focusable points and an accessible data table. Nulls break the line, and an empty source shows an empty state. No chart uses production mock data.

## Database update and local verification

Stop the app, back up the working HR database and pull the feature branch. Keep HrConnection pointed to the intended existing database, currently `(localdb)\MSSQLLocalDB / HrDashboardDb`; do not overwrite it with the disposable checks connection.

```bash
git pull --ff-only
bash scripts/verify-phase-one.sh
bash scripts/setup-hr-database.sh --checks-only
```

The checks-only script publishes to the separate disposable database and now runs LeaveDatabaseChecks as well as the employee/hours scenarios. It does not update the working database. Next, **build and publish DashboardDatabase to the existing working HrDashboardDb**, review its deployment script first, retain BlockOnPossibleDataLoss=True and DropObjectsNotInSource=False, then restart the app. Never delete/recreate the working database for this feature.

For a database already running the prior workforce/leave release, publish the new HoursReportFacts and LeaveReportFacts functions, spHours_ForPerson and spVisualReporting_Overview procedures, and the updated spLeave_Overview/spHours_Overview definitions. No table is removed. Existing people, engagements, snapshots, leave balances, hours, retired request records and Identity are retained. An older database must first follow single-company-upgrade.md and hours-import.md. Do not change the working connection to the checks database.

Run `scripts/verify-hr-database.sql` in the actual app database to inspect deployment metadata. Check all three profile tabs, multi-type leave matrix cells and totals across pages, historical department/cost-centre filtering, organization Hours filters, workforce pie period selection/bar comparisons/trend gaps, and import removal/restoration. Confirm no request controls remain.

See visual-reporting.md for department analytics and exact source coverage. C# parser/service/authorization/component tests run against synthetic fixtures. SQL compilation and the prepared deployment plan can be checked offline. Live SQL behaviour checks require Windows LocalDB or an explicitly configured disposable SQL Server database; compilation alone does not verify runtime publication or concurrency.
