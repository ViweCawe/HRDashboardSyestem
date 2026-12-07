# Workforce reporting and import deletion

## Dashboard and employee pages

`/employees` contains the directory and employee KPIs. Dashboard owns the visible workforce comparisons and analytics. Use Snapshot date up to and Compare with date, or the previous-month / last-December presets. Apply dates/search with Apply filters; dropdowns apply immediately. Clear filters retains comparison dates.

- Pie charts show employee types and work schedules; the period selector switches between selected/comparison snapshots.
- A line graph shows monthly distinct total and active people from July to the selected date. All workforce filters also apply to this trend through spEmployee_WorkforceTrend.
- Grouped bar charts compare departments, cost centres and remuneration definitions. Tooltips and expandable data tables expose exact values.
- Snapshot coverage remains available in an expandable evidence table. Missing periods are unavailable, not zero. Visuals reuse the application panels, typography and palette.

Filters cover employee status, employee type (Company Rule), cost centre,
department, work schedule and the original Remuneration Definition Header.
Company Rule is the sole employee-type field and filter. Labels such as Monthly
Permanent, Seasonal and Learner come from Sage. The separate EmploymentType table
and Company table/filter have been removed. Legacy type-only assignments are
consolidated during the one-time database migration.

The financial-year dropdown defaults to the current July–June year. Older years
and dates remain selectable, including Now vs last December. The profile defaults
its history to July onward; Show all retained history includes earlier snapshots.
Nothing is deleted or rejected merely because it predates July.

Work schedule follows the definitions supplied for this project:

| Remuneration description | Work schedule |
| --- | --- |
| Salaried | Office workers (Monday–Friday) |
| Salaried 0.5, Casual, Learner, Learners, Learnership, Leaners | Shift workers |
| Any other or missing value | Unclassified |

Classification compares the parsed description ignoring case and ordinary spaces.
It never changes the original remuneration text or infers workdays from employee
status/company rule. Review these explicit source labels with HR if Sage uses
additional descriptions; unmatched values are visible instead of silently guessed.
The employee list retains the original remuneration description alongside its group.
Employee profiles/history also show company rule and remuneration.

## What is counted

The report chooses the latest published employee snapshot **within the
requested calendar month and on/before the chosen date**. It does not carry an
older month forward. Both periods use the same filters, including search. The
coverage table shows actual source dates. Complete employee lists are needed for
board totals; partial exports cannot establish a complete headcount.

Matching/active headcounts count distinct PersonIds; engagement counts/list rows
keep separate appointments. Future engagements do not count as employees at a date.
The active count follows the frozen source status, not planned contract end dates
or today's mutable employee status. Totals and breakdowns query the entire selected
population, independently of the 50-row page. Pie/bar category charts use engagement counts so each engagement contributes to one slice/bar per dimension. Their totals may exceed distinct-person headcount when one person has multiple engagements. Both source counts remain available in the SQL read model.

A known snapshot with no matching people shows zero. A month without a
snapshot shows Unavailable. Missing source categories remain Not supplied. The pie/bar visuals cover employee types, schedules, remuneration, departments and cost centres. Selected/comparison counts are shown separately; active headcount change remains a KPI.
These are snapshot comparisons, not movement/event counts between dates.

The monthly trend uses the selected date's July-start financial year; older years remain selectable. The two-date comparison may cross financial years without deleting or rejecting older history.

New source status is Active in all operational snapshots and headcounts. Original
New text remains in raw imports. Source planned ends do not automatically terminate
an employee.

## Deleting and restoring imports

HRAdmin can open an employee batch and select Delete import. The confirmation
identifies file, reporting date and source row count, and explains the effects.
The operation records DeletedOn/DeletedBy and the original status, hides the batch
from the normal import list, and excludes its published snapshots from employee
reports/profile history. It is an audited soft deletion, not physical erasure.

Source JSON, issues, snapshot rows, Person/Employment identities and lookup records
remain retained. Removing a batch does **not** reverse prior changes to personal
master details, alter payroll, terminate employees, or free recycled employee codes.
The original same-date snapshot key remains reserved. Deletion is not a way around
the separately reviewed same-date correction workflow.

On the import centre, enable Show deleted imports for restoration, open the batch
and select Restore import. Confirmation returns it to its original Review, Staged
or Published status. Invalid batches retain their issues; published batches restore
their snapshots without duplicates. Re-uploading a deleted file returns the deleted
batch; it does not restore or publish it automatically.

Deletion/restoration and derived history refresh run in one serializable transaction.
Unconfirmed comparisons are recomputed from remaining published snapshots. If an
operation would remove/change a confirmed movement's snapshot evidence, SQL rejects
it and rolls back the batch status; HR review is required. Publication makes its
batch visible to history refresh inside the same atomic transaction. Deleted
snapshots remain reserved and excluded from all normal report selections.

## Validation

Run app tests and the portable SQL model build, then use
`bash scripts/setup-hr-database.sh --checks-only` for live synthetic checks in the
dedicated disposable database. These cover filters, dated type/status changes,
counts beyond pagination, missing/empty periods, schedules, delete/restore and
confirmed-movement safeguards. They also exercise the legacy schema migration.
Model compilation and component tests do not replace live SQL checks. Follow
[the upgrade guide](single-company-upgrade.md) for the existing working database.
