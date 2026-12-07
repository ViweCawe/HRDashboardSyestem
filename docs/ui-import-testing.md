# Test employee imports through the Blazor app

## Update and start

For the existing `(localdb)\MSSQLLocalDB / HrDashboardDb` database, follow the
[one-time schema upgrade](single-company-upgrade.md) before starting the new app.
Keep HrConnection on that target. The sequence is backup, isolated checks, legacy
migration, complete SQL project publication to the same database, then restart.

For a **fresh isolated** setup that intentionally selects the alternate named
development database:

```bash
bash scripts/setup-hr-database.sh --configure-connection
bash scripts/setup-hr-access.sh
dotnet run --project HrDashboard
```

Existing accounts do not need access setup repeated.

The access setup restores the pinned EF CLI tool and applies the existing Identity
migrations to DefaultConnection. It prompts locally for an email and password,
then creates or grants HRAdmin to that development account. An existing account
requires its current password. Credentials are not committed, printed or placed
in command-line arguments; the password is passed only to the child setup process.
This explicit account command works only in Development and is not an HTTP endpoint.
It confirms the chosen development account so testing does not require an email server.

Open the address printed by dotnet, normally `http://localhost:5175`. Sign in with
the account you just configured. If you were already signed in, sign out and back
in so your role claims refresh. Ordinary registration alone grants no HR access.

## Pages

| Page | Route | Access |
| --- | --- | --- |
| Workspace overview | `/` | Public welcome; HR metrics only for HRReader/HRAdmin. |
| Sign in / create account | `/Account/Login`, `/Account/Register` | Public account forms; registration still needs confirmation and role provisioning. |
| Import centre | `/imports/employees` | HRAdmin. |
| Batch review and preview | `/imports/employees/{batchId}` | HRAdmin. |
| Employee directory | `/employees` | HRReader or HRAdmin. |
| Employee overview and history | `/employees/{employmentId}` | HRReader or HRAdmin. |

The document dropdown separates Employee Snapshot, Leave Balances and Hours.
Hours and Leave route to their own upload/review pipelines. HR confirmed leave quantities are Days and Taken is for the reporting Period.
The snapshot as-of date must be selected explicitly; it no longer defaults to today.

The layout is responsive, with reusable page headings, metrics, status badges,
messages and empty states. Import/employee services remain in ClassLibrary;
Razor pages coordinate the UI rather than containing SQL. The existing three
solution projects and feature-folder grouping are preserved.

## First successful import

1. Open **Import centre** and download **Example CSV** from the upload guidance.
   The same synthetic sample is in `examples/employees.csv` in the repository.
2. Select **31/07/2026** as the export as-of date, choose **Comma**, then choose the CSV.
3. Click **Validate file**. This stages the file and opens its batch-review page.
4. Check the record preview, source date and valid/invalid counts.
5. Click **Publish records**. Publication checks existing identities and history
   inside the SQL transaction before saving anything.
6. Click **View employees**. It opens the directory at the source date, so the new
   snapshot is visible even when it is not today's date.
7. Open Alex Example. The page links both engagements with their separate employee
   codes. Jordan Sample remains a different person despite the recycled code.

The sample contains three engagements for two people. Workspace **Employee records**
counts engagements, not active headcount. The overview reports actual database
records/import status, with no fabricated workforce metrics.

## Negative and history checks

- ESS_APPR approvers may omit identity documents. Upload the same engagement at
  another source date to confirm that its internal PersonId remains linked.
  A monthly permanent employee with an empty termination date should validate.
- An active Sage record with a source termination date should show a planned end
  date, preserve Active status, and have no actual termination until Sage supplies
  a terminated record. N/A in an unused ID/passport field should not raise an issue.
- Dates may use `dd/MM/yyyy`, `yyyy/MM/dd` or `yyyy-MM-dd`; `2026/07/01` is 1 July 2026.
- Re-upload a previously rejected Review file after a parser update: it is
  validated again in the same batch, retaining its raw source and earlier issue history.
