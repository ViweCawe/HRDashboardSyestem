CREATE TABLE [hr].[RemunerationDefinition]
(
    [RemunerationDefinitionId] int IDENTITY(1,1) NOT NULL,
    [Code] nvarchar(50) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_RemunerationDefinition] PRIMARY KEY ([RemunerationDefinitionId]),
    CONSTRAINT [UQ_RemunerationDefinition_0] UNIQUE ([Code])
);
