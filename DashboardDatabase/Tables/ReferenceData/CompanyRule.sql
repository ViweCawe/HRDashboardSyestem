CREATE TABLE [hr].[CompanyRule]
(
    [CompanyRuleId] int IDENTITY(1,1) NOT NULL,
    [Code] nvarchar(30) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_CompanyRule] PRIMARY KEY ([CompanyRuleId]),
    CONSTRAINT [UQ_CompanyRule_0] UNIQUE ([Code])
);
