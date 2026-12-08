CREATE TABLE [hr].[LeaveRequestDay]
(
    [LeaveRequestId] bigint NOT NULL,
    [LeaveDate] date NOT NULL,
    [Days] decimal(9,4) NOT NULL,
    CONSTRAINT [PK_LeaveRequestDay] PRIMARY KEY ([LeaveRequestId], [LeaveDate]),
    CONSTRAINT [FK_LeaveRequestDay_Request] FOREIGN KEY ([LeaveRequestId]) REFERENCES [hr].[LeaveRequest] ([LeaveRequestId]),
    CONSTRAINT [CK_LeaveRequestDay_Days] CHECK ([Days] > 0 AND [Days] <= 1)
);
GO
CREATE INDEX [IX_LeaveRequestDay_Date] ON [hr].[LeaveRequestDay] ([LeaveDate]) INCLUDE ([Days]);
