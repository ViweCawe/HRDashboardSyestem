CREATE TABLE [hr].[Department]
(
    [DepartmentId] int IDENTITY(1,1) NOT NULL,
    [Code] nvarchar(30) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_Department] PRIMARY KEY ([DepartmentId]),
    CONSTRAINT [UQ_Department_0] UNIQUE ([Code])
);
