// The query BronzeLakehouseId of the Dataflow Gen2 Dataflow_ExcelCoalChute.
// Add a blank query to the dataflow, replace its text with this file, and rename the query to BronzeLakehouseId.
// The other queries call it by that name. See "Import the Dataflow Queries" in the README.
// This file is a copy of the query in the dataflow of our Fabric workspace.
let
    Result = Variable.Value("$(/**/VariableLibrary_EnvironmentConfig/BronzeLakehouseId)")
in
    Result
