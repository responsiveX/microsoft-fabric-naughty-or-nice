-- Creates the tables, stored procedures and views of GoldWarehouse, the gold layer of North Pole DataWorks.
-- Run it in the SQL query editor of GoldWarehouse. Each GO starts a new batch.
-- You can run it again: it creates only the tables that don't exist yet, and keeps their data.
-- It creates or updates every stored procedure and view.
-- This script is generated from the SQL database project of our Fabric workspace.

IF OBJECT_ID(N'[dbo].[AgeRange]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[AgeRange] (
        [AgeRange]  VARCHAR (5)  NOT NULL,
        [MinAge]    INT          NOT NULL,
        [MaxAge]    INT          NOT NULL,
        [Label]     VARCHAR (40) NOT NULL,
        [SortOrder] INT          NOT NULL
    );
END;
GO

IF OBJECT_ID(N'[dbo].[CoalSupply]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[CoalSupply] (
        [CountryCode]          CHAR (2)      NOT NULL,
        [RegionCode]           VARCHAR (3)   NOT NULL,
        [RegionKey]            VARCHAR (6)   NOT NULL,
        [RegionName]           VARCHAR (100) NOT NULL,
        [Supplier]             VARCHAR (60)  NOT NULL,
        [DepotCode]            VARCHAR (20)  NOT NULL,
        [DepotName]            VARCHAR (120) NULL,
        [City]                 VARCHAR (120) NULL,
        [WeekEnding]           DATE          NOT NULL,
        [OnHandLumps]          INT           NOT NULL,
        [DailyProductionLumps] INT           NOT NULL,
        [SourceFileName]       VARCHAR (200) NOT NULL,
        [IngestedAtUtc]        DATETIME2 (6) NOT NULL
    );
END;
GO

IF OBJECT_ID(N'[dbo].[GiftSupply]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[GiftSupply] (
        [CountryCode]          CHAR (2)      NOT NULL,
        [WorkbenchName]        VARCHAR (100) NOT NULL,
        [GiftTier]             VARCHAR (20)  NOT NULL,
        [AgeRange]             VARCHAR (5)   NOT NULL,
        [ReportDate]           DATE          NOT NULL,
        [ReportedAt]           DATETIME2 (6) NOT NULL,
        [GiftsOnHand]          INT           NOT NULL,
        [ProductionRatePerDay] INT           NOT NULL,
        [ElvesAssigned]        INT           NOT NULL,
        [ReportId]             VARCHAR (36)  NOT NULL,
        [ReportedBy]           VARCHAR (40)  NULL
    );
END;
GO

IF OBJECT_ID(N'[dbo].[NiceList]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[NiceList] (
        [ChildId]              VARCHAR (36)   NOT NULL,
        [ScoringYear]          INT            NOT NULL,
        [CountryCode]          CHAR (2)       NOT NULL,
        [RegionCode]           VARCHAR (3)    NOT NULL,
        [RegionKey]            VARCHAR (6)    NOT NULL,
        [RegionName]           VARCHAR (100)  NOT NULL,
        [CityId]               VARCHAR (36)   NOT NULL,
        [CityName]             VARCHAR (120)  NOT NULL,
        [HouseholdId]          VARCHAR (36)   NOT NULL,
        [FirstName]            VARCHAR (120)  NOT NULL,
        [PreferredName]        VARCHAR (120)  NULL,
        [LastName]             VARCHAR (120)  NOT NULL,
        [Gender]               VARCHAR (6)    NOT NULL,
        [DateOfBirth]          DATE           NOT NULL,
        [AgeAtChristmasEve]    INT            NOT NULL,
        [AgeRange]             VARCHAR (5)    NOT NULL,
        [StartingScore]        DECIMAL (5, 2) NOT NULL,
        [CurrentScore]         DECIMAL (5, 2) NOT NULL,
        [ScoreDeltaYearToDate] DECIMAL (6, 2) NOT NULL,
        [ListPlacement]        VARCHAR (7)    NOT NULL,
        [Outcome]              VARCHAR (20)   NOT NULL,
        [GiftTier]             VARCHAR (20)   NULL,
        [CoalLumps]            INT            NOT NULL,
        [IsOnTheBubble]        BIT            NOT NULL,
        [YearsOnRecord]        INT            NOT NULL,
        [YearsOnNaughtyList]   INT            NOT NULL,
        [LastYearOutcome]      VARCHAR (20)   NULL,
        [ScoreAsOf]            DATETIME2 (6)  NOT NULL,
        [ScoredAtUtc]          DATETIME2 (6)  NOT NULL
    );
