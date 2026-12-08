# Employee CSV contract

Initial import support is **CSV only**, UTF-8, comma or semicolon delimiter, at most 5 MB and 20,000 employee rows. Select the delimiter and source as-of date explicitly. The date is the source's reporting date, not a date inferred from the upload time or filename. CSV can be exported from the HR workbook without manually splitting it into database tables.

The following required fields describe normal imports; the historical-mode exception is documented below. The first row must contain column headings. Quoted delimiters and additional source columns are supported. Extra columns are retained in raw JSON but do not automatically become domain fields. A supplied value exceeding its schema limit is flagged rather than truncated.

| Column | Handling |
| --- | --- |
| Employee Code, First Name, Last Name, Date Engaged, Employee Status | Required headings and required values. |
| Company | Optional; retained as raw source metadata only. |
| ID Number | Person match identifier. Required unless an HR-validated passport number is supplied or the approved ESS approver exception applies. N/A means this field is unused. |
| Passport No, Passport Country Code | Passport numbers are accepted as supplied by HR without document-format or country validation. Country is optional metadata. N/A in an unused passport/country field is normalized to null. |
| Display Name, Date of Birth, Entity Code | Optional; missing DOB/type/entity values are not invented. |
| Job Title, Primary Position | Parsed as source code and label. |
| COST_CENTRE - Cost Centre, DEPARTMENT - Department | Parsed as source code and label. |
| Company Rule, Remuneration Definition Header | Company Rule is the employee type; remuneration is the separate work/pay-schedule dimension. |
| Employment Type | Legacy alias for Company Rule if that column is absent/blank; no separate field or table is created. Company Rule takes precedence. |
| Termination Date, Termination Reason | For an active employee, the source end date is stored as PlannedEndDate. For a terminated employee, it remains TerminationDate. New is classified as Active; original Sage status text remains in raw JSON. |
| Reports To Employee | Preserve source code; resolve the manager engagement by code and date only if unambiguous. |
| Gender, Racial Group, Disability | Snapshot attributes, when supplied. |
| Transfer Date or Transfare Date | Optional effective date for a department/cost-centre transfer. |

Code/label cells use `CODE - Description`; a standalone code is accepted as both code and provisional label. Dates accept explicit day/month/year (`dd/MM/yyyy` or `d/M/yyyy`) or year-first `yyyy/MM/dd` and ISO `yyyy-MM-dd`. For example, `2026/07/01` means 1 July 2026. US month/day dates are not guessed. National IDs and employee codes are text, preserving leading zeroes.

The export can contain active and terminated engagements together. Hours categories use the separate Hours import workflow (hours-import.md). Leave uses its own Days/Period import workflow (leave-management.md); neither source belongs in the employee pipeline.

`examples/employees.csv` uses invented names and non-production test identity values. It demonstrates one person returning under a new employee code, and an old code subsequently allocated to someone else. Replace only with approved synthetic identifiers when testing more specific national-ID validation later.

Known placeholder national IDs (for example UNKNOWN or all-zero IDs) require review. N/A is treated as an unused field; another valid identity is still required. The first slice does not validate national-ID checksums or obtain DOB from an ID; HR owns passport validation; identity corrections still require an agreed review workflow. The review screen displays the first 200 issues while all issues remain stored and block publication.

Re-uploading the same file and as-of date returns the same batch. An unpublished
Review batch is revalidated when the parser produces changed results: the original
source rows and staging IDs are retained, earlier issues are kept with a resolution
timestamp, and the review page shows current issues only. Published and already
validated Staged batches are returned unchanged unless an explicit pre-publication
mode change is requested. Published snapshots are never replaced by revalidation;
same-date source corrections still require a separate reviewed workflow.

HR-confirmed end-date rules: a planned end does not automatically terminate an
employee, release a recycled code, infer employment type, or change payroll. An
active source record remains active even if its planned date has passed; follow-up
with HR/Sage is needed to establish the actual status. Planned and actual end dates
are stored separately on engagements and snapshots and shown in employee history.
Changes to either date remain detected changes, with the original source preserved.

Only literal N/A (case-insensitive, ignoring surrounding spaces) is treated as an
unused identity value. Outside the approved ESS approver exception, if both
identity fields are blank/N/A, publication remains blocked. Passport country is not required. Other placeholder
national IDs continue to require review. Original N/A text is retained in source JSON.

