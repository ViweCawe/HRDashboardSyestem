# IIS application and HR database deployment

## HR-SQL-8146 when loading recent imports

The application calls `hr.spEmployeeImport_List @IncludeDeleted`. SQL Server 8146
means the procedure being executed accepts no parameters. The IIS-connected
HR database still has an older import contract, or HrConnection targets a different
database from the one updated locally. Publishing application files does not deploy
the SQL project.

The local setup script updates only `(localdb)\\HRDashboard2025 / HrDashboardDev`
and preserves existing app connection settings by default. Only the explicit
`--configure-connection` mode selects that target in user secrets. That does not configure an
IIS Production application. Check the deployed site's HrConnection using its
configuration provider/environment, including `ConnectionStrings__HrConnection`.
Environment settings can override JSON settings. Do not change DefaultConnection
or move the Identity database while diagnosing the separate HR connection.

## Identify and verify the target

Identify only Server and Database locally; do not paste credentials/full connection
strings into chat, logs or Git. In SSMS, connect to that actual server/database using
a deployment account, open `scripts/verify-hr-database.sql` and execute it.
It reads server/database identity and schema metadata only. All required entries
should be Present, including `hr.spEmployeeImport_List.@IncludeDeleted` and the
new ImportBatch deletion fields. Insufficient metadata permissions can also hide
objects, so run the check with the deployment account rather than assuming absence.
The current SQL projects target SQL Server 2019 / Sql150, matching the selected
SSDT target. The dedicated development instance remains SQL Server 2025 LocalDB.
Verify the real target version before generating a deployment plan.

## Confirmed local target and IIS Express

The selected working target is `(localdb)\MSSQLLocalDB / HrDashboardDb`.
Keep HrConnection pointed there, and publish the current DashboardDatabase project
to the same server/database. To run synthetic SQL checks separately, use
`bash scripts/setup-hr-database.sh --checks-only`; this preserves the working
connection and skips publishing the other development database. The default setup
mode still publishes HrDashboardDev but no longer changes connection settings.
Only use --configure-connection if intentionally selecting that other database.

Restart the IIS Express profile in Visual Studio after app/configuration updates.
The repository includes an IIS Express launch profile; `dotnet run --launch-profile
http` runs Kestrel instead and does not restart IIS Express.

A full IIS app pool runs under its configured identity. LocalDB instances are
user-scoped, so a matching connection-string name alone does not establish that a
service identity resolves the same instance. A running site that already connects
must still use the same physical target being updated; verify with the metadata
script. Do not rewrite authentication/connection secrets while fixing this schema
contract. For a published IIS site, republish the changed application output and
restart its pool after the matching database update.

## Deploy the complete matching schema

Stop the IIS site while updating a mismatched app/database pair. Use the complete
current SQL project, not a one-procedure patch: workforce functions, batch columns,
constraints and several stored procedures changed together. Generate and review
the deployment script against the confirmed target before publishing, following the
existing database backup/deployment process.

Visual Studio: DashboardDatabase → Publish → select the actual IIS HR database →
Generate Script, review the plan, then Publish. Preserve data-loss protection and
keep DropObjectsNotInSource false.

Alternatively, from Git Bash with an authorized Windows-authenticated deployment
account and a trusted SQL Server certificate:

```bash
dotnet tool restore --configfile NuGet.Config
dotnet build tests/DatabaseValidation/DatabaseValidation.sqlproj -m:1
read -r -p 'IIS HR SQL Server: ' hr_iis_server
read -r -p 'IIS HR database: ' hr_iis_database
hr_iis_connection="Server=${hr_iis_server};Database=${hr_iis_database};Integrated Security=True;Encrypt=True"
mkdir -p artifacts/database
MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' dotnet tool run sqlpackage -- /Action:Script "/SourceFile:tests/DatabaseValidation/bin/Debug/DatabaseValidation.dacpac" "/TargetConnectionString:$hr_iis_connection" /OutputPath:artifacts/database/iis-deployment.sql /p:BlockOnPossibleDataLoss=True /p:DropObjectsNotInSource=False
```

Review `artifacts/database/iis-deployment.sql` and verify its target. After accepting
the concrete plan, publish with the same connection and options:

```bash
MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' dotnet tool run sqlpackage -- /Action:Publish "/SourceFile:tests/DatabaseValidation/bin/Debug/DatabaseValidation.dacpac" "/TargetConnectionString:$hr_iis_connection" /p:BlockOnPossibleDataLoss=True /p:DropObjectsNotInSource=False
unset hr_iis_connection
```