END;
GO

IF OBJECT_ID(N'[dbo].[Region]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[Region] (
        [CountryCode]   CHAR (2)      NOT NULL,
        [RegionCode]    VARCHAR (3)   NOT NULL,
        [RegionKey]     VARCHAR (6)   NOT NULL,
        [RegionName]    VARCHAR (100) NOT NULL,
        [RegionType]    VARCHAR (20)  NOT NULL,
        [DeliveryOrder] INT           NOT NULL,
        [TimeZone]      VARCHAR (40)  NOT NULL
    );
END;
GO

IF OBJECT_ID(N'[dbo].[ScoreBand]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[ScoreBand] (
        [MinScore]      DECIMAL (5, 2) NOT NULL,
        [MaxScore]      DECIMAL (5, 2) NOT NULL,
        [ListPlacement] VARCHAR (7)    NOT NULL,
        [Outcome]       VARCHAR (20)   NOT NULL,
        [GiftTier]      VARCHAR (20)   NULL,
        [CoalLumps]     INT            NOT NULL,
        [SortOrder]     INT            NOT NULL
    );
END;
GO

IF OBJECT_ID(N'[dbo].[YearlyOutcome]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[YearlyOutcome] (
        [ChildId]        VARCHAR (36)   NOT NULL,
        [Year]           INT            NOT NULL,
        [CountryCode]    CHAR (2)       NOT NULL,
        [AgeAtChristmas] INT            NOT NULL,
        [StartingScore]  DECIMAL (5, 2) NOT NULL,
        [FinalScore]     DECIMAL (5, 2) NOT NULL,
        [ScoreDelta]     DECIMAL (6, 2) NOT NULL,
        [ListPlacement]  VARCHAR (7)    NOT NULL,
        [Outcome]        VARCHAR (20)   NOT NULL,
        [CoalLumps]      INT            NOT NULL,
        [WasOnTheBubble] BIT            NOT NULL,
        [SantasNotes]    VARCHAR (500)  NULL
    );
END;
GO

-- Empties the table that Notebook_LoadCoalSupply loads. Pipeline_LoadNiceList runs it just before the notebook.
CREATE OR ALTER PROCEDURE [dbo].[usp_TruncateCoalSupply]
AS
BEGIN
    TRUNCATE TABLE [dbo].[CoalSupply];
END;
GO

-- Empties the table that Notebook_LoadGiftSupply loads. Pipeline_LoadNiceList runs it just before the notebook.
CREATE OR ALTER PROCEDURE [dbo].[usp_TruncateGiftSupply]
AS
BEGIN
    TRUNCATE TABLE [dbo].[GiftSupply];
END;
GO

-- Empties the tables that Notebook_LoadNiceList loads. Pipeline_LoadNiceList runs it just before the notebook,
-- which appends all of silver. The Spark connector cannot run TRUNCATE, so the pipeline does it.
CREATE OR ALTER PROCEDURE [dbo].[usp_TruncateNiceList]
AS
BEGIN
    TRUNCATE TABLE [dbo].[NiceList];
    TRUNCATE TABLE [dbo].[YearlyOutcome];
    TRUNCATE TABLE [dbo].[Region];
    TRUNCATE TABLE [dbo].[ScoreBand];
    TRUNCATE TABLE [dbo].[AgeRange];
END;
GO

-- Coal demand for each region: the Naughty children of the latest scoring year, and their coal lumps.
CREATE OR ALTER VIEW [dbo].[vCoalDemand]
AS
WITH [CurrentYear] AS
(
    SELECT [CountryCode], MAX([ScoringYear]) AS [ScoringYear]
    FROM [dbo].[NiceList]
    GROUP BY [CountryCode]
)
SELECT
    [n].[CountryCode],
    [n].[RegionCode],
    [n].[ScoringYear],
    SUM(CASE WHEN [n].[ListPlacement] = 'Naughty' THEN 1 ELSE 0 END) AS [NaughtyChildren],
    SUM(CAST([n].[CoalLumps] AS BIGINT)) AS [DemandLumps]
