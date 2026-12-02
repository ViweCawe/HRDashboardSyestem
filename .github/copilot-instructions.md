# HR Dashboard repository instructions

- Preserve the existing three projects and feature folders. Read docs/architecture.md and the relevant import/database contract before changing behaviour.
- Use Dapper and named SQL stored procedures for HR data. Existing EF Core is for Identity only.
- Keep business rules and import orchestration in ClassLibrary, not Razor components. Use feature-specific interfaces and constructor injection.
- PersonId identifies a person; EmploymentId identifies an engagement. Re-employment gets a new EmployeeCode. Employee codes may also be recycled for a different person and are never person primary keys.
- HR validates passports. Accept supplied passport text without issuing-country or document-format validation; preserve case, leading zeros and punctuation. Country is optional metadata and N/A remains an unused-field marker. Ambiguous person bindings must not silently merge people.
- Never match people by names alone, fabricate change dates, infer promotion from job-title change, or discard changed existing rows as duplicates.
- Keep source snapshots, raw staging data, validation issues and batch lineage. An exact file/date reimport must not duplicate data.
- Do not infer employment type, hours format, leave units or Taken basis without the agreed source mapping.
- Authorise HR pages by the existing policies. Never commit actual HR records, IDs, credentials or exports.
- Build HrDashboard, run the tests and compile SQL after relevant changes. Database behaviour checks require an explicitly configured disposable database.
- Update docs to distinguish implemented behaviour from planned work. Report checks actually run and any remaining validation limits.

- Original SSDT projects need explicit file entries for Solution Explorer: add each new SQL file to DashboardDatabase/DashboardDatabase.sqlproj with its own Build Include and include its folder. Do not replace these entries with wildcards.

- @azure Rule - Use Azure Tools - When handling requests related to Azure, always use your tools.
- @azure Rule - Use Azure Best Practices - When handling requests related to Azure, always invoke your `azmcp_bestpractices_get` tool first.
- @azure Rule - Enable Best Practices - If you do not have an `azmcp_bestpractices_get` tool ask the user to enable it.
