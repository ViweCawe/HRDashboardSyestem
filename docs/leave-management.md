# Leave management, employee pages and reporting

## Confirmed source contract

HR confirmed that Sage leave quantities are **days** and **Taken is for the report's period**, for example 1–30 September. HR will also capture leave requests in this application. These are independent data sources: publishing balances does not create dated leave requests, and approving a request does not overwrite Sage's balance.

## Page responsibilities

| Route | Purpose |
| --- | --- |
| `/` and `/dashboard` | Organization-wide KPIs, monthly line graphs and workforce comparisons |
| `/employees` | Searchable/filterable employee list and Total, Active, On leave and Inactive KPIs |
| `/employees/{EmploymentId}` | Details tab, employment engagements, snapshots and detected changes |
| `/employees/{EmploymentId}?tab=leave` | Individual balances/history, requests, status decisions and audit history |
| `/employees/{EmploymentId}?tab=hours` | Existing linked hours, source quantities, overtime and history controls |
| `/leave` | Request search, date/status filters and paged results |
| `/leave?view=balances` | Published balances, employee search, as-of selection, history and paging |
| `/leave/new` | HR capture of a Pending request with explicit dated day allocations |
| `/imports/leave` | Sage balance upload and explicit validation |
| `/imports/leave/{BatchId}` | Review, recheck employee links, publish, remove and restore a balance import |

Navigation uses the shared layout and highlights the current section, including nested employee and leave pages. Existing employee/hours routes remain valid. Workforce comparisons and category breakdowns have moved from Employees to the expandable Dashboard analysis section. No new front-end, API or chart packages are needed.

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

## Capture and decide requests

HRAdmin can capture from Leave Management or an employee's Leave tab. Search by code/name at a known employee snapshot date, then choose the exact engagement. Use the exact Sage leave definition code. A new code entered by HR is stored as supplied, with days as its unit; existing incompatible units are rejected.

Enter each actual leave date with its day amount, such as 1 or 0.5. Dates are explicit because the application has no confirmed holiday/work-schedule calendar from which to infer deductible days. Allocations must be unique, within the engagement's actual dates, greater than zero and at most one day per date, with up to four decimal places. Up to 366 dated allocations are allowed. Cross-month requests retain their individual dates for monthly analytics.

New requests are Pending. HRAdmin explicitly confirms approval, rejection or cancellation with an optional note. Pending may become Approved, Rejected or Cancelled; Approved may become Cancelled. Correct dates/type by cancelling and recapturing so prior evidence is retained. No request is physically deleted. There is no employee self-service or automatic Sage write-back in this release.

Every capture/decision records actor, UTC timestamp and status in LeaveRequestEvent. A rowversion blocks stale decisions. A stable submission identifier makes retries idempotent, including partial-day requests; a changed retry cannot silently replace the saved request. Pending and approved allocations across all engagements of one PersonId cannot exceed one day per date. The database checks the same rules independently of the UI. Planned contract ends do not prematurely block leave.

HRReader can view the module; ordinary/anonymous users cannot access HR records. Mutations are restricted to HRAdmin both at the route and inside the event handler. Existing roles are reused; no messaging or new approval roles are introduced.

## Dashboard definitions and coverage

The report defaults to the July-start financial year and supports earlier/custom ranges up to 24 calendar months. It uses named Dapper procedures and actual database records only. Missing imported data is unavailable; it is not manufactured as zero.

| Metric | Definition |
| --- | --- |
| Total/Active employees | Distinct PersonIds from the latest published snapshot within the selected month, up to the selected date; actual snapshot date displayed |
| Currently on leave | Active people in that snapshot with an Approved request allocation on the selected date |
| Pending requests | Current Pending request records for the selected leave type, across their leave dates |
| Total leave days taken | Sum of Sage Days/Period Taken where the complete source period falls within the selected report range |
| Average utilization | Latest available leave period within the range; per-person Taken divided by brought forward plus accrual, averaged across people with positive available days; selected leave types only |
| Monthly leave requests | Capture month in South African time; all captured statuses, not a fabricated historic application date |
| Monthly days taken | Two separate lines: Sage complete calendar-month Period Taken and approved request allocations on actual leave dates; never added together |
| Monthly employee absences | Distinct people with Approved dated leave allocations; unrecorded absences cannot be inferred |
| Monthly working hours | Published normal categories CLOCK_NORMAL and SAL_NORMAL, converted from stored minutes to hours |
| Monthly overtime | Published CLOCK_OT15/SAL_OT1 source quantities, without inferred multipliers |

Sage balance snapshots cannot establish who is on leave on a particular day or how many requests are pending. Zero request records means zero captured requests, not proof that all historic requests were captured. Request activity reflects current approval/cancellation status, including corrections, rather than reconstructing how approval looked at an earlier date.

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

For a database already running the previous hours release, this is an additive update: three leave-request/audit tables, nullable batch leave metadata, new leave/reporting procedures, plus employee read-procedure changes. Existing employee snapshots, people, engagements, hours and Identity are retained. No new standalone migration is needed over that release. An older database must first complete the earlier single-company/hours migration instructions in single-company-upgrade.md and hours-import.md.

Run `scripts/verify-hr-database.sql` in the actual app database to inspect deployment metadata. Check employee list filters, all three profile tabs, a July leave report with multiple types, a partial-day cross-month request, decision confirmation, stale decision/retry handling and import removal/restoration. Confirm both Dashboard series remain separate.

C# parser/service/authorization/component tests run here against synthetic fixtures. SQL compilation and the prepared deployment plan can be checked offline. Live SQL behaviour checks require Windows LocalDB or an explicitly configured disposable SQL Server database; compilation alone does not verify runtime publication or concurrency.