FROM [dbo].[NiceList] AS [n]
JOIN [CurrentYear] AS [y]
    ON [y].[CountryCode] = [n].[CountryCode]
   AND [y].[ScoringYear] = [n].[ScoringYear]
GROUP BY [n].[CountryCode], [n].[RegionCode], [n].[ScoringYear];
GO

-- The latest clean report of each workbench, and its gift supply by Christmas Eve.
-- Supply = gifts on hand + production rate x days from the report to 24 December. When the newest report of a
-- workbench was quarantined, its latest clean report is older, and the extra days of production are counted.
CREATE OR ALTER VIEW [dbo].[vGiftSupplyByWorkbench]
AS
WITH [Ranked] AS
(
    SELECT
        [g].*,
        ROW_NUMBER() OVER (
            PARTITION BY [g].[CountryCode], [g].[WorkbenchName]
            ORDER BY [g].[ReportedAt] DESC, [g].[ReportId] DESC) AS [ReportRank]
    FROM [dbo].[GiftSupply] AS [g]
),
[Latest] AS
(
    SELECT
        [CountryCode],
        [WorkbenchName],
        [GiftTier],
        [AgeRange],
        [ReportDate] AS [LatestReportDate],
        [GiftsOnHand],
        [ProductionRatePerDay],
        [ElvesAssigned],
        DATEDIFF(DAY, [ReportDate], DATEFROMPARTS(YEAR([ReportDate]), 12, 24)) AS [DaysToChristmasEve]
    FROM [Ranked]
    WHERE [ReportRank] = 1
)
SELECT
    [l].*,
    CAST([l].[GiftsOnHand] AS BIGINT) + CAST([l].[ProductionRatePerDay] AS BIGINT) * [l].[DaysToChristmasEve]
        AS [SupplyByChristmasEve]
FROM [Latest] AS [l];
GO

-- Coal supply by Christmas Eve for each depot, against the depot's fair share of its region's demand.
-- Supply = on-hand stock of the depot's latest week + daily production x days from that week to 24 December.
-- Fair share = region demand / number of depots in the region. Coverage below 1 means the depot is short.
CREATE OR ALTER VIEW [dbo].[vCoalSupplyByDepot]
AS
WITH [LatestWeek] AS
(
    SELECT [CountryCode], [DepotCode], MAX([WeekEnding]) AS [WeekEnding]
    FROM [dbo].[CoalSupply]
    GROUP BY [CountryCode], [DepotCode]
),
[DepotSupply] AS
(
    SELECT
        [s].[CountryCode],
        [s].[RegionCode],
        [s].[RegionName],
        [s].[Supplier],
        [s].[DepotCode],
        [s].[DepotName],
        [s].[City],
        [s].[WeekEnding] AS [LatestWeekEnding],
        [s].[OnHandLumps],
        [s].[DailyProductionLumps],
        DATEDIFF(DAY, [s].[WeekEnding], DATEFROMPARTS(YEAR([s].[WeekEnding]), 12, 24)) AS [DaysToChristmasEve],
        COUNT(*) OVER (PARTITION BY [s].[CountryCode], [s].[RegionCode]) AS [DepotsInRegion]
    FROM [dbo].[CoalSupply] AS [s]
    JOIN [LatestWeek] AS [l]
        ON [l].[CountryCode] = [s].[CountryCode]
       AND [l].[DepotCode] = [s].[DepotCode]
       AND [l].[WeekEnding] = [s].[WeekEnding]
),
[WithDemand] AS
(
    SELECT
        [d].*,
        CAST([d].[OnHandLumps] AS BIGINT) + CAST([d].[DailyProductionLumps] AS BIGINT) * [d].[DaysToChristmasEve]
            AS [SupplyByChristmasEveLumps],
        COALESCE([c].[DemandLumps], 0) AS [RegionDemandLumps],
        CAST(COALESCE([c].[DemandLumps], 0) AS DECIMAL (18, 2)) / [d].[DepotsInRegion] AS [FairShareDemandLumps]
    FROM [DepotSupply] AS [d]
    LEFT JOIN [dbo].[vCoalDemand] AS [c]
        ON [c].[CountryCode] = [d].[CountryCode]
       AND [c].[RegionCode] = [d].[RegionCode]
)
SELECT
    [w].*,
    CAST([w].[SupplyByChristmasEveLumps] / NULLIF([w].[FairShareDemandLumps], 0) AS DECIMAL (18, 4)) AS [CoverageRatio],
    [w].[SupplyByChristmasEveLumps] - [w].[FairShareDemandLumps] AS [SurplusLumps]
