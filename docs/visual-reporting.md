# Department visual reporting and employee hours

## Routes and responsibilities

Visual Reporting at `/reports` compares leave and hours across departments using published application data. The shared sidebar and Dashboard link open it. Dashboard retains organization KPIs and workforce comparisons; Employees remains the directory; Leave Management retains the code-column days-taken grid.

The report defaults to July onward and accepts a range of up to 24 calendar months. Apply the date, department and cost-centre filters together. Not supplied is an explicit historical assignment category. Leave Definition Code is populated from actual source codes and filters leave figures only; it does not exclude hours.

## Visuals and units

| Visual | Source / definition |
| --- | --- |
| Leave pie and department bars | Sum of published Days/Period Taken, separately by department |
| Normal-hours pie | CLOCK_NORMAL / SAL_NORMAL minutes divided by 60 |
| Hours bars | Separate normal and CLOCK_OT15 / SAL_OT1 overtime quantities |
| Monthly leave lines | Each department's complete calendar-month source periods |
| Monthly hours and overtime lines | Dated records and complete aggregate source periods contained within a month |

All visuals and totals use the full selected population, rather than directory or source-row pagination. Days and hours are never combined into one measure. Missing records remain unavailable; an imported zero remains zero. Null months break lines. The table and tooltips expose exact values. Existing palette, typography, panels and responsive grids are reused; no chart packages or parallel API are added.

Source periods must fit fully inside the selected range. Cross-month aggregates remain in period totals but cannot be allocated to monthly trends; no prorating is performed. Partial-month leave source reports are not treated as full calendar-month evidence. Normal hours remain unavailable for salaried layouts that do not supply them. Sunday/public-holiday premiums do not become additional worked hours. Period Taken cannot establish who is on leave on a particular day.

Department/cost-centre assignment uses published employee snapshots on/before WorkDate or aggregate period end. Source evidence is not relabelled using today's department. This cannot reconstruct individual daily allocations across a transfer inside an aggregate period.

## Employee hours summary

`/hours` now pages **people**, using PersonId to keep a reappointed person on one summary row even when they have multiple employee codes/engagements. Employee codes remain business identifiers; recycled codes do not merge different people.

A row shows matching employee codes, normal/overtime quantities, engagement count, source-record count and period coverage. Click the employee or row to open the breakdown. Source details are fetched only when expanded and paged independently, with every fact linked to its original EmploymentId. A keyboard-accessible button exposes expanded state and the controlled row.

The breakdown uses the last applied period/search/department/cost-centre/category/layout filters. Pending edits cannot silently change its scope. Refresh/paging closes the previous expansion and clears stale values on failure. Both summary and detail handlers recheck HRRead. Existing employee profile Hours tabs remain unchanged.

## Data access and deployment

- Dapper calls `spHours_Overview`, `spHours_ForPerson` and `spVisualReporting_Overview`.
- HoursReportFacts and LeaveReportFacts share the published-source, period and historical-assignment rules across the matrix, summary, drill-down and visual report.
- Tables, snapshots, raw staging and source facts remain normalized and retained. No imports, request audit records or personal data are deleted.
- Publish the complete DashboardDatabase project to the existing `(localdb)\MSSQLLocalDB / HrDashboardDb` before starting the updated app. Review the script with BlockOnPossibleDataLoss=True and DropObjectsNotInSource=False.
- `bash scripts/setup-hr-database.sh --checks-only` targets the separate disposable database. It does not publish to the working target or change HrConnection/Identity configuration.

## Verification

Application/component tests cover raw leave-code headings, people-level pagination, lazy hours details, applied-filter scope, report values/units, role enforcement, empty sources and trend gaps. The live database harness includes person summaries/full details and department-filtered historical source trends. Live checks require the explicitly disposable SQL database; SQL compilation and fixture browser checks do not establish live database behaviour.
