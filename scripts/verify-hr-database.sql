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
    ('hr.spEmployee_Workforce','P'), ('hr.EmployeeWorkforceAt','IF')) expected(ObjectName, ObjectType);

SELECT expected.ParameterName,
    CASE WHEN EXISTS (SELECT 1 FROM sys.parameters p
        WHERE p.object_id = OBJECT_ID('hr.spEmployeeImport_List', 'P') AND p.name = expected.ParameterName AND TYPE_NAME(p.user_type_id) = 'bit')
        THEN 'Present' ELSE 'Missing or not visible' END Result
FROM (VALUES ('@IncludeDeleted')) expected(ParameterName);

SELECT expected.ColumnName,
    CASE WHEN COL_LENGTH('hr.ImportBatch', expected.ColumnName) IS NOT NULL THEN 'Present' ELSE 'Missing or not visible' END Result
FROM (VALUES ('StatusBeforeDeletion'), ('DeletedOn'), ('DeletedBy')) expected(ColumnName);