FROM [WithDemand] AS [w];
GO

-- Gift supply by Christmas Eve against gift demand, for each country, gift tier, and age range. Demand is one gift for
-- each Nice child of the latest scoring year. Every tier and age range has a row, even with no demand or no supply.
-- Must match validation/GiftSupplyDemandExpected.csv from the data generator.
-- ProductionStatus: Behind when coverage is below 1.00, Over-producing when coverage is above 1.30 or there is supply
-- with no demand, and On track otherwise.
CREATE OR ALTER VIEW [dbo].[vGiftSupplyVsDemand]
AS
WITH [CurrentYear] AS
(
    SELECT [CountryCode], MAX([ScoringYear]) AS [ScoringYear]
    FROM [dbo].[NiceList]
    GROUP BY [CountryCode]
),
[Cells] AS
(
    SELECT
        [c].[CountryCode],
        [b].[GiftTier],
        [b].[SortOrder] AS [GiftTierSortOrder],
        [a].[AgeRange],
        [a].[Label] AS [AgeRangeLabel],
        [a].[SortOrder] AS [AgeRangeSortOrder]
    FROM (SELECT DISTINCT [CountryCode] FROM [dbo].[Region]) AS [c]
    CROSS JOIN (SELECT [GiftTier], [SortOrder] FROM [dbo].[ScoreBand] WHERE [GiftTier] IS NOT NULL) AS [b]
    CROSS JOIN [dbo].[AgeRange] AS [a]
),
[Demand] AS
(
    SELECT [n].[CountryCode], [n].[GiftTier], [n].[AgeRange], COUNT_BIG(*) AS [DemandGifts]
    FROM [dbo].[NiceList] AS [n]
    JOIN [CurrentYear] AS [y]
        ON [y].[CountryCode] = [n].[CountryCode]
       AND [y].[ScoringYear] = [n].[ScoringYear]
    WHERE [n].[ListPlacement] = 'Nice'
    GROUP BY [n].[CountryCode], [n].[GiftTier], [n].[AgeRange]
),
[Supply] AS
(
    SELECT
        [CountryCode],
        [GiftTier],
        [AgeRange],
        COUNT(*) AS [Workbenches],
        SUM([ElvesAssigned]) AS [ElvesAssigned],
        SUM(CAST([GiftsOnHand] AS BIGINT)) AS [GiftsOnHand],
        SUM(CAST([ProductionRatePerDay] AS BIGINT)) AS [ProductionRatePerDay],
        MIN([DaysToChristmasEve]) AS [DaysToChristmasEve],
        SUM([SupplyByChristmasEve]) AS [SupplyByChristmasEve]
    FROM [dbo].[vGiftSupplyByWorkbench]
    GROUP BY [CountryCode], [GiftTier], [AgeRange]
),
[Totals] AS
(
    SELECT
        [c].[CountryCode],
        [c].[GiftTier],
        [c].[GiftTierSortOrder],
        [c].[AgeRange],
        [c].[AgeRangeLabel],
        [c].[AgeRangeSortOrder],
        COALESCE([s].[Workbenches], 0) AS [Workbenches],
        COALESCE([s].[ElvesAssigned], 0) AS [ElvesAssigned],
        COALESCE([d].[DemandGifts], 0) AS [DemandGifts],
        COALESCE([s].[GiftsOnHand], 0) AS [GiftsOnHand],
        COALESCE([s].[ProductionRatePerDay], 0) AS [ProductionRatePerDay],
        [s].[DaysToChristmasEve],
        COALESCE([s].[SupplyByChristmasEve], 0) AS [SupplyByChristmasEve]
    FROM [Cells] AS [c]
    LEFT JOIN [Demand] AS [d]
        ON [d].[CountryCode] = [c].[CountryCode]
       AND [d].[GiftTier] = [c].[GiftTier]
       AND [d].[AgeRange] = [c].[AgeRange]
    LEFT JOIN [Supply] AS [s]
        ON [s].[CountryCode] = [c].[CountryCode]
       AND [s].[GiftTier] = [c].[GiftTier]
       AND [s].[AgeRange] = [c].[AgeRange]
),
[Measures] AS
(
    SELECT
        [t].*,
        CAST(CAST([t].[SupplyByChristmasEve] AS DECIMAL (18, 2)) / NULLIF([t].[DemandGifts], 0) AS DECIMAL (18, 4))
            AS [CoverageRatio],
        [t].[SupplyByChristmasEve] - [t].[DemandGifts] AS [ProductionGap],
        CASE WHEN [t].[DemandGifts] > [t].[GiftsOnHand] AND [t].[DaysToChristmasEve] > 0
             THEN CAST(CEILING(CAST([t].[DemandGifts] - [t].[GiftsOnHand] AS DECIMAL (18, 2)) / [t].[DaysToChristmasEve])
                       AS BIGINT)
             ELSE 0 END AS [RequiredProductionRatePerDay]
    FROM [Totals] AS [t]
)
SELECT
    [m].*,
    CASE
        WHEN [m].[DemandGifts] = 0 AND [m].[SupplyByChristmasEve] > 0 THEN 'Over-producing'
        WHEN [m].[DemandGifts] = 0 THEN 'On track'
        WHEN [m].[CoverageRatio] < 1.00 THEN 'Behind'
        WHEN [m].[CoverageRatio] > 1.30 THEN 'Over-producing'
        ELSE 'On track'
    END AS [ProductionStatus]
