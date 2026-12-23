/*
    02-AddKeysAndIndexes.sql

    Adds the keys, constraints, and indexes that 01-CreateTables.sql leaves out of the
    Children's Registry tables. Run it once, after every SQL part file has loaded and the
    loader has checked the row counts against manifest.json.

    The script runs in this order:
      1. Clustered primary keys. These turn the heaps into clustered tables, so they go first.
      2. Unique constraints.
      3. Check constraints.
      4. Foreign keys.
      5. Nonclustered indexes.

    Every constraint is created WITH CHECK, so SQL Server validates the loaded rows and marks
    the constraint as trusted (the query optimizer uses only trusted constraints). If the data
    breaks a rule, the statement fails and names the constraint. Fix the data, then run the
    script again.

    The ID columns are GUIDs (uniqueidentifier). The primary keys are still clustered on them:
    the tables are loaded once and then read, so the random order of the GUIDs only costs a
    sort when the key is built. If rows are later inserted in bulk, expect page splits and
    plan to rebuild the indexes afterwards.

    The script is safe to run more than once. It creates only the objects that do not exist.
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

/* ==========================================================================================
   1. Primary keys (clustered, page-compressed)
========================================================================================== */

IF OBJECT_ID(N'dbo.PK_Region', N'PK') IS NULL
    ALTER TABLE dbo.Region
        ADD CONSTRAINT PK_Region PRIMARY KEY CLUSTERED (CountryCode, RegionCode);
GO

IF OBJECT_ID(N'dbo.PK_City', N'PK') IS NULL
    ALTER TABLE dbo.City
        ADD CONSTRAINT PK_City PRIMARY KEY CLUSTERED (CityId);
GO

IF OBJECT_ID(N'dbo.PK_Household', N'PK') IS NULL
    ALTER TABLE dbo.Household
        ADD CONSTRAINT PK_Household PRIMARY KEY CLUSTERED (HouseholdId)
        WITH (DATA_COMPRESSION = PAGE, SORT_IN_TEMPDB = ON);
GO

IF OBJECT_ID(N'dbo.PK_Child', N'PK') IS NULL
    ALTER TABLE dbo.Child
        ADD CONSTRAINT PK_Child PRIMARY KEY CLUSTERED (ChildId)
        WITH (DATA_COMPRESSION = PAGE, SORT_IN_TEMPDB = ON);
GO

/* ==========================================================================================
   2. Unique constraints
========================================================================================== */

-- Santa visits each region once per country.
IF OBJECT_ID(N'dbo.UQ_Region_CountryCode_DeliveryOrder', N'UQ') IS NULL
    ALTER TABLE dbo.Region
        ADD CONSTRAINT UQ_Region_CountryCode_DeliveryOrder UNIQUE (CountryCode, DeliveryOrder);
GO

-- City names are unique within a region. Also supports the foreign key to Region.
IF OBJECT_ID(N'dbo.UQ_City_CountryCode_RegionCode_CityName', N'UQ') IS NULL
    ALTER TABLE dbo.City
        ADD CONSTRAINT UQ_City_CountryCode_RegionCode_CityName UNIQUE (CountryCode, RegionCode, CityName);
GO

-- The plan requires each address to be unique within a city. Also supports the foreign key to City.
IF OBJECT_ID(N'dbo.UQ_Household_CityId_StreetAddress', N'UQ') IS NULL
    ALTER TABLE dbo.Household
        ADD CONSTRAINT UQ_Household_CityId_StreetAddress UNIQUE (CityId, StreetAddress)
        WITH (DATA_COMPRESSION = PAGE, SORT_IN_TEMPDB = ON);
GO

/* ==========================================================================================
   3. Check constraints
========================================================================================== */

IF OBJECT_ID(N'dbo.CK_Region_DeliveryOrder', N'C') IS NULL
    ALTER TABLE dbo.Region WITH CHECK
        ADD CONSTRAINT CK_Region_DeliveryOrder CHECK (DeliveryOrder >= 1);
GO

IF OBJECT_ID(N'dbo.CK_Region_UtcOffsetChristmasEve', N'C') IS NULL
    ALTER TABLE dbo.Region WITH CHECK
        ADD CONSTRAINT CK_Region_UtcOffsetChristmasEve
        CHECK (UtcOffsetChristmasEve LIKE '[+-][0-9][0-9]:[0-9][0-9]');
GO

IF OBJECT_ID(N'dbo.CK_City_Latitude', N'C') IS NULL
    ALTER TABLE dbo.City WITH CHECK
        ADD CONSTRAINT CK_City_Latitude CHECK (Latitude BETWEEN -90 AND 90);
GO

IF OBJECT_ID(N'dbo.CK_City_Longitude', N'C') IS NULL
    ALTER TABLE dbo.City WITH CHECK
        ADD CONSTRAINT CK_City_Longitude CHECK (Longitude BETWEEN -180 AND 180);
GO

IF OBJECT_ID(N'dbo.CK_Household_Postcode', N'C') IS NULL
    ALTER TABLE dbo.Household WITH CHECK
        ADD CONSTRAINT CK_Household_Postcode CHECK (Postcode LIKE '[0-9][0-9][0-9][0-9]');
