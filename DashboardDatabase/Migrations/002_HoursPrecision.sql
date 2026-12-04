-- Run in the selected HR database with the app stopped and a restorable backup.
-- Then generate/publish the matching DACPAC. No rows, keys or other columns change.
SET NOCOUNT ON;
SET XACT_ABORT ON;
IF OBJECT_ID('hr.HoursEntry', 'U') IS NULL RETURN;

DECLARE @Type sysname, @Precision tinyint, @Scale tinyint, @Nullable bit;
SELECT @Type = TYPE_NAME(user_type_id), @Precision = precision, @Scale = scale, @Nullable = is_nullable
FROM sys.columns WHERE object_id = OBJECT_ID('hr.HoursEntry') AND name = 'MinutesQuantity';
IF @Type = 'decimal' AND @Precision = 18 AND @Scale = 4 AND @Nullable = 0 RETURN;
IF @Type IS NULL OR @Type <> 'int' OR @Nullable <> 0
    THROW 50001, 'Unexpected legacy hours quantity type. Review it before applying the precision migration.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    -- Every nonnegative int fits decimal(18,4). Do not bypass an existing invalid
    -- negative legacy quantity or replace an unknown custom constraint definition.
    IF EXISTS (SELECT 1 FROM hr.HoursEntry WITH (UPDLOCK, HOLDLOCK) WHERE MinutesQuantity < 0)
        THROW 50001, 'Negative legacy hours need review before the precision upgrade.', 1;
    DECLARE @CheckDefinition nvarchar(max) =
    (
        SELECT definition FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID('hr.HoursEntry') AND name = 'CK_HoursEntry_0'
    );
    IF @CheckDefinition IS NOT NULL
        ALTER TABLE hr.HoursEntry DROP CONSTRAINT CK_HoursEntry_0;
    ALTER TABLE hr.HoursEntry ALTER COLUMN MinutesQuantity decimal(18,4) NOT NULL;
    IF @CheckDefinition IS NOT NULL
    BEGIN
        DECLARE @Sql nvarchar(max) = N'ALTER TABLE hr.HoursEntry WITH CHECK ADD CONSTRAINT CK_HoursEntry_0 CHECK ' + @CheckDefinition;
        EXEC sys.sp_executesql @Sql;
    END;
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    THROW;
END CATCH;