FROM [Measures] AS [m];
GO

-- Coal supply by Christmas Eve against coal demand, for each region. Must match validation/CoalDemandExpected.csv
-- from the data generator. Coverage below 1, and a shortfall above 0, mean the region is short of coal.
CREATE OR ALTER VIEW [dbo].[vCoalSupplyVsDemand]
AS
WITH [Supply] AS
(
    SELECT
        [CountryCode],
        [RegionCode],
        COUNT(*) AS [Depots],
        SUM([SupplyByChristmasEveLumps]) AS [SupplyByChristmasEveLumps]
    FROM [dbo].[vCoalSupplyByDepot]
    GROUP BY [CountryCode], [RegionCode]
),
[Totals] AS
(
    SELECT
        [r].[CountryCode],
        [r].[RegionCode],
        [r].[RegionKey],
        [r].[RegionName],
        COALESCE([d].[NaughtyChildren], 0) AS [NaughtyChildren],
        COALESCE([d].[DemandLumps], 0) AS [DemandLumps],
        COALESCE([s].[Depots], 0) AS [Depots],
        COALESCE([s].[SupplyByChristmasEveLumps], 0) AS [SupplyByChristmasEveLumps]
    FROM [dbo].[Region] AS [r]
    LEFT JOIN [dbo].[vCoalDemand] AS [d]
        ON [d].[CountryCode] = [r].[CountryCode]
       AND [d].[RegionCode] = [r].[RegionCode]
    LEFT JOIN [Supply] AS [s]
        ON [s].[CountryCode] = [r].[CountryCode]
       AND [s].[RegionCode] = [r].[RegionCode]
)
SELECT
    [t].*,
    CAST(CAST([t].[SupplyByChristmasEveLumps] AS DECIMAL (18, 2)) / NULLIF([t].[DemandLumps], 0) AS DECIMAL (18, 4))
        AS [CoverageRatio],
    CASE WHEN [t].[DemandLumps] > [t].[SupplyByChristmasEveLumps]
         THEN [t].[DemandLumps] - [t].[SupplyByChristmasEveLumps]
         ELSE 0 END AS [ShortfallLumps]
FROM [Totals] AS [t];
GO

