# Hours import and employee links

Hours CSV import supports salaried office, salaried 0.5 shift and contract Sage layouts,
plus the earlier clocking layout for compatibility. Employee imports remain a
separate workflow. No new application packages are required.

## Update the existing database first

Keep the working **`(localdb)\MSSQLLocalDB / HrDashboardDb`** connection and the
separate Identity database. Stop the app before pulling/building. Back up the HR
database, then run the isolated checks in Git Bash:

```bash
git pull --ff-only
bash scripts/setup-hr-database.sh --checks-only
```

The checks write synthetic data only to HrDashboardTests_SingleCompany on the
separate HRDashboard2025 instance. They now exercise real hours staging/publication,
engagement binding, decimal precision, overlap rejection, date filters and removal.
They do not deploy to the working database or change HrConnection.

If the working database still has the legacy Company/EmploymentType tables, finish
[the earlier single-company migration](single-company-upgrade.md) first. For an
already single-company database, run
**DashboardDatabase/Migrations/002_HoursPrecision.sql** in HrDashboardDb before
generating the deployment plan. It alters the old integer minute column in place,
preserves existing values/keys and is safe to run again. In Visual Studio, open
a query on that database and execute the file; with SQL Command Line Utilities
installed, Git Bash can run:

```bash
sqlcmd -S '(localdb)\MSSQLLocalDB' -d HrDashboardDb -E -b -i DashboardDatabase/Migrations/002_HoursPrecision.sql
```

A fresh database needs only the new SQL project. The explicit precision upgrade
is needed because DacFx otherwise blocks the type change on a populated table.
Keep the app stopped through migration and publication. If publication fails
after the migration commits, finish deploying the matching package or restore
the backup with the previous app version before restarting.

Build the current package and generate a script for the actual working target:

```bash
dotnet tool restore --configfile NuGet.Config
dotnet build tests/DatabaseValidation/DatabaseValidation.sqlproj
mkdir -p artifacts/database
MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' dotnet tool run sqlpackage -- /Action:Script /SourceFile:tests/DatabaseValidation/bin/Debug/DatabaseValidation.dacpac '/TargetConnectionString:Server=(localdb)\MSSQLLocalDB;Database=HrDashboardDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True' /OutputPath:artifacts/database/hours-upgrade.sql /p:BlockOnPossibleDataLoss=True /p:DropObjectsNotInSource=False /p:DropExtendedPropertiesNotInSource=False
```

Review that script, then publish the same package/target:

```bash
MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' dotnet tool run sqlpackage -- /Action:Publish /SourceFile:tests/DatabaseValidation/bin/Debug/DatabaseValidation.dacpac '/TargetConnectionString:Server=(localdb)\MSSQLLocalDB;Database=HrDashboardDb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True' /p:BlockOnPossibleDataLoss=True /p:DropObjectsNotInSource=False /p:DropExtendedPropertiesNotInSource=False
```

Visual Studio Publish is an alternative; select that same server/database and
retain the safety properties. The update adds hours procedures, batch settings,
source quantity/row lineage, and widens MinutesQuantity from int to decimal(18,4).
Existing integer values fit that wider type; new nullable lineage fields preserve
legacy records without inventing their source values. New fields are appended to
preserve column order; the prepared upgrade plan does not rebuild HR tables. No
employee/history table is recreated or cleared. Run `scripts/verify-hr-database.sql`
in the connected HR
database, then build/restart the app using your working launch method.

If hours imports are already installed with decimal minutes, this layout update
needs the current SQL package published again (updated layout constraint, staging
and publication procedures). No additional precision migration is required.
Pulling/building the app alone does not update the connected database.

## Import workflow

1. Publish the employee baseline first, including relevant terminated engagements.
2. Open **Import centre → Hours**, or `/imports/hours`.
3. Choose the layout, quantity format, actual period start/end and CSV delimiter.
4. Select a UTF-8 CSV and click **Validate hours**. Selection alone does not read it.
5. Review source row numbers, linked employee profiles and each source quantity's
   equivalent minutes. A Review batch cannot publish.
6. For unknown employees, import their employee records then click **Recheck
   employee links**. Other source errors remain blocked. An unpublished file can
   be re-uploaded with corrected format/period settings; raw rows and staging IDs
   are retained. Corrected file contents produce a different batch.
7. Click **Publish hours**, then open the employee link. **Hours history** shows
   the saved quantities for that engagement. It follows the profile's July-start
   history filter and Show all retained history control.

| Layout | Required columns |
| --- | --- |
| Salaried (office hours) | EmployeeCode, OT1, Sun15, SunOT, PPH1, PPH2 |
| Salaried 0.5 (shift) | EmployeeCode, OT1, Sun15, SunOT, PPH1, PPH2 |
| Contract | EmployeeCode, Norm, OT1, Sun15, SunOT, PPH1, PPH2 |
| Legacy clocking | Employee Code, Normal Hours, Over Time_15, Sunday_15, Sunday_2 |

