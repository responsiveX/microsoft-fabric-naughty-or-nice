// The query CoalColumnMap of the Dataflow Gen2 Dataflow_ExcelCoalChute.
// Add a blank query to the dataflow, replace its text with this file, and rename the query to CoalColumnMap.
// The other queries call it by that name. See "Import the Dataflow Queries" in the README.
// This file is a copy of the query in the dataflow of our Fabric workspace.
let
    Source = #table(
        type table [Column = text, LumpsAndSons = text, SootHappens = text, Scuttlebutt = text],
        {
            {"DepotCode",       "DepotCode",   "Depot ID",          "Site Code"},
            {"DepotName",       "DepotName",   "Depot",             "Site"},
            {"City",            "Town",        "Location",          "City"},
            {"State",           "State",       "State/Territory",   "ST"},
            {"WeekEnding",      "WeekEnding",  "Week Ending",       "Week Of"},
            {"OnHand",          "LumpsOnHand", "Stock on Hand (t)", "Scuttles Available"},
            {"DailyProduction", "LumpsPerDay", "Daily Output (t)",  "Scuttles/Day"}
        })
in
    Source
