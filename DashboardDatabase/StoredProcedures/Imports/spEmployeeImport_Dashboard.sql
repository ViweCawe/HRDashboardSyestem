CREATE PROCEDURE [hr].[spEmployeeImport_Dashboard]
AS
BEGIN   
    SET NOCOUNT ON;
<<<<<<< HEAD
    SELECT (SELECT COUNT_BIG(*) FROM hr.Employment) 
    EmployeeRecords,
        COUNT_BIG(CASE WHEN b.Status = 'Published' THEN 1 END) 
        PublishedImports,
        COUNT_BIG(CASE WHEN b.Status = 'Review' THEN 1 END) 
        NeedsReview,
        COUNT_BIG(CASE WHEN b.Status = 'Staged' THEN 1 END) 
        ReadyToPublish,
        MAX(CASE WHEN b.Status = 'Published' THEN b.SourceAsOfDate END) 
        LatestSnapshotDate
=======
    SELECT (SELECT COUNT_BIG(*) FROM hr.Employment e WHERE EXISTS (SELECT 1 FROM hr.EmployeeSnapshot s JOIN hr.ImportBatch source ON source.ImportBatchId = s.SourceBatchId AND source.Status = 'Published' WHERE s.EmploymentId = e.EmploymentId)) EmployeeRecords,
        COUNT_BIG(CASE WHEN b.Status = 'Published' THEN 1 END) PublishedImports,
        COUNT_BIG(CASE WHEN b.Status = 'Review' THEN 1 END) NeedsReview,
        COUNT_BIG(CASE WHEN b.Status = 'Staged' THEN 1 END) ReadyToPublish,
        MAX(CASE WHEN b.Status = 'Published' THEN b.SourceAsOfDate END) LatestSnapshotDate
>>>>>>> 6718cbe25f77c0ed9b95a006557e7ade5c2c2ffb
    FROM hr.ImportBatch b WHERE b.SourceType = 'Employees';
END;
