# Workforce reporting and import deletion

## Employee page

`/employees` now combines the employee list, workforce totals and comparisons.
Use Snapshot date up to and Compare with date, or the previous-month / last-December
presets. Apply dates/search with Apply filters; dropdowns apply immediately and
reset pagination. Clear filters retains the selected comparison dates.

Filters cover company, employee status, employee type (Company Rule), cost centre,
department, work schedule and the original Remuneration Definition Header.
Company Rule is displayed as the requested employee type without replacing or
inventing the separate optional Sage Employment Type field. Company-rule labels
such as Monthly Permanent, Seasonal and Learner come from the actual export.
A missing company rule can display a supplied Employment Type as a list fallback;
the Company Rule filter/breakdown still groups it as Not supplied.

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

The report chooses each company's latest published employee snapshot **within the
requested calendar month and on/before the chosen date**. It does not carry an
older month forward. Both periods use the same filters, including search. The
coverage table shows actual source date ranges and represented-company counts.
Complete employee lists for the same company population are needed for board totals;
partial exports and missing companies cannot establish a complete headcount.

Matching/active headcounts count distinct PersonIds; engagement counts/list rows
keep separate appointments. Future engagements do not count as employees at a date.
The active count follows the frozen source status, not planned contract end dates
or today's mutable employee status. Totals and breakdowns query the entire selected
population, independently of the 50-row page. One person can contribute to more
than one category when holding multiple engagements; category sums need not equal
the distinct total.

A known snapshot with no matching people shows zero. A month/company without a
snapshot shows Unavailable. Missing source categories remain Not supplied. The
comparison tables/bars cover employee types, schedules, remuneration, departments
and cost centres, with exact values for each period and absolute differences.
These are snapshot comparisons, not movement/event counts between dates.

The existing home monthly comparison now uses the same per-company snapshot
selection. Its displayed source date is the latest across included companies;
use the workforce page for coverage details and dimension filters.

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

Run app tests and the portable SQL model build. `bash scripts/setup-hr-database.sh`
publishes a disposable test database and runs the SQL behaviour harness **before**
updating development. New synthetic cases cover combined filters, historical type
changes, distinct totals beyond pagination, missing/empty periods, future engagements,
per-company source dates, schedule classification, delete/restore/idempotency,
retained sources, invalid imports and confirmed-movement rollback. A model build
and component tests do not replace live SQL behaviour checks.
