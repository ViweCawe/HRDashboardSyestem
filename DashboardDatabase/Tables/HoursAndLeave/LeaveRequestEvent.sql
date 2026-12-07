CREATE TABLE [hr].[LeaveRequestEvent]
(
    [LeaveRequestEventId] bigint IDENTITY(1,1) NOT NULL,
    [LeaveRequestId] bigint NOT NULL,
    [Status] nvarchar(20) NOT NULL,
    [Actor] nvarchar(200) NOT NULL,
    [OccurredOn] datetime2 NOT NULL,
    [Note] nvarchar(1000) NULL,
    CONSTRAINT [CK_LeaveRequestEvent_Status] CHECK ([Status] IN ('Pending','Approved','Rejected','Cancelled')),
    CONSTRAINT [PK_LeaveRequestEvent] PRIMARY KEY ([LeaveRequestEventId]),
    CONSTRAINT [FK_LeaveRequestEvent_Request] FOREIGN KEY ([LeaveRequestId]) REFERENCES [hr].[LeaveRequest] ([LeaveRequestId])
);
