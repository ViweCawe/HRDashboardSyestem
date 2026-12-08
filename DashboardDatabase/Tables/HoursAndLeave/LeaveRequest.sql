CREATE TABLE [hr].[LeaveRequest]
(
    [LeaveRequestId] bigint IDENTITY(1,1) NOT NULL,
    [EmploymentId] bigint NOT NULL,
    [SubmissionId] uniqueidentifier NOT NULL,
    [LeaveTypeId] int NOT NULL,
    [Status] nvarchar(20) NOT NULL,
    [Notes] nvarchar(1000) NULL,
    [CreatedOn] datetime2 NOT NULL,
    [CreatedBy] nvarchar(200) NOT NULL,
    [UpdatedOn] datetime2 NOT NULL,
    [Version] rowversion NOT NULL,
    CONSTRAINT [UQ_LeaveRequest_Submission] UNIQUE ([SubmissionId]),
    CONSTRAINT [PK_LeaveRequest] PRIMARY KEY ([LeaveRequestId]),
    CONSTRAINT [FK_LeaveRequest_Employment] FOREIGN KEY ([EmploymentId]) REFERENCES [hr].[Employment] ([EmploymentId]),
    CONSTRAINT [FK_LeaveRequest_Type] FOREIGN KEY ([LeaveTypeId]) REFERENCES [hr].[LeaveType] ([LeaveTypeId]),
    CONSTRAINT [CK_LeaveRequest_Status] CHECK ([Status] IN ('Pending','Approved','Rejected','Cancelled'))
);
GO
CREATE INDEX [IX_LeaveRequest_Employment] ON [hr].[LeaveRequest] ([EmploymentId], [Status]);