- Repeat the same file and source date: it returns the existing batch and cannot
  create duplicate records.
- In a copied CSV, clear one ID with no passport alternative. Validate it: the row
  and issue appear in batch review, and publication is unavailable. Upload a
  corrected file instead of editing authoritative Sage facts in the dashboard.
- Copy the sample and change Alex's current job-title code/label to a new value.
  Import it at **31/08/2026**. Open employee history: both snapshots should remain,
  and the job-title change should be marked as awaiting HR confirmation rather
  than automatically classified as a promotion.
- Use a different file for an already-published snapshot date: the reviewed
  correction requirement should block replacement. Older exports are also blocked
  after newer snapshots in normal mode; use explicit Historical mode for existing engagements.
- Preview filters and paging apply to source rows; issues display the first 200
  with their original row numbers. National IDs and passports stay out of the preview.

Hours now has its own CSV import and employee-profile view; see hours-import.md.
Leave has its own balance import, HR request capture and reporting module (leave-management.md). These pipelines do not parse Excel directly or automatically
classifies promotions.

## If an import fails

The error banner identifies the failed step, a safe error code and a reference.
The same reference is logged with the underlying exception in the server console.
Share the code and reference when reporting a problem; do not upload the employee
export or share connection strings/passwords for diagnosis.

- `HR-CONNECTION-CONFIG`: the HR connection setting is missing or malformed.
- `HR-SQL-2812`, `HR-SQL-208`, `HR-SQL-207`: a required procedure, table or column
  could not be found in the connected database. Check the connection target and
  deploy the current schema.
- `HR-SQL-4060`, `HR-SQL-4064`, `HR-SQL-18456`: SQL Server could not open the
  requested/default database or authenticate the application account.
- `HR-SQL--2`: a connection or command timed out.
- Other `HR-SQL-*` codes retain the SQL error number for investigation.
- `HR-FILE-READ`: reselect the CSV and retry.
- `HR-REQUEST`: consult the console entry with the matching reference.

For local database errors, verify the actual HrConnection target and publish the
matching SQL project there. The default setup uses a separate development target
and preserves your app connection. Follow the upgrade guide for legacy schemas. Production banners omit local setup commands. Infrastructure exception messages,
connection strings and stack traces are never copied into these banners.

## Automated and local verification

The automated suite covers source validation, upload service boundaries, input-file
selection/validation, publish interaction, HTTP access policies, batch-review states,
untrusted text encoding and development-only administrator provisioning. SQL model
compilation and the disposable database harness cover the new query procedures.
Component/HTTP tests use synthetic repositories and are not a substitute for this
full browser test against your own LocalDB instance. Browser layout inspection was
not completed in the build workspace; confirm the desktop/mobile views during
this local test.

## Compare months and import older files

1. Publish the identified employee baseline in normal employee-snapshot mode.
2. Select the complete older employee export and its actual source as-of date.
3. Enable Historical snapshot to link existing employees without requiring IDs
   or names in the old file. Employee code, engagement date and status must exist.
4. Validate, review and publish. An unknown binding or a conflicting supplied ID
   blocks publication with the row number. Add/resolve the baseline with HR first.
5. Check the overview's Reporting month control. It compares that month with the
   preceding month, displays each actual snapshot date and active-person count,
   and only shows a difference when both months have data. Missing months show
   Unavailable. Use complete lists; partial imports are not full workforce totals.
6. Open an employee profile. The current record remains current, older snapshot
   dates are retained, and absent historical attributes show Not supplied.

Snapshots already imported under an incorrect as-of date cannot reconstruct
missing months. A reviewed source correction is needed for an incorrectly dated
published batch; changing the date on another upload is not a correction workflow.

If a previously staged file shows MissingIdentity errors, its review page offers
Import as historical snapshot. That opens the import centre with historical mode
selected. Choose the actual source date and select/validate the file again; old
batch results do not change merely by refreshing. Publication stays blocked until
validation is clear. New date-format errors show a bounded, quoted source value
with non-ASCII formatting escaped, so the exact failed cell can be diagnosed
without sharing a full HR file. A plain `2/7/2012` is accepted as 2 July 2012.