HR-approved identity exception: Company Rule `ESS_APPR - ESS Approvers` or
`4 - ESS_APPR - ESS Approvers` may omit ID/passport documents. Numeric rule 4
alone, other consultant labels and other rule codes do not grant this exception.
Actual supplied passports are accepted without an issuing country; invalid
placeholder national IDs still need review. Ordinary missing-document rules remain enforced
by both the reader and SQL publication.

An undocumented approver receives an internal PersonId. Later exports reuse only
the exact employee-code/engagement-date binding, preserving that PersonId.
Names and an unverified Entity Code are not used to merge people across engagements.
A new engagement or recycled code receives a separate PersonId unless a real
identity establishes a match. Automatically linking document-free reappointments
requires a separately verified stable Sage identifier or an HR identity review.
A subsequently supplied identity can enrich the same ESS approver engagement,
while conflicting matches still require review. This exception does not infer
employment type or change the person/engagement primary keys.

Monthly permanent employees may leave the source termination date blank; both
normalized end dates are null. A nonblank malformed value is still a validation
issue, so unexpected source placeholders or formats need confirmation rather than
being silently discarded.

## Historical monthly employee snapshots

Publish the most complete identified employee baseline first. Then select Employee
list snapshot, choose the original export as-of date, and enable **Historical
snapshot — link existing employees only** for an older file. Historical CSVs need
Employee Code, Date Engaged and Employee Status; names, IDs, DOB,
department and other attributes may be absent. No source attributes are invented.
Historical matching uses the existing engagement binding; supplied passport numbers can be compared without requiring country.

SQL resolves only the exact existing code/engagement-date binding. Unknown
bindings or conflicting comparable IDs block the entire publication for review,
with a source row number. They are not dropped, matched by name, or turned into
unidentified new people. No historical import updates current Person values,
current engagement end dates, or existing lookup descriptions. Source missing
columns remain absent in raw JSON and null in that dated employment snapshot.

IsHistorical is stored on the batch. An unpublished batch may be revalidated with
explicitly changed mode, retaining its batch and source rows. A published exact
file/date reimport returns the original batch with no mode/fact changes. Historical
mode permits older dates but never replaces a snapshot on the same date. Normal
mode continues to reject older exports. Confirmed movement comparisons that would
need a new predecessor require HR review; they are never silently rewritten.

## HR-validated passport values

The HR team validates passport documents. This importer preserves the supplied
passport text, including case, leading zeros, punctuation and internal spaces.
It does not require a country column, invent a country or run passport-format
checks. Existing N/A-as-unused behaviour remains. Storage length limits still
prevent truncation; raw source values are retained.

Person resolution prefers a known national ID or the exact existing engagement
binding, then a unique exact passport-text match. Optional country text is metadata,
not a required identity key. Country metadata is stored without uppercasing or
two-letter validation. The previous country-required constraint and passport/country
unique index are removed; a nonunique passport-number index supports lookup.
A passport number that matches multiple people requires a known binding or HR
review, and conflicting supplied identifiers never silently merge people.

Deploy the matching SQL project to the actual HrConnection database to replace
the old SQL requirement. See [legacy upgrade](single-company-upgrade.md) for this
release; the default setup target is a different development database. The post-deployment script automatically resolves obsolete
MissingPassportCountry findings on unpublished employee Review batches, retaining
the original findings with resolution timestamps. It releases only affected rows
with a stored passport and no remaining row or batch errors. A batch becomes
Staged only when every row is valid and no current issues remain. Refresh its
review page after restarting the app; no source edit or re-upload is needed for
this retired rule. Other errors still require review. Published batches, snapshots,
source JSON and person records are unchanged. The script is safe to run again.

## Import removal from the UI

Open the batch as HRAdmin and select Delete import, then review the confirmation.
This is audited, reversible removal from reporting; source records and identities
remain retained. Enable Show deleted imports for restoration in the import centre
to find and restore a batch. A deleted file/date re-upload returns that same deleted
batch without revalidation or automatic publication. Same-date correction protection
remains. See [workforce-reporting.md](workforce-reporting.md) for reporting effects
and confirmed-movement safeguards.

## Canonical status and reporting dates

New, N - New and Active all publish as A / Active. Terminated publishes as T /
Terminated. Unknown statuses are flagged for HR mapping. A source end date on a
New or Active employee is a planned end, not an actual termination. No annual
manual status update is needed to remove New from reports.

The July-start financial year is a UI default only. Historical imports before July
remain allowed with the existing identity-binding safeguards. Missing DOB never
requires an invented age; existing person DOB is preserved by historical imports.