EmployeeCode and Employee Code are both accepted; Sun OT is accepted for SunOT.
Office and shift share headings but retain the chosen layout on the batch. Layout
selection does not change the employee snapshot's Company Rule. Select Contract
when Norm is present; salaried selection blocks such files to avoid dropping normal
hours. Keep headings on the first CSV row and choose comma or semicolon to match
the file. A likely delimiter mismatch produces a specific correction message.
Date Engaged and Work Date are optional. Dates use dd/MM/yyyy (including d/M/yyyy),
yyyy/MM/dd or yyyy-MM-dd. Work Date must belong to the selected period. Source
rows without it are period totals, not fabricated daily records. Extra columns
stay in raw source JSON. IDs/passports/DOB are not required for hours.

Blank quantities remain missing; explicit zeros are retained. There must be at
least one supplied quantity per row. Selected-layout column headings are required.
CSV limits are 5 MB and 20,000 source rows; quoted delimiters are supported.

## Formats and category meaning

| Selected format | Example | Saved equivalent |
| --- | --- | --- |
| H.MM | 138.02 | 8,282 minutes (138h 02m) |
| H.MM | 149.3 | 8,970 minutes (149h 30m) |
| H.MM | 0.53 | 53 minutes |
| Decimal hours | 0.53 | 31.8 minutes |
| Decimal hours | 0.0001 | 0.006 minutes |
| Decimal hours | 74.70 | 4,482 minutes |
| Decimal hours | 2.62 | 157.2 minutes |

H.MM permits at most two decimal places, with a minute part 00–59. Decimal hours
permits at most four decimal places. Use a dot; thousands separators, negative
adjustments and unrecognised values require review. No conversion rounds or guesses
an invalid H.MM value such as 6.62. Correct the source or choose its true decimal
format. If one file mixes formats between columns, obtain a consistent export
rather than guessing individual values.

The three Sage layouts share SAL_* codes for OT1, Sun15, SunOT, PPH1 and PPH2.
Contract adds SAL_NORMAL (Norm). This prevents uploading the same employee/period
under another Sage layout to duplicate OT/Sunday/PPH quantities. Legacy clocking
keeps its existing CLOCK_* codes; its old facts are not renamed or reinterpreted.
Values such as 74.70, 2.62 and 0.72 are invalid H.MM. Choose Decimal hours only
when that matches the source's actual representation; formats remain explicit.
HoursCategory.QuantityBasis is SourceReported: Sunday/PPH/overtime quantities may
already represent paid premiums. The importer does not multiply them by 0.5, 1.5
or 2 or add them into a worked-time grand total. Payroll rate/basis mappings and
historical cost-centre allocation need a separate confirmed reporting contract.

## Safe employee matching

The database stores **EmploymentId**, with PersonId reached through Employment.
Employee Code is the source matching value, not the hours foreign key.

- Without Work Date, match code to engagements overlapping the chosen period.
- With Work Date, match code to the engagement covering that day.
- Date Engaged, when supplied, selects the exact code/engagement binding and still
  must fit the hours dates. Reappointments keep separate employee codes/engagements.
- A published employee snapshot must exist for the candidate. Missing or multiple
  candidates create review issues; names never create or merge employees.
- Actual termination bounds the interval; planned contract end dates do not.
  An employee now terminated can still receive their correctly dated historical hours.

SQL rechecks links during publication under serializable locks. An employee record
changed after staging may therefore require Recheck employee links before retry.
Hours imports never edit Person, Employment or employee snapshots.

## Duplicates, history and removal

An exact file/end-date/settings reimport reuses its batch; repeat publication is a
no-op. A published file cannot silently change its format or period. Different
files cannot replace employee/category dates, overlap existing period totals, mix
period totals with dated entries for the same category, or duplicate a work date
through another period key. Conflicts roll back the entire publication.

HRAdmin can delete/restore an hours batch with confirmation. Deletion excludes its
facts from employee hours history but keeps raw rows, quantities, bindings and audit
metadata. Re-upload does not restore it. Retained keys stay reserved, so deletion is
not a correction mechanism. Restoring a Review batch does not clear its errors.

Monthly totals cannot support an exact daily/weekly breakdown or be prorated across
partial ranges. Employee hours queries include a total only when its complete
period lies inside the filter; dated rows use Work Date. The profile pages results
in groups of 100 and keeps categories separate. Changing the selected engagement
shows that engagement's own hours, not another appointment's quantities.

## Verification boundary

Parser, upload, authorization, interaction and employee-profile tests run without
SQL Server. The expanded SQL harness builds here but must be run against the
isolated Windows LocalDB target before treating publication as runtime-verified.
No actual HR exports are committed; download examples use synthetic EX002 from
the employee sample. Use H.MM for the clocking example and Decimal hours for the
salaried and contract examples. Leave balance import and days-taken reporting are documented in leave-management.md. Direct Excel ingestion remains later work.
