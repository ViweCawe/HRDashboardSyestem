# Phase 1 database rules

## Identity and engagements

`hr.Person.PersonId` is the person primary key. ID numbers and passports are text matching identifiers. Populated national IDs have filtered uniqueness. HR-validated passport text is indexed without a global uniqueness assumption; country is optional metadata and is not required for matching. Known national IDs or exact engagement bindings take precedence; passport-only matching requires one exact candidate. The importer requires one usable identifier, never merges people by name and rejects conflicting ID/passport matches.

`hr.Employment.EmploymentId` identifies one engagement. Re-employment receives a **new EmployeeCode**, linked to the existing PersonId. Hours, leave, snapshots and changes reference EmploymentId. Employee code + engagement date is an alternate engagement key, not the person key.

An old code may be allocated to another person only after the previous engagement has a non-overlapping termination date. A changed engagement date on an existing code/person is held for review rather than interpreted as re-employment. Entity Code remains optional; its stability has not been confirmed.

## Snapshots and changes

A snapshot has one row per EmploymentId + source SnapshotDate. It retains department, cost centre, job title, position, canonical status, company rule (employee type), remuneration definition, reporting line and demographic values. Termination date and reason are additionally copied into each snapshot so historical list results use values known on that date.

The first import provides a baseline. Later source dates add snapshots, even when tracked values are unchanged. Differences create EmploymentChange records with old/new values, both snapshot references and source-batch lineage. Missing events between exports cannot be reconstructed.

A changed job title is **DetectedChange**, not automatically Promotion. A supplied valid transfer date can classify a department/cost-centre change as Transfer; otherwise the effective date remains unknown. The UI resolves reference IDs to friendly names. Unmatched/ambiguous manager codes remain as SourceReportsToCode with a null ManagerEmploymentId; manager resolution is scoped to snapshot date.

Person names and DOB are current personal attributes. Snapshot history preserves the listed employment/demographic values; it is not a complete audit of every person-field correction. DOB is nullable and age must be calculated at the report date when an age metric is implemented.

## Import publication

ImportBatch has a unique source type + as-of date + SHA-256 file hash. Staging retains the source row JSON and the normalized contract JSON. Invalid rows create ImportIssue records and block publication. Whole-file structural errors are rejected before database staging.

Publication uses a serializable SQL transaction, batch locks, indexed matching keys and XACT_ABORT. A conflict rolls back every person, engagement, lookup, snapshot and change in that publication. The staged batch remains available for review. An exact already-published batch is a no-op. Concurrent conflicting imports may deadlock; the transaction rolls back and the operator can retry.

Publication rejects a different file that would overwrite an already-published engagement snapshot on the same date. Normal imports reject older exports after newer snapshots. Explicit historical mode can backfill existing code/engagement-date bindings without updating current person or engagement details; a confirmed movement predecessor change still requires HR review. Same-date corrections remain a separate reviewed workflow. Missing employees never trigger automatic deletion or termination. Source corrections are made in Sage and re-exported, with the applicable correction workflow.

## Hours and leave foundation

HoursEntry stores decimal(18,4) MinutesQuantity, original SourceQuantity, source staging-row lineage, optional WorkDate, period and source category. The selected format is explicit on ImportBatch: H.MM or decimal hours. A value such as 6.62 is invalid H.MM; fractional minutes from decimal hours are retained. SQL overlap guards supplement unique indexes to prevent duplicate dates/totals across different periods. SourceReported categories do not infer worked time from premium-pay quantities. See hours-import.md.

LeaveBalance retains decimal(18,4) source precision, including values such as 5.2984. Its key is employment + leave type + period. UnitCode belongs to LeaveType; TakenBasis records Period/YTD/Cycle/Unknown. Do not sum balance snapshots or cumulative Taken values across periods. Monthly balance data cannot support dated leave-event reporting.

ReportingPeriod stores actual source boundaries and grain. ImportBatch.ReportingPeriodId is optional for employee snapshots. Hours has staging/link validation/publication and employee-profile queries. Leave ingestion now uses the confirmed Days/Period source mapping. The days-taken matrix and organization-wide Hours view use named read procedures over normalized facts. Retired LeaveRequest, LeaveRequestDay and LeaveRequestEvent tables/procedures are retained for existing audit records; the application no longer calls them. See leave-management.md.

## Security and deployment

Identity remains in the template's DefaultConnection database; HR uses the separate HrConnection database and `hr` schema. HRReader and HRAdmin can read HR pages; only HRAdmin can stage or publish imports. Database credentials must be limited to their intended environment. A database-level least-privilege execution role and production account provisioning remain deployment tasks.

No production migration or publication runs automatically at application startup. The SQL project includes the schema, all 22 tables, indexes and stored procedures explicitly.

Reference-code labels are current descriptions and may be corrected by later exports; they are not separately versioned. Employment history tracks the reference assignments, while the original source labels remain in each batch's raw rows. Code/label-only corrections do not automatically create promotions or transfers.

## Workforce reports and deleted batches

`EmployeeWorkforceAt(date)` selects the latest published monthly source
up to the requested date. `spEmployee_Workforce` returns paged matching engagements,
full-population period summaries, comparison breakdowns and source filter options.
Company Rule is the only employee-type dimension. Company and EmploymentType
are absent from the operational schema. Work schedules follow the explicit remuneration
labels documented in [workforce-reporting.md](workforce-reporting.md).

`spEmployeeImport_SetDeleted` records an audited, reversible soft deletion and
original batch status. Source rows, snapshots and identities are retained; the
same-date snapshot key stays reserved. Deleted batches cannot publish or silently
restore on re-upload. Reads exclude their snapshots and history comparisons are
recomputed transactionally. Changing confirmed movement evidence rejects the whole
operation. Restoring a Review batch retains its errors; restoring a Published batch
returns its snapshots without duplicates. Personal master changes are not undone.

## Financial year and legacy migration

New source status maps to Active, including stored legacy snapshots after the
one-time conversion. The status lookup permits only A / Active and T / Terminated.
Unrecognised statuses require HR mapping; an end date does not infer termination.
Original status text remains in raw import rows.

UI defaults begin on 1 July of the current financial year. History queries can
select all retained dates; there is no import cutoff or automatic deletion. Person
DOB remains optional and historical files cannot blank current personal details.
The standalone transactional [migration](single-company-upgrade.md) precedes SQL
project publication on an existing database. It preserves keys and raw history,
consolidates legacy type-only assignments, and guards conflicting data/events.
