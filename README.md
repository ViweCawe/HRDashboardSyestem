# HR Dashboard

Internal HR reporting built with the existing Blazor Interactive Server application, SQL Database Project and .NET class library.

## Upgrade an existing database

Keep the working **`(localdb)\MSSQLLocalDB / HrDashboardDb`** connection. This release
removes Company/EmploymentType tables and needs an explicit transactional migration
**before** complete SQL project publication. Follow the [upgrade guide](docs/single-company-upgrade.md).
Use `bash scripts/setup-hr-database.sh --checks-only` for isolated SQL checks;
it does not migrate the working database or change its connection.

## Implemented in this first slice

- Phase 1 SQL tables and matching C# models for people, employment, dated employee snapshots, detected changes, hours, leave and import lineage.
- Employee CSV validation, staging, issue review and transactional publication using Dapper and stored procedures.
- Employee search, filters and dated workforce comparisons; Company Rule is the sole employee type, with canonical Active/Terminated status (New maps to Active).
- July-start financial-year defaults and employee snapshot/change history, with earlier history retained and selectable.
- Reappointments link a new employee code and EmploymentId to the existing PersonId. A recycled code cannot merge different people.
- Exact file/date reimports reuse the original batch; republishing it is a no-op.
- HRReader/HRAdmin access policies. Registration alone grants no HR access.

Hours and leave CSV imports link to employee engagements with staged review and explicit publication. HR confirmed leave Days/Period Taken. Leave Management shows actual Leave Definition Codes as dynamic days-taken matrix columns with period/department/cost-centre filters and optional source balance history. Hours has a person-level summary with expandable source details. Visual Reporting (`/reports`) compares department leave/hours using pie, bar and line charts. Leave requests have been removed from the application. Dashboard owns workforce/leave analytics, with filtered workforce pie, line and grouped bar charts; Employees contains the directory and employee KPIs, with Details/Leave/Hours tabs on individual records. See [leave-management.md](docs/leave-management.md) for workflows, metric definitions and the required database publication. Direct Excel parsing, Sage write-back and remaining profile/ER modules are later work.

## Test the Blazor import pages

For a fresh isolated setup that intentionally selects HRDashboard2025/HrDashboardDev:

```bash
bash scripts/setup-hr-database.sh --configure-connection
bash scripts/setup-hr-access.sh
dotnet run --project HrDashboard
```

The access script prompts for your own local HRAdmin credentials. Then sign in,
open **Import centre**, download the example CSV and test upload, validation,
review and publication. The [UI testing walkthrough](docs/ui-import-testing.md)
includes source dates, expected results and history checks.

## Run locally

For Windows Git Bash with SQL Server 2025 LocalDB installed, the database setup is:

```bash
bash scripts/setup-hr-database.sh
```

This uses a separate named `HRDashboard2025` instance, runs the real SQL checks in
`HrDashboardTests_SingleCompany`, then publishes `HrDashboardDev` if the checks pass.
It preserves all app connection settings by default. `--checks-only` skips development
publication; `--configure-connection` explicitly selects this named development
database in user secrets. The default LocalDB instance and Identity remain unchanged. It does not create or grant application user roles.
See [database setup](docs/database-next-steps.md) for the manual equivalent and
validation limits. The original SSDT project can still be built/published in Visual Studio.


1. Open `HrDashboardApp.slnx` in Visual Studio 2026 with .NET 10 and SQL Server Data Tools installed. The existing SQL project and portable validation project target SQL Server 2019 (Sql150), matching the selected SSDT setting. The named development LocalDB instance remains SQL Server 2025. Review the publish script before deploying to an existing database.
2. For a fresh database, build and publish `DashboardDatabase`. For a legacy database, follow the one-time upgrade guide first. Do not let EF migrations manage the `hr` schema.
3. Configure the connection strings with user secrets from the repository root:

   ```powershell
   dotnet user-secrets set "ConnectionStrings:HrConnection" "Server=(localdb)\HRDashboard2025;Database=HrDashboardDev;Trusted_Connection=True;TrustServerCertificate=True" --project HrDashboard
   ```

   The template's `DefaultConnection` remains the separate Identity database. For a full SQL Server instance replace the server name accordingly.
