> **Current model update:** Company Rule is now the sole employee type; Company
> and EmploymentType tables/FKs/filters have been removed. New maps to Active.
> July-start reporting defaults retain older history. Any older multi-company
> discussion below is superseded by [the upgrade contract](single-company-upgrade.md).

# HR design review — 3 December 2026

Reviewed source baseline: `f4dcb88` on `feature/phase1-hr-foundation`, plus the
selection regression and setup safeguards in this review. This reviews the GitHub
schema/application source, not the contents or deployed object definitions of the
Windows LocalDB database. No actual HR export was opened or committed.

## Overall assessment

The Phase 1 data model still follows the agreed design. The reported file-selection
stop is abnormal and remains unconfirmed until the Windows exception/circuit/process
output is available. It is not evidence that selecting a file is publishing data.

| Design requirement | Source assessment | Evidence |
| --- | --- | --- |
| PersonId is the person key | Aligned | Person PK; optional ID/passport matching identifiers |
| Re-employment gets another employee code | Aligned | EmploymentId FK to PersonId; code/engagement-date alternate key |
| Recycled codes must not merge people | Aligned in publication contract | Exact engagement binding, identity conflicts and overlap rejection in a serializable transaction |
| Preserve month-by-month status/type/department | Aligned | Unique EmploymentId + SnapshotDate; source batch FK; historical backfill avoids current master overwrite |
| Trace imports and problems | Aligned | Batch hash/date identity, raw/normalized staging, issues with resolution history |
| Dapper + stored procedures | Aligned | Feature repositories call named HR procedures; EF remains confined to Identity |
| Promotions/transfers/history | Aligned with confirmed scope | Field changes are detected, promotions are not inferred; dated transfers require comparable prior source values |
| HR owns passport validation | Aligned | No issuing-country/format rule; source text retained, country optional, ambiguous bindings protected |
| Active with planned termination | Aligned | PlannedEndDate is separate; source Active status remains authoritative |
| Separate hours/leave data | Hours and Days/Period leave ingestion implemented; HR request capture and Dashboard analytics added | Separate staging/facts/periods, date-aware hours links and employee-profile view |
| Roles and import removal | Aligned with implemented policies | HRAdmin mutations, HRReader reads, confirmed-movement guards; deletion is reversible exclusion from reports |

The model contains 22 tables and 37 model SQL sources. Original SSDT entries list
all sources explicitly. SSDT and portable validation target Sql150 consistently;
the dedicated test LocalDB instance can remain version 17. No extra production
project or API layer is needed for the current server-side Blazor UI.

## Findings and actions

### High: setup could switch the app to another HR database

The earlier setup script always selected `(localdb)\HRDashboard2025 / HrDashboardDev`
in user secrets after publication. The user's actual working database is
`(localdb)\MSSQLLocalDB / HrDashboardDb`. Reusing setup could undo the selected
connection and contribute to the observed missing-schema/database failures.

Changed: connection replacement now requires --configure-connection. Default setup
preserves app settings. --checks-only runs the synthetic disposable checks without
development publication or app-connection writes. The actual HR database still
requires an explicit SQL-project publication to the same target used by the app.
This does not move, delete or copy employee data.

### Open: app reportedly stops immediately on file selection

The source ChooseFile handler stores an IBrowserFile reference and clears its error;
it does not call OpenReadStream, the CSV reader, staging or publication. Only the
Validate button invokes that sequence. The new selection-specific tests use a
browser-file double that fails if read, and verify no reads/staging/publication for
CSV, Excel-name and oversized selections. Selection now emits two information-level
log markers without filename/path/content: selection received and selection complete.
They help distinguish a client/circuit failure before delivery from a later render
or host failure; they do not establish the cause by themselves.

The existing transfer timeout/cancellation/browser-read handling applies when
Validate reads the file. It cannot explain an earlier failure during the native
file picker or before the selection callback reaches the server. An unavailable
Chromium binary and blocked browser download prevented an actual browser reproduction
here. Component tests are not an IIS Express/process-exit test.

Required evidence: Visual Studio Output/exception/exit-code lines immediately after
selection, including whether the process exits, the page disconnects, or debugging
pauses. Keep the deployed app/source revision aligned when reproducing. Do not
supply another real employee export to diagnose this event.

### Reporting limit: complete cohorts and original labels

Month comparisons use the latest published source within that month.
There is no completeness certification: a partial or terminated-only file must not
be treated as the whole workforce. Complete exports and matching export coverage
are still required; the UI documents this but does not prove it automatically.

Snapshot reference assignments are historical; lookup descriptions and personal
names/DOB are current. Original source labels remain in raw staging, but reference
label versions are not separate historical dimension rows. Reports needing exact
old display labels require an explicit historical-label enhancement. Missing source
attributes stay unknown rather than being backfilled from current master fields.

### Later phases

Hours work/pay basis and cost-centre mappings, leave ingestion, direct Excel parsing, reviewed same-date corrections,
promotion confirmation, and Cases/Training/IOD CRUD remain unfinished. This is
consistent with the agreed phased delivery, not completion of the entire HR system.
Monthly source snapshots cannot reconstruct day-level events between exports.

## Verification and limits

App tests, setup safety tests and portable SQL model build were run for this review.
Selection-only cases specifically protect the Choose → Validate → Publish boundary.
Setup doubles verify preserved settings, explicit opt-in, checks-only scope and
failure gates. SQL model compilation verifies source/schema consistency; the opt-in
SQL behaviour harness still requires a disposable SQL Server database. No live
Windows LocalDB, IIS Express or deployed-database behaviour result is claimed.
