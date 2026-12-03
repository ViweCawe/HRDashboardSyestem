CREATE TABLE [hr].[CostCentre]
(
    [CostCentreId] int IDENTITY(1,1) NOT NULL,
    [Code] nvarchar(30) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_CostCentre] PRIMARY KEY ([CostCentreId]),
    CONSTRAINT [UQ_CostCentre_0] UNIQUE ([Code])
);
