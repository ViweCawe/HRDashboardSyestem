CREATE PROCEDURE [hr].[spEmployeeImport_List] @IncludeDeleted bit = 0
AS
BEGIN
    SET NOCOUNT ON;
<<<<<<< HEAD
    SELECT TOP (50) * 
    FROM hr.ImportBatch 
    WHERE SourceType = 'Employees' 
    ORDER BY ImportBatchId DESC;
=======
    SELECT TOP (50) * FROM hr.ImportBatch WHERE SourceType = 'Employees' AND (@IncludeDeleted = 1 OR Status <> 'Deleted') ORDER BY ImportBatchId DESC;
>>>>>>> 6718cbe25f77c0ed9b95a006557e7ade5c2c2ffb
END;
