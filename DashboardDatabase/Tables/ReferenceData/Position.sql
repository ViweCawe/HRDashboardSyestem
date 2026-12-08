CREATE TABLE [hr].[Position]
(
    [PositionId] int IDENTITY(1,1) NOT NULL,
    [Code] nvarchar(30) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_Position] PRIMARY KEY ([PositionId]),
    CONSTRAINT [UQ_Position_0] UNIQUE ([Code])
);
