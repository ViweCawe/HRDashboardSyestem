CREATE TABLE [hr].[Person]
(
    [PersonId] bigint IDENTITY(1,1) NOT NULL,
    [NationalId] nvarchar(30) NULL,
    [PassportNumber] nvarchar(50) NULL,
    [PassportCountryCode] nvarchar(100) NULL,
    [FirstName] nvarchar(100) NOT NULL,
    [LastName] nvarchar(100) NOT NULL,
    [DisplayName] nvarchar(200) NULL,
    [DateOfBirth] date NULL,
    CONSTRAINT [PK_Person] PRIMARY KEY ([PersonId])
);

GO
CREATE UNIQUE INDEX [UX_Person_NationalId] ON [hr].[Person] ([NationalId]) WHERE [NationalId] IS NOT NULL;
GO
CREATE INDEX [IX_Person_PassportNumber] ON [hr].[Person] ([PassportNumber]) WHERE [PassportNumber] IS NOT NULL;
