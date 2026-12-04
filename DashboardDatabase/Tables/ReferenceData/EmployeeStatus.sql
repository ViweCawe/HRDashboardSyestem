CREATE TABLE [hr].[EmployeeStatus]
(
    [EmployeeStatusId] int IDENTITY(1,1) NOT NULL,
    [Code] nvarchar(30) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_EmployeeStatus] PRIMARY KEY ([EmployeeStatusId]),
    CONSTRAINT [UQ_EmployeeStatus_0] UNIQUE ([Code]),
    CONSTRAINT [CK_EmployeeStatus_Canonical] CHECK ([Code] IN ('A','T') AND (([Code]='A' AND [Name]='Active') OR ([Code]='T' AND [Name]='Terminated')))
);
