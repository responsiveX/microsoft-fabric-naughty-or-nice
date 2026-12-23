// The query CoalChute of the Dataflow Gen2 Dataflow_ExcelCoalChute.
// Add a blank query to the dataflow, replace its text with this file, and rename the query to CoalChute.
// The other queries call it by that name. See "Import the Dataflow Queries" in the README.
// This file is a copy of the query in the dataflow of our Fabric workspace.
let
    InboxUrl = "https://onelake.dfs.fabric.microsoft.com/" & WorkspaceId & "/" & BronzeLakehouseId & "/Files/CoalChute/Inbox",
    RunTimeUtc = DateTimeZone.RemoveZone(DateTimeZone.UtcNow()),

    Files = AzureStorage.DataLake(InboxUrl),
    Spreadsheets = Table.SelectRows(Files, each
        Text.Lower([Extension]) = ".xlsx" and not Text.StartsWith([Name], "~$")),

    // Inbox/AU/SootHappens_2026-11-27.xlsx -> AU and SootHappens
    WithCountry = Table.AddColumn(Spreadsheets, "CountryCode", each
        Text.BeforeDelimiter(Text.AfterDelimiter([Folder Path], "/Inbox/"), "/"), type text),
    WithSupplier = Table.AddColumn(WithCountry, "SupplierFile", each
        Text.BeforeDelimiter([Name], "_"), type text),

    WithRows = Table.AddColumn(WithSupplier, "Rows", each fnReadCoalSheet([Content], [Name]), type table),
    FileColumns = Table.SelectColumns(WithRows, {"CountryCode", "SupplierFile", "Name", "Rows"}),
    RenamedFile = Table.RenameColumns(FileColumns, {{"Name", "SourceFileName"}}),
    Expanded = Table.ExpandTableColumn(RenamedFile, "Rows", CoalColumnMap[Column]),

    WithUnit = Table.AddColumn(Expanded, "Unit", each
        Record.FieldOrDefault([LumpsAndSons = "Lump", SootHappens = "Tonne", Scuttlebutt = "Scuttle"],
            [SupplierFile], null), type text),
    WithIngestedAt = Table.AddColumn(WithUnit, "IngestedAtUtc", each RunTimeUtc, type datetime),

    Typed = Table.TransformColumnTypes(WithIngestedAt, {
        {"DepotCode", type text}, {"DepotName", type text}, {"City", type text}, {"State", type text},
        {"WeekEnding", type text}, {"OnHand", type number}, {"DailyProduction", type number}})
in
    Typed
