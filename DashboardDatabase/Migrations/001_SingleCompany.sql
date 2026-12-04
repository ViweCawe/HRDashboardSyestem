-- Stop the app and back up the selected HR database first. Run this one-time
-- migration in that database, then publish the new SQL project before restarting.
-- Identity, raw source rows, person/engagement keys and snapshot dates are retained.
IF OBJECT_ID('hr.Employment','U') IS NULL RETURN;
IF COL_LENGTH('hr.Employment','CompanyId') IS NULL
    AND COL_LENGTH('hr.EmployeeSnapshot','EmploymentTypeId') IS NULL
    AND OBJECT_ID('hr.Company','U') IS NULL AND OBJECT_ID('hr.EmploymentType','U') IS NULL RETURN;
IF COL_LENGTH('hr.Employment','CompanyId') IS NULL OR OBJECT_ID('hr.Company','U') IS NULL
    OR COL_LENGTH('hr.EmployeeSnapshot','EmploymentTypeId') IS NULL OR OBJECT_ID('hr.EmploymentType','U') IS NULL
    THROW 50001, 'A partially changed legacy schema needs review before this migration can run.', 1;
EXEC sys.sp_executesql N'SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRY
    BEGIN TRANSACTION;
    IF (SELECT COUNT(*) FROM hr.Company) > 1
        THROW 50001, ''Single-company migration found multiple companies. Review company ownership before simplifying; no changes were committed.'', 1;
    IF EXISTS (SELECT EmployeeCode, DateEngaged FROM hr.Employment GROUP BY EmployeeCode, DateEngaged HAVING COUNT(*) > 1)
        THROW 50001, ''Employee code/engagement keys overlap across companies. HR review is required.'', 1;
    IF EXISTS (SELECT 1 FROM hr.EmployeeStatus es JOIN hr.EmployeeSnapshot s ON s.EmployeeStatusId = es.EmployeeStatusId
        WHERE UPPER(es.Code) NOT IN (''A'',''N'',''T'') AND UPPER(es.Name) NOT IN (''ACTIVE'',''NEW'',''TERMINATED''))
        THROW 50001, ''Unmapped legacy status exists. HR must classify it before limiting statuses to Active/Terminated.'', 1;
    IF EXISTS (SELECT 1 FROM hr.EmploymentChange WHERE IsConfirmed = 1 AND ChangedField = ''EmploymentTypeId'')
        THROW 50001, ''A confirmed legacy employment-type event needs review before consolidating the type field.'', 1;

    DECLARE @CompanyId int = (SELECT MIN(CompanyId) FROM hr.Company);
    DECLARE @Metadata nvarchar(2000) = (SELECT CompanyId, Code, Name FROM hr.Company FOR JSON PATH);
    IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE class = 0 AND name = N''HR.LegacyCompany'')
        EXEC sys.sp_addextendedproperty @name=N''HR.LegacyCompany'', @value=@Metadata;

    -- Company Rule is authoritative. Copy only legacy type assignments that
    -- have no company rule; never override a source company-rule assignment.
    IF EXISTS (SELECT 1 FROM hr.EmployeeSnapshot s JOIN hr.EmploymentType et ON et.EmploymentTypeId=s.EmploymentTypeId
        JOIN hr.CompanyRule cr ON cr.Code=et.Code
        WHERE s.CompanyRuleId IS NULL AND cr.Name <> et.Name)
        THROW 50001, ''Legacy type code conflicts with a company rule. HR must confirm the mapping.'', 1;
    INSERT hr.CompanyRule (CompanyId, Code, Name)
        SELECT @CompanyId, et.Code, et.Name FROM hr.EmploymentType et
        WHERE EXISTS (SELECT 1 FROM hr.EmployeeSnapshot s WHERE s.EmploymentTypeId=et.EmploymentTypeId AND s.CompanyRuleId IS NULL)
            AND NOT EXISTS (SELECT 1 FROM hr.CompanyRule cr WHERE cr.Code=et.Code);
    UPDATE s SET CompanyRuleId=cr.CompanyRuleId
        FROM hr.EmployeeSnapshot s JOIN hr.EmploymentType et ON et.EmploymentTypeId=s.EmploymentTypeId
        JOIN hr.CompanyRule cr ON cr.Code=et.Code WHERE s.CompanyRuleId IS NULL;
    DELETE FROM hr.EmploymentChange WHERE ChangedField=''EmploymentTypeId'' AND IsConfirmed=0;
    -- Recalculate the consolidated type comparisons after the new procedures deploy.
    DELETE FROM hr.EmploymentChange WHERE ChangedField=''CompanyRuleId'' AND IsConfirmed=0;

    IF NOT EXISTS (SELECT 1 FROM hr.EmployeeStatus WHERE Code=''A'') INSERT hr.EmployeeStatus (Code,Name) VALUES (''A'',''Active'');
    IF NOT EXISTS (SELECT 1 FROM hr.EmployeeStatus WHERE Code=''T'') INSERT hr.EmployeeStatus (Code,Name) VALUES (''T'',''Terminated'');
    DECLARE @ActiveId int = (SELECT EmployeeStatusId FROM hr.EmployeeStatus WHERE Code=''A'');
    DECLARE @TerminatedId int = (SELECT EmployeeStatusId FROM hr.EmployeeStatus WHERE Code=''T'');
    DECLARE @StatusMap TABLE (OldId int PRIMARY KEY, NewId int);
    INSERT @StatusMap SELECT EmployeeStatusId,
        CASE WHEN UPPER(Code) IN (''A'',''N'') OR UPPER(Name) IN (''ACTIVE'',''NEW'') THEN @ActiveId ELSE @TerminatedId END
        FROM hr.EmployeeStatus WHERE UPPER(Code) IN (''A'',''N'',''T'') OR UPPER(Name) IN (''ACTIVE'',''NEW'',''TERMINATED'');
    IF EXISTS (SELECT 1 FROM hr.EmploymentChange c JOIN @StatusMap m ON TRY_CONVERT(int,c.OldValue)=m.OldId OR TRY_CONVERT(int,c.NewValue)=m.OldId
        WHERE c.ChangedField=''EmployeeStatusId'' AND c.IsConfirmed=1 AND m.OldId<>m.NewId)
        THROW 50001, ''A confirmed legacy status event needs HR review before New is classified as Active.'', 1;
    -- A newly Active contract end must remain planned, never release a recycled
    -- code through an old actual-termination value. Stop on conflicting evidence.
    DECLARE @ActiveEnds TABLE (SnapshotId bigint PRIMARY KEY, EmploymentId bigint, EndDate date);
    INSERT @ActiveEnds SELECT s.SnapshotId,s.EmploymentId,s.TerminationDate
        FROM hr.EmployeeSnapshot s JOIN @StatusMap m ON m.OldId=s.EmployeeStatusId
        WHERE m.NewId=@ActiveId AND s.TerminationDate IS NOT NULL;
    IF EXISTS (SELECT 1 FROM @ActiveEnds a JOIN hr.EmployeeSnapshot s ON s.SnapshotId=a.SnapshotId
        WHERE s.PlannedEndDate IS NOT NULL AND s.PlannedEndDate<>a.EndDate)
        THROW 50001, ''An Active/New snapshot has conflicting planned and actual end dates. HR review is required.'', 1;
    IF EXISTS (SELECT 1 FROM hr.EmploymentChange c WHERE c.IsConfirmed=1 AND c.ChangedField IN (''TerminationDate'',''PlannedEndDate'')
        AND EXISTS (SELECT 1 FROM @ActiveEnds a WHERE a.SnapshotId IN (c.PreviousSnapshotId,c.NewSnapshotId)))
        THROW 50001, ''A confirmed end-date event needs review before classifying its source employee as Active.'', 1;
    DECLARE @CurrentActiveEnds TABLE (EmploymentId bigint PRIMARY KEY, EndDate date);
    INSERT @CurrentActiveEnds SELECT a.EmploymentId,a.EndDate FROM @ActiveEnds a
        JOIN hr.EmployeeSnapshot s ON s.SnapshotId=a.SnapshotId JOIN hr.ImportBatch b ON b.ImportBatchId=s.SourceBatchId
        WHERE b.Status=''Published'' AND NOT EXISTS (SELECT 1 FROM hr.EmployeeSnapshot newer
            JOIN hr.ImportBatch nb ON nb.ImportBatchId=newer.SourceBatchId AND nb.Status=''Published''
            WHERE newer.EmploymentId=a.EmploymentId AND newer.SnapshotDate>s.SnapshotDate);
    IF EXISTS (SELECT 1 FROM @CurrentActiveEnds a JOIN hr.Employment e ON e.EmploymentId=a.EmploymentId
        WHERE (e.TerminationDate IS NOT NULL AND e.TerminationDate<>a.EndDate)
            OR (e.PlannedEndDate IS NOT NULL AND e.PlannedEndDate<>a.EndDate)
            OR EXISTS (SELECT 1 FROM hr.Employment other WHERE other.EmployeeCode=e.EmployeeCode AND other.EmploymentId<>e.EmploymentId
                AND (other.TerminationDate IS NULL OR other.TerminationDate>=e.DateEngaged)))
        THROW 50001, ''An Active/New end-date conversion conflicts with current employment or a recycled code. HR review is required.'', 1;
    UPDATE s SET PlannedEndDate=COALESCE(s.PlannedEndDate,a.EndDate),TerminationDate=NULL
        FROM hr.EmployeeSnapshot s JOIN @ActiveEnds a ON a.SnapshotId=s.SnapshotId;
    UPDATE e SET PlannedEndDate=a.EndDate,TerminationDate=NULL
        FROM hr.Employment e JOIN @CurrentActiveEnds a ON a.EmploymentId=e.EmploymentId;
    DELETE c FROM hr.EmploymentChange c WHERE c.IsConfirmed=0 AND c.ChangedField IN (''TerminationDate'',''PlannedEndDate'')
        AND EXISTS (SELECT 1 FROM @ActiveEnds a WHERE a.SnapshotId IN (c.PreviousSnapshotId,c.NewSnapshotId));
    UPDATE s SET EmployeeStatusId=m.NewId FROM hr.EmployeeSnapshot s JOIN @StatusMap m ON m.OldId=s.EmployeeStatusId;
    DELETE FROM hr.EmploymentChange WHERE ChangedField=''EmployeeStatusId'' AND IsConfirmed=0;
    DELETE es FROM hr.EmployeeStatus es WHERE es.Code NOT IN (''A'',''T'');
    UPDATE hr.EmployeeStatus SET Name=CASE Code WHEN ''A'' THEN ''Active'' ELSE ''Terminated'' END;

    -- Remove only this project''s company/type foreign keys and dependent unique
    -- constraints. Unknown external dependencies stop the transaction, not cascade.
    DECLARE @Table sysname, @Constraint sysname, @Sql nvarchar(max);
    DECLARE owned_keys CURSOR LOCAL FAST_FORWARD FOR
        SELECT OBJECT_NAME(f.parent_object_id), f.name FROM sys.foreign_keys f
        WHERE f.referenced_object_id IN (OBJECT_ID(''hr.Company''),OBJECT_ID(''hr.EmploymentType''))
            AND OBJECT_SCHEMA_NAME(f.parent_object_id)=''hr''
            AND OBJECT_NAME(f.parent_object_id) IN (''Employment'',''EmployeeSnapshot'',''CompanyRule'',''Department'',''CostCentre'',''JobTitle'',''Position'',''RemunerationDefinition'');
    OPEN owned_keys;
    FETCH NEXT FROM owned_keys INTO @Table,@Constraint;
    WHILE @@FETCH_STATUS=0
    BEGIN
        SET @Sql=N''ALTER TABLE hr.''+QUOTENAME(@Table)+N'' DROP CONSTRAINT ''+QUOTENAME(@Constraint);
        EXEC sys.sp_executesql @Sql;
        FETCH NEXT FROM owned_keys INTO @Table,@Constraint;
    END;
    CLOSE owned_keys; DEALLOCATE owned_keys;
    DECLARE owned_uniques CURSOR LOCAL FAST_FORWARD FOR
        SELECT OBJECT_NAME(i.object_id),i.name FROM sys.indexes i
        WHERE i.is_unique_constraint=1 AND OBJECT_SCHEMA_NAME(i.object_id)=''hr''
            AND OBJECT_NAME(i.object_id) IN (''Employment'',''CompanyRule'',''Department'',''CostCentre'',''JobTitle'',''Position'',''RemunerationDefinition'')
            AND EXISTS (SELECT 1 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
                WHERE ic.object_id=i.object_id AND ic.index_id=i.index_id AND c.name=''CompanyId'');
    OPEN owned_uniques; FETCH NEXT FROM owned_uniques INTO @Table,@Constraint;
    WHILE @@FETCH_STATUS=0
    BEGIN
        SET @Sql=N''ALTER TABLE hr.''+QUOTENAME(@Table)+N'' DROP CONSTRAINT ''+QUOTENAME(@Constraint);
        EXEC sys.sp_executesql @Sql;
        FETCH NEXT FROM owned_uniques INTO @Table,@Constraint;
    END;
    CLOSE owned_uniques; DEALLOCATE owned_uniques;

    ALTER TABLE hr.EmployeeSnapshot DROP COLUMN EmploymentTypeId;
    ALTER TABLE hr.Employment DROP COLUMN CompanyId;
    ALTER TABLE hr.CompanyRule DROP COLUMN CompanyId;
    ALTER TABLE hr.Department DROP COLUMN CompanyId;
    ALTER TABLE hr.CostCentre DROP COLUMN CompanyId;
    ALTER TABLE hr.JobTitle DROP COLUMN CompanyId;
    ALTER TABLE hr.Position DROP COLUMN CompanyId;
    ALTER TABLE hr.RemunerationDefinition DROP COLUMN CompanyId;
    DROP TABLE hr.EmploymentType;
    DROP TABLE hr.Company;
    ALTER TABLE hr.Employment ADD CONSTRAINT UQ_Employment_0 UNIQUE (EmployeeCode,DateEngaged);
    ALTER TABLE hr.CompanyRule ADD CONSTRAINT UQ_CompanyRule_0 UNIQUE (Code);
    ALTER TABLE hr.Department ADD CONSTRAINT UQ_Department_0 UNIQUE (Code);
    ALTER TABLE hr.CostCentre ADD CONSTRAINT UQ_CostCentre_0 UNIQUE (Code);
    ALTER TABLE hr.JobTitle ADD CONSTRAINT UQ_JobTitle_0 UNIQUE (Code);
    ALTER TABLE hr.Position ADD CONSTRAINT UQ_Position_0 UNIQUE (Code);
    ALTER TABLE hr.RemunerationDefinition ADD CONSTRAINT UQ_RemunerationDefinition_0 UNIQUE (Code);
    COMMIT;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT>0 ROLLBACK;
    THROW;
END CATCH;';
