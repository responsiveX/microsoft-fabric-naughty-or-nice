// The query fnReadCoalSheet of the Dataflow Gen2 Dataflow_ExcelCoalChute.
// Add a blank query to the dataflow, replace its text with this file, and rename the query to fnReadCoalSheet.
// The other queries call it by that name. See "Import the Dataflow Queries" in the README.
// This file is a copy of the query in the dataflow of our Fabric workspace.
(content as binary, fileName as text) as table =>
let
    Workbook = Excel.Workbook(content, true, true),
    FirstSheet = Table.SelectRows(Workbook, each [Kind] = "Sheet"){0}[Data],
    TrimmedNames = Table.TransformColumnNames(FirstSheet, Text.Trim),
    WithoutIgnored = Table.RemoveColumns(TrimmedNames, CoalIgnoredColumns, MissingField.Ignore),

    // Every supplier column name, paired with its bronze name
    Pairs = List.Combine(Table.TransformRows(CoalColumnMap, each
        {{[LumpsAndSons], [Column]}, {[SootHappens], [Column]}, {[Scuttlebutt], [Column]}})),
    KnownNames = List.Transform(Pairs, each _{0}),

    // Fail on a column we don't know, rather than load the wrong numbers
    Unknown = List.Difference(Table.ColumnNames(WithoutIgnored), KnownNames),
    Checked =
        if List.IsEmpty(Unknown) then WithoutIgnored
        else error Error.Record(
            "Unknown coal column",
            fileName & " has column(s) that the dataflow doesn't know: " & Text.Combine(Unknown, ", "),
            [File = fileName, Columns = Text.Combine(Unknown, ", ")]),

    Renamed = Table.RenameColumns(Checked, List.Select(Pairs, each _{0} <> _{1}), MissingField.Ignore),

    // Fail if a file is missing one of the bronze columns
    Missing = List.Difference(CoalColumnMap[Column], Table.ColumnNames(Renamed)),
    Result =
        if List.IsEmpty(Missing) then Renamed
        else error Error.Record(
            "Missing coal column",
            fileName & " is missing column(s): " & Text.Combine(Missing, ", "),
            [File = fileName, Columns = Text.Combine(Missing, ", ")])
in
    Result
