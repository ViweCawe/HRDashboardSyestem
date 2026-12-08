-- Read-only. Run in the database configured as HrConnection for the IIS site,
-- using a deployment/diagnostic account with metadata visibility. No HR data
-- or connection credentials are read. A missing item may also be hidden by
-- permissions; use the deployment account to distinguish those cases.
SELECT CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')) ServerName,
    DB_NAME() DatabaseName, CONVERT(nvarchar(128), SERVERPROPERTY('ProductVersion')) SqlVersion;

SELECT expected.ObjectName, expected.ObjectType,
    CASE WHEN OBJECT_ID(expected.ObjectName, expected.ObjectType) IS NOT NULL THEN 'Present' ELSE 'Missing or not visible' END Result
FROM (VALUES
    ('hr.spEmployeeImport_List','P'), ('hr.spEmployeeImport_Stage','P'),
    ('hr.spEmployeeImport_Get','P'), ('hr.spEmployeeImport_Rows','P'),
    ('hr.spEmployeeImport_Issues','P'), ('hr.spEmployeeImport_Publish','P'),
    ('hr.spEmployeeImport_Dashboard','P'), ('hr.spEmployeeImport_SetDeleted','P'),
    ('hr.spEmployee_Workforce','P'), ('hr.spEmployee_WorkforceTrend','P'),
    ('hr.EmployeeWorkforceAt','IF'), ('hr.EmployeeAssignmentAt','IF'),
    ('hr.HoursReportFacts','IF'), ('hr.LeaveReportFacts','IF')) expected(ObjectName, ObjectType);

SELECT expected.ParameterName,
    CASE WHEN EXISTS (SELECT 1 FROM sys.parameters p
        WHERE p.object_id = OBJECT_ID('hr.spEmployeeImport_List', 'P') AND p.name = expected.ParameterName AND TYPE_NAME(p.user_type_id) = 'bit')
        THEN 'Present' ELSE 'Missing or not visible' END Result
FROM (VALUES ('@IncludeDeleted')) expected(ParameterName);

SELECT expected.ColumnName,
    CASE WHEN COL_LENGTH('hr.ImportBatch', expected.ColumnName) IS NOT NULL THEN 'Present' ELSE 'Missing or not visible' END Result
FROM (VALUES ('StatusBeforeDeletion'), ('DeletedOn'), ('DeletedBy')) expected(ColumnName);

-- Single-company release contract: absence here is expected.
SELECT expected.ObjectName,
    CASE WHEN OBJECT_ID(expected.ObjectName, 'U') IS NULL THEN 'Absent (expected)' ELSE 'Legacy table: migration required' END Result
FROM (VALUES ('hr.Company'), ('hr.EmploymentType')) expected(ObjectName);
SELECT expected.TableName, expected.ColumnName,
    CASE WHEN COL_LENGTH(expected.TableName, expected.ColumnName) IS NULL THEN 'Absent (expected)' ELSE 'Legacy column: migration required' END Result
FROM (VALUES ('hr.Employment','CompanyId'), ('hr.EmployeeSnapshot','EmploymentTypeId')) expected(TableName, ColumnName);
SELECT 'hr.CK_EmployeeStatus_Canonical' ObjectName,
    CASE WHEN OBJECT_ID('hr.CK_EmployeeStatus_Canonical','C') IS NOT NULL THEN 'Present' ELSE 'Missing or not visible' END Result;
SELECT expected.ProcedureName, '@HistoryFromDate' ParameterName,
    CASE WHEN EXISTS (SELECT 1 FROM sys.parameters p WHERE p.object_id=OBJECT_ID(expected.ProcedureName,'P')
        AND p.name='@HistoryFromDate' AND TYPE_NAME(p.user_type_id)='date') THEN 'Present' ELSE 'Missing or not visible' END Result
FROM (VALUES ('hr.spEmployee_Overview'), ('hr.spEmployee_MonthlyCounts')) expected(ProcedureName);

-- Hours import/read contract; metadata only.
SELECT expected.ObjectName,
    CASE WHEN OBJECT_ID(expected.ObjectName, 'P') IS NOT NULL THEN 'Present' ELSE 'Missing or not visible' END Result
FROM (VALUES
    ('hr.spHoursImport_Stage'), ('hr.spHoursImport_ValidateLinks'), ('hr.spHoursImport_Revalidate'),
    ('hr.spHoursImport_Publish'), ('hr.spHoursImport_Get'), ('hr.spHoursImport_List'),
    ('hr.spHoursImport_Rows'), ('hr.spHoursImport_Issues'), ('hr.spHoursImport_SetDeleted'),
    ('hr.spHours_ForEmployment'), ('hr.spHours_Overview'), ('hr.spHours_ForPerson')) expected(ObjectName);
SELECT expected.TableName, expected.ColumnName,
    CASE WHEN COL_LENGTH(expected.TableName, expected.ColumnName) IS NOT NULL THEN 'Present' ELSE 'Missing or not visible' END Result
FROM (VALUES ('hr.ImportBatch','HoursLayout'), ('hr.ImportBatch','HoursFormat'),
    ('hr.HoursEntry','SourceQuantity'), ('hr.HoursEntry','SourceStagingRowId')) expected(TableName, ColumnName);
SELECT 'hr.HoursEntry.MinutesQuantity decimal(18,4)' ExpectedType,
    CASE WHEN EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID('hr.HoursEntry') AND name='MinutesQuantity'
        AND TYPE_NAME(user_type_id)='decimal' AND precision=18 AND scale=4) THEN 'Present' ELSE 'Missing or older type' END Result;

-- Leave/reporting release contract; metadata only, no employee data.
SELECT expected.ObjectName,
    CASE WHEN OBJECT_ID(expected.ObjectName, 'P') IS NOT NULL THEN 'Present' ELSE 'Missing or not visible' END Result
FROM (VALUES
    ('hr.spLeaveImport_Stage'), ('hr.spLeaveImport_ValidateLinks'), ('hr.spLeaveImport_Revalidate'),
    ('hr.spLeaveImport_Publish'), ('hr.spLeaveImport_Get'), ('hr.spLeaveImport_List'),
    ('hr.spLeaveImport_Rows'), ('hr.spLeaveImport_Issues'), ('hr.spLeaveImport_SetDeleted'),
    ('hr.spLeave_Overview'), ('hr.spLeave_Balances'), ('hr.spLeave_Types'),
    ('hr.spDashboard_Overview'), ('hr.spVisualReporting_Overview')) expected(ObjectName);
SELECT expected.TableName, expected.ColumnName,
    CASE WHEN COL_LENGTH(expected.TableName, expected.ColumnName) IS NOT NULL THEN 'Present' ELSE 'Missing or not visible' END Result
FROM (VALUES ('hr.ImportBatch','LeaveUnit'), ('hr.ImportBatch','LeaveTakenBasis')) expected(TableName, ColumnName);

-- Retired request tables/procedures remain in the SQL project for existing audit
-- records. They are not required by any active application UI/repository call.
