CREATE PROCEDURE [hr].[spHoursImport_Rows]
    @ImportBatchId bigint, @Offset int = 0, @PageSize int = 50
AS
BEGIN
    SET NOCOUNT ON;
    IF @Offset < 0 OR @PageSize < 1 OR @PageSize > 100
        THROW 50001, 'Invalid paging parameters.', 1;
    SELECT r.SourceRowNumber, JSON_VALUE(r.NormalizedDataJson, '$.EmployeeCode') EmployeeCode,
        TRY_CONVERT(date, JSON_VALUE(r.NormalizedDataJson, '$.WorkDate')) WorkDate,
        r.ValidationStatus, r.ResolvedEmploymentId,
        COALESCE(p.DisplayName, CONCAT(p.FirstName, ' ', p.LastName)) DisplayName,
        (SELECT COUNT(*) FROM OPENJSON(r.NormalizedDataJson, '$.Values')) QuantityCount,
        JSON_QUERY(r.NormalizedDataJson, '$.Values') QuantitiesJson
    FROM hr.HoursImportRow r JOIN hr.ImportBatch b ON b.ImportBatchId = r.ImportBatchId AND b.SourceType = 'Hours'
    LEFT JOIN hr.Employment e ON e.EmploymentId = r.ResolvedEmploymentId
    LEFT JOIN hr.Person p ON p.PersonId = e.PersonId
    WHERE r.ImportBatchId = @ImportBatchId
    ORDER BY r.SourceRowNumber OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END;