-- The Elf Acceleration Report: for each gift tier and age range, the production status from vGiftSupplyVsDemand, the
-- change in the production rate that meets demand by Christmas Eve, and the elves to add or release.
-- Elves are counted at the rate of the tier and age range: gifts per day / elves assigned. Elves needed = the required
-- rate / that rate, rounded up. ElvesChange is positive for elves to add (Behind) and negative for elves to release
-- (Over-producing). It is 0 when production is on track.
CREATE OR ALTER VIEW [dbo].[vElfAcceleration]
AS
WITH [Rates] AS
(
    SELECT
        [v].*,
        CAST(CAST([v].[ProductionRatePerDay] AS DECIMAL (18, 2)) / NULLIF([v].[ElvesAssigned], 0) AS DECIMAL (18, 2))
            AS [GiftsPerElfPerDay]
    FROM [dbo].[vGiftSupplyVsDemand] AS [v]
),
[Needed] AS
(
    SELECT
        [r].*,
        CAST(CEILING([r].[RequiredProductionRatePerDay] / NULLIF([r].[GiftsPerElfPerDay], 0)) AS INT) AS [ElvesNeeded]
    FROM [Rates] AS [r]
),
[Changes] AS
(
    SELECT
        [n].*,
        CASE WHEN [n].[ProductionStatus] = 'Behind' AND [n].[ElvesNeeded] > [n].[ElvesAssigned]
             THEN [n].[ElvesNeeded] - [n].[ElvesAssigned] ELSE 0 END AS [ElvesToAdd],
        CASE WHEN [n].[ProductionStatus] = 'Over-producing' AND [n].[ElvesAssigned] > COALESCE([n].[ElvesNeeded], 0)
             THEN [n].[ElvesAssigned] - COALESCE([n].[ElvesNeeded], 0) ELSE 0 END AS [ElvesToRelease]
    FROM [Needed] AS [n]
)
SELECT
    [c].[CountryCode],
    [c].[GiftTier],
    [c].[GiftTierSortOrder],
    [c].[AgeRange],
    [c].[AgeRangeLabel],
    [c].[AgeRangeSortOrder],
    [c].[ProductionStatus],
    [c].[DemandGifts],
    [c].[SupplyByChristmasEve],
    [c].[CoverageRatio],
    [c].[ProductionGap],
    [c].[Workbenches],
    [c].[ElvesAssigned],
    [c].[ProductionRatePerDay],
    [c].[RequiredProductionRatePerDay],
    [c].[RequiredProductionRatePerDay] - [c].[ProductionRatePerDay] AS [RateChangePerDay],
    [c].[GiftsPerElfPerDay],
    [c].[ElvesNeeded],
    [c].[ElvesToAdd],
    [c].[ElvesToRelease],
    [c].[ElvesToAdd] - [c].[ElvesToRelease] AS [ElvesChange]
FROM [Changes] AS [c];
GO

-- For each region that is short of coal: the shortfall, and the supplier with the largest surplus in its depots in
-- other regions of the same country. A depot's surplus is its supply by Christmas Eve minus its fair share of its own
-- region's demand (see vCoalSupplyByDepot). Only depots with a surplus count.
CREATE OR ALTER VIEW [dbo].[vCoalReorder]
AS
WITH [Short] AS
(
    SELECT [CountryCode], [RegionCode], [RegionKey], [RegionName], [ShortfallLumps]
    FROM [dbo].[vCoalSupplyVsDemand]
    WHERE [ShortfallLumps] > 0
),
[SupplierSurplus] AS
(
    SELECT
        [s].[CountryCode],
        [s].[RegionCode],
        [d].[Supplier],
        SUM([d].[SurplusLumps]) AS [SurplusLumps],
        ROW_NUMBER() OVER (
            PARTITION BY [s].[CountryCode], [s].[RegionCode]
            ORDER BY SUM([d].[SurplusLumps]) DESC, [d].[Supplier]) AS [SurplusRank]
    FROM [Short] AS [s]
    JOIN [dbo].[vCoalSupplyByDepot] AS [d]
        ON [d].[CountryCode] = [s].[CountryCode]
       AND [d].[RegionCode] <> [s].[RegionCode]
       AND [d].[SurplusLumps] > 0
    GROUP BY [s].[CountryCode], [s].[RegionCode], [d].[Supplier]
)
SELECT
    [s].[CountryCode],
    [s].[RegionCode],
    [s].[RegionKey],
    [s].[RegionName],
    [s].[ShortfallLumps],
    [p].[Supplier] AS [RecommendedSupplier],
    CAST([p].[SurplusLumps] AS DECIMAL (18, 0)) AS [SupplierSurplusLumps],
    CASE WHEN [p].[SurplusLumps] >= [s].[ShortfallLumps] THEN 1 ELSE 0 END AS [CoversShortfall]
FROM [Short] AS [s]
LEFT JOIN [SupplierSurplus] AS [p]
    ON [p].[CountryCode] = [s].[CountryCode]
   AND [p].[RegionCode] = [s].[RegionCode]
   AND [p].[SurplusRank] = 1;
GO