HR validates passports. A real passport number can import without a country
column in normal employee mode as well as historical mode. Database setup now
automatically retires the removed country-code findings on unpublished employee
Review batches. Restart the app and reopen the batch: passport-only blockers
should be resolved and Publish should appear if no other issues remain, without
changing or re-uploading the export. Earlier findings retain resolution timestamps.
Passport values are not uppercased or reformatted.

## Workforce filters and import removal

- Open Employees. Verify status, Company Rule, cost centre, department,
  work schedule and remuneration filters. Apply dates/search and check that totals
  count all matches, not only the current 50-row page.
- Compare last month with this month, then use Now vs last December. A month
  without an import must be Unavailable; a known empty cohort must show zero.
- Source type and remuneration labels should appear in the list and profile/history.
  Verify office/shift classification against the explicit labels in workforce-reporting.md.
- As HRAdmin, open a batch, select Delete import, then cancel; nothing should change.
  Confirm removal instead: the normal list and reports must exclude it. Enable Show
  deleted imports for restoration, open it and confirm Restore import.
- A deletion affecting confirmed movement evidence must fail without partial changes.
  HRReader must remain unable to access the import route or perform removal.

## IIS mismatch and interrupted uploads

Recent-import failures now pause file selection/validation and preserve the error
reference. After fixing the connected database, Refresh should re-enable upload
and clear the error. Browser stream timeout/cancellation/read failures should show
a correlated retry message, clear the old selection and allow a fresh file retry
without an unhandled component exception. Check recent batches before retrying.

HR-SQL-8146 means the deployed procedure signature does not match the app. Update
the actual IIS HrConnection database with the complete matching SQL project; the
development setup script does not publish to IIS. See iis-deployment.md for the
read-only contract check and production log collection. Confirmed process exits
require server logs; a SQL list error alone does not diagnose an IIS crash.

## Selecting a file before validation

Selection must only display its filename/size and enable Validate when a source
date is present. It must not read contents, stage rows or publish. This also applies
to an Excel-named or oversized file; their actionable validation errors occur when
Validate is pressed. The file picker’s CSV accept filter is guidance, not validation.

Visual Studio Output now includes HR employee file selection received/complete
markers with no filenames/content. If the app stops, capture the exception/exit code
and whether these markers appeared. Paused debugging, a disconnected circuit and
a terminated worker process require different fixes. See design-review.md.

For the selected MSSQLLocalDB/HrDashboardDb target, run disposable SQL validation
with `bash scripts/setup-hr-database.sh --checks-only`; keep app connection settings
unchanged and publish the HR schema separately to the working database.

## Single type, canonical status and financial year

- Company must be absent from filters and the employee table; Employee type must
  show Company Rule. A legacy Employment Type header is a fallback alias only.
- Import New at one date and Active at a later date. Both snapshots show Active;
  the raw imports still retain their original values.
- The current financial year is 2026/27, beginning 1 July 2026. Select another
  year/date to view older retained snapshots, or enable Show all retained history
  on an employee profile. No import cutoff is imposed.
- Backfill a July snapshot missing ID and DOB in Historical mode after the baseline
  is published. Confirm the same PersonId/EmploymentId is used and DOB is retained.
  Unknown bindings must require review rather than creating anonymous people.

## Test hours next

Follow hours-import.md to deploy the complete matching SQL project to the existing
HR database. From Import centre choose Hours, select layout/format/period and use
the synthetic examples. Validate/review the source-to-minutes conversion and
employee profile link, then publish explicitly. Unknown employees must remain
Review until their employee import is published and links are rechecked. Verify
Hours history on the correct employment engagement, July/all-history filtering,
and reversible hours removal. Work Date rows support dated filtering; a monthly
aggregate must not be displayed as an exact daily/weekly result.
