/*
    01-CreateTables.sql

    Creates the Children's Registry tables in Azure SQL Database for the initial bulk load
    of the generator output in data/output/sql/ (see data/GenerateDemoData.md).

    The registry tables are created as heaps, with no primary keys, foreign keys, unique
    constraints, check constraints, or indexes, so that the ~9 million rows load as fast
    as possible. Only NOT NULL is declared, because it costs almost nothing during the load.
    Run 02-AddKeysAndIndexes.sql after every part file has loaded.

    Every registry table ends with a RowVersion column (rowversion, the type that was called
    timestamp). SQL Server sets it on every insert and update, so the Fabric Copy job can use it
    to copy only new and changed rows. The CSV files don't include it, so the loader must list
    the columns it inserts. The column is created with the table, because adding it to a
    loaded table rewrites every row.

    The script also creates etl.LoadProgress, which the loader uses to make the load
    resumable at the part-file level. That table is small and is read during the load,
    so it gets its primary key now.

    The script is safe to run more than once. It creates only the objects that do not exist,
    and it never drops a table or deletes data.
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

IF SCHEMA_ID(N'etl') IS NULL
    EXEC (N'CREATE SCHEMA etl AUTHORIZATION dbo;');
GO

/* ------------------------------------------------------------------------------------------
   Load tracking
   One row per part file. The loader writes the row in the same transaction that loads the
   part, so a part is either fully loaded and recorded, or not loaded at all.
------------------------------------------------------------------------------------------ */
IF OBJECT_ID(N'etl.LoadProgress', N'U') IS NULL
BEGIN
    CREATE TABLE etl.LoadProgress
    (
        FilePath     nvarchar(400) NOT NULL,  -- Relative path from manifest.json
        Destination  varchar(20)   NOT NULL,  -- sql, cosmos, blob, workshop-api, lakehouse
        TableName    nvarchar(128) NOT NULL,  -- Table or container name from manifest.json
        FileSha256   char(64)      NOT NULL,  -- SHA-256 hash from manifest.json
        RowsLoaded   int           NOT NULL,
        LoadedAtUtc  datetime2(3)  NOT NULL
            CONSTRAINT DF_LoadProgress_LoadedAtUtc DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT PK_LoadProgress PRIMARY KEY CLUSTERED (FilePath)
    );
END;
GO

/* ------------------------------------------------------------------------------------------
   Region
   The first-level divisions of a country: states and territories in Australia, provinces or
   prefectures elsewhere. CountryCode is ISO 3166-1 alpha-2 and RegionCode is unique only
   within its country (WA is Western Australia, but also Washington), so the key is both.
------------------------------------------------------------------------------------------ */
IF OBJECT_ID(N'dbo.Region', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Region
    (
        CountryCode            char(2)      NOT NULL,
        RegionCode             varchar(3)   NOT NULL,
        RegionName             nvarchar(50) NOT NULL,
        RegionType             varchar(20)  NOT NULL,  -- State or Territory in Australia
        DeliveryOrder          tinyint      NOT NULL,
        TimeZone               varchar(40)  NOT NULL,
        UtcOffsetChristmasEve  varchar(6)   NOT NULL,
        RowVersion             rowversion   NOT NULL
    );
END;
GO

/* ------------------------------------------------------------------------------------------
   City
------------------------------------------------------------------------------------------ */
IF OBJECT_ID(N'dbo.City', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.City
    (
        CityId       uniqueidentifier NOT NULL,
        CountryCode  char(2)          NOT NULL,
        RegionCode   varchar(3)       NOT NULL,
        CityName     nvarchar(60)     NOT NULL,
        Latitude     decimal(8,5)     NOT NULL,
        Longitude    decimal(8,5)     NOT NULL,
        RowVersion   rowversion       NOT NULL
    );
END;
GO

/* ------------------------------------------------------------------------------------------
   Household (~3.1 million rows)
------------------------------------------------------------------------------------------ */
IF OBJECT_ID(N'dbo.Household', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Household
    (
        HouseholdId    uniqueidentifier NOT NULL,
        FamilyName     nvarchar(60)     NOT NULL,
        StreetAddress  nvarchar(120)    NOT NULL,
        CityId         uniqueidentifier NOT NULL,
        CountryCode    char(2)          NOT NULL,
        RegionCode     varchar(3)       NOT NULL,
        Postcode       char(4)          NOT NULL,
        ChildCount     tinyint          NOT NULL,
        RowVersion     rowversion       NOT NULL
    );
END;
GO

/* ------------------------------------------------------------------------------------------
   Child (5.85 million rows)
   The child's address, region, and country come from Household through HouseholdId. The
   Fabric Copy job's source query joins to Household to add CountryCode in bronze.
------------------------------------------------------------------------------------------ */
IF OBJECT_ID(N'dbo.Child', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Child
    (
        ChildId        uniqueidentifier NOT NULL,
        HouseholdId    uniqueidentifier NOT NULL,
        FirstName      nvarchar(60)     NOT NULL,
        LastName       nvarchar(60)     NOT NULL,
        PreferredName  nvarchar(60)     NULL,
        DateOfBirth    date             NOT NULL,
        Gender         varchar(6)       NOT NULL,
        RowVersion     rowversion       NOT NULL
    );
END;
GO