4. Apply Identity migrations: `dotnet ef database update --project HrDashboard` (install a compatible EF CLI tool if needed). Register and confirm a development account using the template's confirmation flow.
5. In the **Identity database**, review and run `scripts/Grant-HrRole.sql` with that existing user's ID and either HRAdmin or HRReader. No first-user administrator is assigned automatically.
6. Run the `HrDashboard` project. HRAdmin sees **Employee imports**. Upload a UTF-8 CSV with the correct export as-of date, review issues, then publish. Use **Employees** to view engagements and history.

Use synthetic records in this public repository. Keep real employee exports and connection credentials outside source control.

## Validation

```powershell
dotnet build HrDashboard/HrDashboard.csproj
dotnet test tests/HrDashboard.Tests/HrDashboard.Tests.csproj
```

Build `DashboardDatabase` with SSDT in Visual Studio. A portable DacFx model build can also validate the exact SQL sources without converting the original SSDT project:

```powershell
dotnet build tests/DatabaseValidation/DatabaseValidation.sqlproj -p:UseTaskHostFactory=false
```

Database behaviour checks require a separately published, disposable SQL database. See `tests/HrDashboard.DatabaseChecks/README.md`. Successful model compilation does not establish runtime import behaviour.

Read [architecture](docs/architecture.md), [database rules](docs/database.md), and [the employee CSV contract](docs/employee-import.md) before extending the implementation.

Package references are already included. See [packages and restore troubleshooting](docs/packages.md) for the package inventory and Git Bash steps to resolve NU1100 source-mapping errors using the repository's `NuGet.Config`.

To repeat Phase 1 verification in Git Bash, run `bash scripts/verify-phase-one.sh`. The database-project handoff and instance/version checks are in [database next steps](docs/database-next-steps.md).

Monthly employee snapshots: choose the source as-of date explicitly in Import
centre. Historical mode can backfill older files without ID columns by linking
existing code/engagement-date records. The overview compares imported
monthly statuses. See docs/ui-import-testing.md for the baseline-first workflow
and its coverage limits. Hours and Leave have separate import/review workflows. See [Leave Management](docs/leave-management.md).

### Workforce view and import removal

Employees now includes source-based status/type/cost-centre/department/schedule
filters, full headcounts, selectable comparison dates, category charts and source
details. HRAdmin can delete imports from reporting and restore them from the import
centre, preserving source audit and confirmed movement evidence. Before deploying this release to an existing database, follow the
[one-time single-company upgrade](docs/single-company-upgrade.md).
See [workforce reporting](docs/workforce-reporting.md) for usage, counts and limits.

For an IIS deployment, publishing app files and updating the connected HR database
are separate steps. The local setup script configures only development LocalDB.
See [IIS deployment and import troubleshooting](docs/iis-deployment.md), especially
for HR-SQL-8146 (older stored-procedure parameters). The read-only
`scripts/verify-hr-database.sql` checks the IIS target without reading employee data.

If your existing HR database is `(localdb)\MSSQLLocalDB / HrDashboardDb`, keep
HrConnection pointed there and publish DashboardDatabase to that same target. Use
`bash scripts/setup-hr-database.sh --checks-only` to run disposable checks without
publishing a different development database or changing the app connection.
See the [source design review](docs/design-review.md) for alignment and remaining gaps.

### Formatting and source checks

Use `bash scripts/format-code.sh` to format authored C#, and
`bash scripts/format-code.sh --check` to check formatting without changes. Visual
Studio reads `.editorconfig`; use Ctrl+K, Ctrl+D for Razor document formatting.
`bash scripts/verify-phase-one.sh` checks unresolved conflicts/markers and formatting
before building/testing. Local merge conflicts must be resolved before pulling
further updates; repository formatting cannot resolve unseen local edits.

### Hours import

Choose Hours in Import centre, select the clocking/salaried layout, H.MM/decimal
format and reporting period, then validate and review employee links before
publishing. Published quantities appear under Hours history on the linked employee
engagement. Publish the matching SQL project to your existing HrConnection database
before using these pages. See [hours import and deployment](docs/hours-import.md).