For another authentication method, use the approved deployment credentials/tooling;
do not commit a publish profile containing passwords. Do not run the synthetic
behaviour harness against the IIS database: it is restricted to disposable tests.
LocalDB checks run through `bash scripts/setup-hr-database.sh --checks-only` before deployment;
they are not an IIS database publisher.

Publish the matching application build using the existing self-contained/folder
profile, copy the complete publish output to the stopped site (preserving its
protected configuration), then start it again. `dotnet run` and launchSettings.json
operate the development server; they do not update the IIS site's published files.
Rerun the read-only verification, sign in and Refresh recent imports before uploading.

## Upload interruption and logging

The import centre pauses uploads while recent imports cannot load, retaining the
correlated error instead of presenting an empty first-import state. Refresh resumes
upload only after that query succeeds. This is not a complete deployment preflight;
use the metadata check for the remaining contract.

File transfer/staging now has a two-minute cancellation token and handles browser
stream timeouts, cancellations and JavaScript read failures. These clear the stale
file selection and provide a safe reference/retry message. Check recent batches
before retrying an interrupted operation: a response can be interrupted after a
successful stage, and exact file/date re-upload remains idempotent. The 5 MB file
limit and server-side validation remain enforced.

Error 8146 diagnoses the recent-list SQL failure. It does not establish why an IIS
worker process exited, if one actually exited. If uploads still disconnect after
schema alignment, inspect the correlated server log and Windows Event Viewer.
Use the reference (for the reported failure, `8ef265063ddd`) to find the exception
and any subsequent circuit/process errors; share only the relevant sanitized stack.

For temporary IIS stdout logging, create a restricted logs directory writable by
the app-pool identity and set the existing web.config aspNetCore attributes
`stdoutLogEnabled="true"` and `stdoutLogFile=".\logs\stdout"`. Preserve the other
existing attributes/process path. Reproduce once, inspect the newest log, then
set stdoutLogEnabled false again. Keep the Production environment and avoid
exposing detailed errors or database credentials in the browser. No IIS process
restart/upload check is claimed by component tests.

Primary references:
- [SQL Server error 8146](https://learn.microsoft.com/en-us/sql/relational-databases/errors-events/database-engine-events-and-errors-8000-to-8999?view=sql-server-ver17)
- [ASP.NET Core configuration](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/?view=aspnetcore-10.0)
- [Blazor upload troubleshooting](https://learn.microsoft.com/en-us/aspnet/core/blazor/file-uploads?view=aspnetcore-10.0#troubleshoot)
- [IIS troubleshooting and stdout logging](https://learn.microsoft.com/en-us/aspnet/core/test/troubleshoot-azure-iis?view=aspnetcore-10.0)

## File selection completes, then only the Visual Studio process exits

Observed evidence: the selection-received and selection-complete markers appear,
with database ready true; the process then exits -1 without a shown exception.
The user reports successful validation/publication when running the same app from
Bash. This narrows investigation to differences in Visual Studio's launch/debug
session; exit -1 alone does not prove which component ended the process.

The HTTPS redirect-port warning on the http profile means no HTTPS port was
discovered, so redirect does not occur. It does not terminate the application.
Use the existing https profile when intentionally testing HTTPS; do not disable
production HTTPS handling to treat this development warning as a crash.

A new `http-manual-browser` launch profile uses the same Project/Kestrel HTTP URL
and Development environment, with launchBrowser false. Stop the Bash/other app
instance first, select this profile in Visual Studio, press F5, then open
http://localhost:5175 manually in a normal browser window. This separates browser
launch integration from server-side C# debugging. It is a diagnostic/workaround
profile, not a confirmed fix for the reported Windows termination.

If it still exits, run the same profile with Ctrl+F5 (Start Without Debugging) and
compare. If only F5 fails, test disabling Enable JavaScript debugging for ASP.NET
(Chrome and Edge) under Tools → Options → Debugging → General, then restart the
debug session. This changes browser-script debugging; C# server debugging remains
separate. A successful comparison provides evidence; do not infer the cause from
the generic process-exit code. Capture a managed exception/call stack or relevant
Windows Application/.NET Runtime event if termination continues.

References for this distinction:
- [HTTPS port discovery](https://learn.microsoft.com/en-us/aspnet/core/security/enforcing-ssl?view=aspnetcore-10.0#port-configuration)
- [Visual Studio browser-script debugging options](https://learn.microsoft.com/en-us/visualstudio/javascript/debug-nodejs?view=visualstudio#debug-client-side-script)

## Single-company schema release

On an existing database, apply the [single-company upgrade](single-company-upgrade.md)
before deploying this app version. Back up and stop the site, run the standalone
conversion against the actual HrConnection database, then publish the complete
SQL project there before restarting. The default local setup target is separate.
Do not change the site connection merely to make it match a setup example.
