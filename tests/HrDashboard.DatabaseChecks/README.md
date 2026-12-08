# Opt-in SQL behaviour checks

The console writes synthetic fixtures and refuses any database name not beginning
`HrDashboardTests_`. Never point it at working HR, Identity or production data.

From Git Bash, run `bash scripts/setup-hr-database.sh --checks-only`. This builds
and publishes the current SQL project to the dedicated
`(localdb)\HRDashboard2025 / HrDashboardTests_SingleCompany` database and executes
the checks. No development schema or app connection is changed in checks-only mode.
The earlier HrDashboardTests_Local fixtures are left alone.

Alternatively, publish the current schema to a fresh disposable database, then run:

```bash
export HR_TEST_CONNECTION='Server=(localdb)\HRDashboard2025;Database=HrDashboardTests_SingleCompany;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True'
dotnet run --project tests/HrDashboard.DatabaseChecks
```

A successful run must print PASS results and exit zero. Fixtures remain available
for inspection; remove only the disposable database when finished. If a deliberately
simulated legacy-schema scenario fails, inspect/recreate only that disposable DB
before retrying. Do not repurpose it for real records.

Scenarios cover person/reappointment/recycled-code binding, atomic rollback,
file/date idempotency, dated snapshots and friendly history, no inferred promotion,
confirmed transfers, Company Rule/type changes, New→Active classification,
full counts beyond pagination, combined filters, missing versus empty/future
cohorts, July history filtering without deletion, historical missing ID/DOB,
unknown/conflicting bindings, same-date correction rejection, document-free ESS
approvers, passport text and ambiguity, retired passport-review upgrades, audited
import delete/restore and confirmed-evidence protection.

The harness also reconstructs synthetic legacy Company/EmploymentType columns,
executes the actual standalone migration, then applies the new canonical-status
constraint and actual post-deployment script. It checks retained counts/keys/raw
source, copied legacy type-only values, canonical statuses, removed duplicate
tables and repeatability. This does not upgrade the working HR database.

The tests use real Dapper repositories and stored procedures. Successful C# and SQL
model builds alone are not live SQL validation. For the actual database deployment,
follow [the upgrade guide](../../docs/single-company-upgrade.md).

HoursDatabaseChecks adds real Dapper/SQL scenarios for both layouts, H.MM and decimal
precision, reappointments/recycled codes, unknown-employee recheck, raw lineage,
metadata idempotency, overlapping periods/work dates, invalid conversion rollback,
partial-range limits, audited delete/restore and reserved keys. It runs only in
the disposable database alongside the existing employee/migration checks.

The hours checks also exercise 002_HoursPrecision.sql: a no-op on the current
table and the same script logic on a synthetic legacy fixture table. They verify
in-place type conversion, identity/value preservation, idempotency and refusal
to rewrite negative legacy data. The working database is never targeted.


Organization report checks cover the days-taken leave matrix (including totals beyond a page, distinct source codes, historical department/cost-centre assignment and partial-period exclusion), all-employee Hours filters/totals, and filtered workforce line/pie source counts. Leave-request UI/repository workflows are retired; stored SQL audit definitions remain retained. The harness compiles on this environment; executing these scenarios requires the explicitly disposable SQL database described above.


Person-level hours summaries are checked separately from full source-record drill-down. Department visual checks cover actual source quantities, historical transfers, source-code filters, missing hours and monthly gaps. These scenarios require the disposable live database; compile-only checks do not execute SQL.
