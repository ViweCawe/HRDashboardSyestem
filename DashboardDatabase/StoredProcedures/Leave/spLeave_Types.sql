CREATE PROCEDURE [hr].[spLeave_Types]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT LeaveTypeId, Code, Name, UnitCode FROM hr.LeaveType ORDER BY Code;
END;
