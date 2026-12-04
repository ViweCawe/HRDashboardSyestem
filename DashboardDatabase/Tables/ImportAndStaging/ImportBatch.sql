CREATE TABLE [hr].[ImportBatch]
(
    [ImportBatchId] bigint IDENTITY(1,1) NOT NULL,
    [SourceSystem] nvarchar(50) NOT NULL,
    [SourceType] nvarchar(30) NOT NULL,
    [FileName] nvarchar(260) NOT NULL,
    [FileHash] char(64) NOT NULL,
    [SourceAsOfDate] date NOT NULL,
    [ReportingPeriodId] int NULL,
    [ImportedOn] datetime2 NOT NULL,
    [ImportedBy] nvarchar(200) NOT NULL,
    [Status] nvarchar(30) NOT NULL,
    [RowCount] int NOT NULL,
    [IsHistorical] bit NOT NULL CONSTRAINT [DF_ImportBatch_IsHistorical] DEFAULT (0),
    [StatusBeforeDeletion] nvarchar(30) NULL,
    [DeletedOn] datetime2 NULL,
    [DeletedBy] nvarchar(200) NULL,
    [HoursLayout] nvarchar(20) NULL,
    [HoursFormat] nvarchar(20) NULL,
    CONSTRAINT [PK_ImportBatch] PRIMARY KEY ([ImportBatchId]),
    CONSTRAINT [UQ_ImportBatch_0] UNIQUE ([SourceType], [SourceAsOfDate], [FileHash]),
    CONSTRAINT [CK_ImportBatch_1] CHECK ([Status] IN ('Staged','Review','Published','Deleted')),
    CONSTRAINT [CK_ImportBatch_Deletion] CHECK ([Status] <> 'Deleted' OR
        ([StatusBeforeDeletion] IS NOT NULL AND [StatusBeforeDeletion] IN ('Staged','Review','Published') AND [DeletedOn] IS NOT NULL AND [DeletedBy] IS NOT NULL)),
    CONSTRAINT [CK_ImportBatch_HoursLayout] CHECK ([HoursLayout] IS NULL OR [HoursLayout] IN ('Clocking','Salaried','SalariedShift','Contract')),
    CONSTRAINT [CK_ImportBatch_HoursFormat] CHECK ([HoursFormat] IS NULL OR [HoursFormat] IN ('HoursMinutes','DecimalHours')),
    CONSTRAINT [CK_ImportBatch_2] CHECK ([SourceType] IN ('Employees','Hours','LeaveBalances')),
    CONSTRAINT [FK_ImportBatch_3] FOREIGN KEY ([ReportingPeriodId]) REFERENCES [hr].[ReportingPeriod] ([ReportingPeriodId])
);