GO

-- The upper limit comes from config (familySizeWeights), so only the lower limit is fixed here.
IF OBJECT_ID(N'dbo.CK_Household_ChildCount', N'C') IS NULL
    ALTER TABLE dbo.Household WITH CHECK
        ADD CONSTRAINT CK_Household_ChildCount CHECK (ChildCount >= 1);
GO

IF OBJECT_ID(N'dbo.CK_Child_Gender', N'C') IS NULL
    ALTER TABLE dbo.Child WITH CHECK
        ADD CONSTRAINT CK_Child_Gender CHECK (Gender IN ('Male', 'Female'));
GO

/* ==========================================================================================
   4. Foreign keys
========================================================================================== */

IF OBJECT_ID(N'dbo.FK_City_Region', N'F') IS NULL
    ALTER TABLE dbo.City WITH CHECK
        ADD CONSTRAINT FK_City_Region
        FOREIGN KEY (CountryCode, RegionCode) REFERENCES dbo.Region (CountryCode, RegionCode);
GO

IF OBJECT_ID(N'dbo.FK_Household_City', N'F') IS NULL
    ALTER TABLE dbo.Household WITH CHECK
        ADD CONSTRAINT FK_Household_City
        FOREIGN KEY (CityId) REFERENCES dbo.City (CityId);
GO

IF OBJECT_ID(N'dbo.FK_Household_Region', N'F') IS NULL
    ALTER TABLE dbo.Household WITH CHECK
        ADD CONSTRAINT FK_Household_Region
        FOREIGN KEY (CountryCode, RegionCode) REFERENCES dbo.Region (CountryCode, RegionCode);
GO

IF OBJECT_ID(N'dbo.FK_Child_Household', N'F') IS NULL
    ALTER TABLE dbo.Child WITH CHECK
        ADD CONSTRAINT FK_Child_Household
        FOREIGN KEY (HouseholdId) REFERENCES dbo.Household (HouseholdId);
GO

/* ==========================================================================================
   5. Nonclustered indexes
   City (CountryCode, RegionCode) and Household.CityId are already the leading columns of unique
   constraints. Low-selectivity columns on the large tables (CountryCode and RegionCode) are not
   indexed on their own.

   Each table has an index on (CountryCode, RowVersion). The Fabric Copy job uses it to find
   the rows that were inserted or changed since its last run with a range seek, instead of
   scanning the table. Child has no CountryCode column, so its index is on RowVersion only. The
   Copy job loads every country's children with a query that joins to Household to add
   CountryCode, and it uses Child.RowVersion as the watermark. Every update changes RowVersion,
   so these indexes change on every update.
========================================================================================== */

-- Change tracking for the Copy job.
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE object_id = OBJECT_ID(N'dbo.Region') AND name = N'IX_Region_CountryCode_RowVersion')
    CREATE NONCLUSTERED INDEX IX_Region_CountryCode_RowVersion
        ON dbo.Region (CountryCode, RowVersion);
GO

-- Change tracking for the Copy job.
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE object_id = OBJECT_ID(N'dbo.City') AND name = N'IX_City_CountryCode_RowVersion')
    CREATE NONCLUSTERED INDEX IX_City_CountryCode_RowVersion
        ON dbo.City (CountryCode, RowVersion);
GO

-- Change tracking for the Copy job.
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE object_id = OBJECT_ID(N'dbo.Household') AND name = N'IX_Household_CountryCode_RowVersion')
    CREATE NONCLUSTERED INDEX IX_Household_CountryCode_RowVersion
        ON dbo.Household (CountryCode, RowVersion)
        WITH (DATA_COMPRESSION = PAGE, SORT_IN_TEMPDB = ON);
GO

-- Change tracking for the Copy job. Child has no CountryCode column.
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE object_id = OBJECT_ID(N'dbo.Child') AND name = N'IX_Child_RowVersion')
    CREATE NONCLUSTERED INDEX IX_Child_RowVersion
        ON dbo.Child (RowVersion)
        WITH (DATA_COMPRESSION = PAGE, SORT_IN_TEMPDB = ON);
GO

-- Finds the children in a household (sibling verification), and supports FK_Child_Household.
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE object_id = OBJECT_ID(N'dbo.Child') AND name = N'IX_Child_HouseholdId')
    CREATE NONCLUSTERED INDEX IX_Child_HouseholdId
        ON dbo.Child (HouseholdId)
        WITH (DATA_COMPRESSION = PAGE, SORT_IN_TEMPDB = ON);
GO

-- Name search, for example to find the featured children during the demo.
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE object_id = OBJECT_ID(N'dbo.Child') AND name = N'IX_Child_LastName_FirstName')
    CREATE NONCLUSTERED INDEX IX_Child_LastName_FirstName
        ON dbo.Child (LastName, FirstName)
        INCLUDE (PreferredName, DateOfBirth, HouseholdId)
        WITH (DATA_COMPRESSION = PAGE, SORT_IN_TEMPDB = ON);
GO
