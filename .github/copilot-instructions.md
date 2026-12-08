# HR Dashboard repository instructions

- Preserve the existing three projects and feature folders. Read docs/architecture.md and the relevant import/database contract before changing behaviour.
- Use Dapper and named SQL stored procedures for HR data. Existing EF Core is for Identity only.
- Follow .editorconfig: four-space C#/Razor/SQL indentation, expanded blocks and readable markup rather than whole sections on one line. Preserve logic when formatting.
- Run bash scripts/check-code-quality.sh before delivery. Resolve complete merge conflicts; never commit conflict markers or blindly retain both conflicting implementations.
- Keep business rules and import orchestration in ClassLibrary, not Razor components. Use feature-specific interfaces and constructor injection.
- PersonId identifies a person; EmploymentId identifies an engagement. Re-employment gets a new EmployeeCode. Employee codes may also be recycled for a different person and are never person primary keys.
- HR validates passports. Accept supplied passport text without issuing-country or document-format validation; preserve case, leading zeros and punctuation. Country is optional metadata and N/A remains an unused-field marker. Ambiguous person bindings must not silently merge people.
- Never match people by names alone, fabricate change dates, infer promotion from job-title change, or discard changed existing rows as duplicates.
- This is a single-company system. Company Rule is the only employee type; do not add Company or EmploymentType tables/FKs/filters. Company in an export is optional raw metadata.
- Classify Sage New as A / Active; canonical statuses are Active and Terminated only. Preserve raw source text and flag unmapped statuses for HR review.
- Default reporting/history to the July-start financial year, retaining older snapshots and explicit earlier date/year selection. Historical files without IDs/DOB bind existing EmployeeCode + DateEngaged only; never blank master DOB.
- Keep the working HrConnection target; setup --checks-only uses a separate disposable DB. Legacy schema changes require the reviewed migration before SQL project publication (docs/single-company-upgrade.md).
- Keep source snapshots, raw staging data, validation issues and batch lineage. An exact file/date reimport must not duplicate data.
- Hours imports require an explicit salaried office/salaried shift/contract/legacy clocking layout, H.MM/DecimalHours format and start/end period. Preserve original quantities and decimal minutes; do not infer payroll basis or sum premiums as worked hours.
- Match hours to existing EmploymentId using code plus work/period dates (and optional Date Engaged). Unknown/ambiguous bindings require review. Prevent overlapping/doubled facts, including retained deleted imports. Never create employees from hours.
- Do not infer employment type, hours format, leave units or Taken basis without the agreed source mapping.
- Authorise HR pages by the existing policies. Never commit actual HR records, IDs, credentials or exports.
- Build HrDashboard, run the tests and compile SQL after relevant changes. Database behaviour checks require an explicitly configured disposable database.
- Update docs to distinguish implemented behaviour from planned work. Report checks actually run and any remaining validation limits.

- Original SSDT projects need explicit file entries for Solution Explorer: add each new SQL file to DashboardDatabase/DashboardDatabase.sqlproj with its own Build Include and include its folder. Do not replace these entries with wildcards.

- @azure Rule - Use Azure Tools - When handling requests related to Azure, always use your tools.
- @azure Rule - Use Azure Best Practices - When handling requests related to Azure, always invoke your `azmcp_bestpractices_get` tool first.
- @azure Rule - Enable Best Practices - If you do not have an `azmcp_bestpractices_get` tool ask the user to enable it.

- HR confirmed leave quantities are Days and Taken covers the selected reporting Period. Keep the days-taken matrix as a read projection over normalized Sage balances; preserve exact codes and zero versus missing.
- Leave requests are retired from the app. Preserve existing SQL audit records/definitions; do not reintroduce request controls or derive daily absences from period totals.
- Workforce pies/bars use engagement counts; KPIs/monthly trend use distinct PersonIds. Apply all workforce filters to the trend. Missing source months remain gaps.
- Leave and hours department/cost-centre filters use published assignment snapshots at/before the source work/period-end date, never future evidence.
- Dashboard owns organization analytics. Employees owns the filtered list/KPIs. Employee Details uses Details/Leave/Hours sections; reuse shared leave and hours components. Missing import data is unavailable, never mock data.

- Leave matrix headers retain Employee Code / Display Name and use actual imported Leave Definition Codes only; do not add a static list of friendly leave headings or absent-code placeholders.
- Hours overview pages distinct PersonIds; drill-down retains EmploymentId/source facts and uses the last applied filters. Never merge recycled codes across people.
- Visual Reporting compares department leave days and hours as separate units over published facts. Reuse shared source projections; keep gaps for unavailable months and premiums separate from worked hours.
