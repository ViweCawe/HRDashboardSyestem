CREATE TABLE [hr].[JobTitle]
(
    [JobTitleId] int IDENTITY(1,1) NOT NULL,
    [Code] nvarchar(30) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_JobTitle] PRIMARY KEY ([JobTitleId]),
    CONSTRAINT [UQ_JobTitle_0] UNIQUE ([Code])
);
