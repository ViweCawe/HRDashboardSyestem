# Single-company and Company Rule upgrade

This release uses **Company Rule as the only employee type**, removes the operational
Company and EmploymentType tables, and classifies Sage New as Active. The raw import
remains unchanged. Reporting defaults to the financial year beginning 1 July;
older history is retained and can be selected explicitly.

## Existing working database

The selected working database is **`(localdb)\MSSQLLocalDB / HrDashboardDb`**.
Keep `HrConnection` pointed there. Do not change `DefaultConnection` or Identity.
The local setup script uses a different instance/database and does not upgrade
this working database.

1. Stop the app and take a restorable backup of the selected HR database using
   your SQL tools. Keep the previous application/deployment package with it.
2. Pull the branch and run the isolated checks:

   ```bash
   git pull --ff-only
   dotnet test tests/HrDashboard.Tests/HrDashboard.Tests.csproj
   bash scripts/setup-hr-database.sh --checks-only
   ```

   The SQL checks write only synthetic fixtures to
   `(localdb)\HRDashboard2025 / HrDashboardTests_SingleCompany`.
   They exercise the actual migration against synthetic legacy tables. A failure
   must be resolved before upgrading the working database. The older disposable
   HrDashboardTests_Local database is left alone.
3. Run **`DashboardDatabase/Migrations/001_SingleCompany.sql`** in **HrDashboardDb**.
   In Visual Studio SQL Server Object Explorer, open a query on that database,
   check `SELECT @@SERVERNAME, DB_NAME();`, then open/paste and execute the script.
   If SQL Command Line Utilities (`sqlcmd`) are already installed, Git Bash can run:

   ```bash
   sqlcmd -S '(localdb)\MSSQLLocalDB' -d HrDashboardDb -E -b -i DashboardDatabase/Migrations/001_SingleCompany.sql
   ```

   The migration runs in a transaction and rolls back on an error. Do not continue
   to publication after an error. It returns harmlessly when already applied.
4. **Before restarting the app**, publish the complete updated SQL project to
   this same database. The migration removes legacy columns; the matching stored
   procedures and canonical-status constraint must deploy next. Use Visual Studio
   Publish / Generate Script, or the pinned SqlPackage tool in Git Bash:

   ```bash
   dotnet tool restore --configfile NuGet.Config
   dotnet build tests/DatabaseValidation/DatabaseValidation.sqlproj
   mkdir -p artifacts/database
   MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' dotnet tool run sqlpackage -- /Action:Script /SourceFile:tests/DatabaseValidation/bin/Debug/DatabaseValidation.dacpac '/TargetConnectionString:Server=(localdb)\MSSQLLocalDB;Database=HrDashboardDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True' /OutputPath:artifacts/database/working-upgrade.sql /p:BlockOnPossibleDataLoss=True /p:DropObjectsNotInSource=False /p:DropExtendedPropertiesNotInSource=False
   ```

   Review `artifacts/database/working-upgrade.sql`. Then publish to the same target:

   ```bash
   MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' dotnet tool run sqlpackage -- /Action:Publish /SourceFile:tests/DatabaseValidation/bin/Debug/DatabaseValidation.dacpac '/TargetConnectionString:Server=(localdb)\MSSQLLocalDB;Database=HrDashboardDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True' /p:BlockOnPossibleDataLoss=True /p:DropObjectsNotInSource=False /p:DropExtendedPropertiesNotInSource=False
   ```

   Keep the safety properties as shown. In Visual Studio Publish Advanced options,
   also disable Drop extended properties not in source to retain legacy audit metadata. The standalone migration is intentionally
   separate from DACPAC pre/post deployment: its schema conversion must finish
   **before** SqlPackage generates the new deployment plan. Fresh databases need
   only the new SQL project, with no legacy migration.
5. Run `scripts/verify-hr-database.sql` in HrDashboardDb, build the app and restart
   using your working launch method. Confirm Company is absent from filters,
   employee type uses Company Rule, New is Active and earlier history is available
   through **Show all retained history** or an earlier date/year.

If publication fails after the migration commits, keep the app stopped. Fix and
republish the matching SQL project, or restore the backup together with the prior
app version. The migration and DACPAC publication are separate transactions.

## What the conversion preserves

- PersonId, EmploymentId, snapshot rows/dates, raw/normalized source JSON and batch
  lineage remain. Identity is outside its scope.
- Company Rule is authoritative. Where a legacy snapshot has only Employment Type,
  its code/label is copied into Company Rule before the duplicate column is removed.
  Conflicting fallback codes, multiple companies, overlapping engagement keys,
  unmapped statuses or affected confirmed events stop the migration for review.
- Company metadata is retained as a database extended property. The company column
  in an export is optional source metadata, not an operational dimension.
- Legacy New status assignments become A / Active. End dates on newly active
  snapshots become planned ends; matching latest employment ends are updated too.
  Conflicting dates, confirmed end-date evidence or recycled-code conflicts block
  the transaction for HR review. Unconfirmed type/status
  comparisons are rebuilt by the new post-deployment script; source dates are not
  changed. Original New text remains in raw source evidence.

## July snapshots without identity or DOB

Publish the most complete identified baseline first. For older exports, select
**Historical snapshot — link existing employees only** and the actual source date.
Employee Code + Date Engaged must identify an existing engagement. IDs and DOB may
be absent; an existing person's DOB is retained, not overwritten with a blank.
Unknown/ambiguous bindings require review, never name-only matching or fabricated
identities. Re-employed people retain PersonId and have separate employee codes.

The financial year is **1 July–30 June** (currently 2026/27). This is a display
default, not an import cutoff or history-deletion rule. Missing monthly exports
remain Unavailable rather than zero. Older snapshots stay selectable for audit
and cross-year comparisons.

## Validation boundary

Application tests and SQL model compilation can run without SQL Server. The
Windows LocalDB behaviour checks and the working-database upgrade must still be
run locally; a successful model build is not proof that a live migration succeeded.
