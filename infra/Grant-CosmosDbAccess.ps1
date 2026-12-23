#Requires -Version 7

<#
.SYNOPSIS
    Grants Microsoft Entra identities a data plane role on the Azure Cosmos DB account, such as
    the Fabric Mirroring Reader role that Fabric mirroring needs for an Entra ID connection.

.DESCRIPTION
    Creates one Cosmos DB data plane role assignment for each principal and role, at the scope of
    the whole account. It never removes or changes an existing assignment.

    Idempotent: a principal that already has the role on the account is left unchanged, so a second
    run changes nothing.

    The roles:

    - FabricMirroringReader: the custom role "Fabric Mirroring Reader" (readMetadata and
      readAnalytics) that main.bicep creates. Give it to the identity that the Fabric mirroring
      connection uses: the Fabric workspace identity, or an Entra user.
    - DataReader: the built-in "Cosmos DB Built-in Data Reader" role.
    - DataContributor: the built-in "Cosmos DB Built-in Data Contributor" role. The loader needs it
      to write documents.

    main.bicep already gives the Entra admin FabricMirroringReader and DataContributor. Use this
    script for anyone else.

    A person runs it by hand, signed in with the Azure CLI (az login), with a role on the Cosmos DB
    account that can write sqlRoleAssignments, such as Owner or Cosmos DB Operator. Data plane
    roles are not Azure RBAC roles, so they don't show under Access control (IAM) in the portal.

.PARAMETER PrincipalId
    The object ID of each Microsoft Entra user, group or service principal to grant the role to.
    For the Fabric workspace identity, use the object ID of its service principal, which is
    fabricWorkspacePrincipalId in main.bicepparam. To find a user's object ID, run:
    az ad user show --id someone@example.com --query id --output tsv

.PARAMETER Role
    The roles to grant. Defaults to FabricMirroringReader.

.PARAMETER SubscriptionId
    The subscription that has the Cosmos DB account.

.PARAMETER ResourceGroupName
    The resource group of the Cosmos DB account: the resource group that main.bicep is deployed
    into.

.PARAMETER CosmosDbAccountName
    The name of the Cosmos DB account: cosmosAccountName in main.bicepparam.

.EXAMPLE
    ./Grant-CosmosDbAccess.ps1 -SubscriptionId 00000000-0000-0000-0000-000000000000 -ResourceGroupName rg-example -CosmosDbAccountName cosmos-example -PrincipalId 11111111-1111-1111-1111-111111111111

    Grants the Fabric Mirroring Reader role to one user or group.

.EXAMPLE
    ./Grant-CosmosDbAccess.ps1 -SubscriptionId 00000000-0000-0000-0000-000000000000 -ResourceGroupName rg-example -CosmosDbAccountName cosmos-example -PrincipalId 11111111-1111-1111-1111-111111111111 -Role FabricMirroringReader, DataReader -WhatIf

    Shows which role assignments would be created, without creating them.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)]
    [guid[]] $PrincipalId,

    [ValidateSet('FabricMirroringReader', 'DataReader', 'DataContributor')]
    [string[]] $Role = 'FabricMirroringReader',

    [Parameter(Mandatory)]
    [guid] $SubscriptionId,

    [Parameter(Mandatory)]
    [ValidatePattern('^[-\w._()]+$')]
    [string] $ResourceGroupName,

    [Parameter(Mandatory)]
    [ValidatePattern('^[a-z0-9-]{3,44}$')]
    [string] $CosmosDbAccountName
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# The role name in Cosmos DB for each value of -Role.
$roleNames = @{
    FabricMirroringReader = 'Fabric Mirroring Reader'
    DataReader            = 'Cosmos DB Built-in Data Reader'
    DataContributor       = 'Cosmos DB Built-in Data Contributor'
}

# The arguments that every az cosmosdb call needs.
$accountArguments = @(
    '--account-name', $CosmosDbAccountName,
    '--resource-group', $ResourceGroupName,
    '--subscription', $SubscriptionId.ToString()
)

function Invoke-AzJson {
    # The parsed JSON output of an az command. Throws with the message when the command fails.
    param(
        [string[]] $Argument,

        [string] $FailureMessage
    )

    $json = az @Argument --output json
    if ($LASTEXITCODE -ne 0) {
        throw $FailureMessage
    }

    return ($json -join "`n") | ConvertFrom-Json
}

$subscriptionName = az account show --subscription $SubscriptionId.ToString() --query name --output tsv
if ($LASTEXITCODE -ne 0) {
    throw "Could not read the subscription '$SubscriptionId'. Run az login, and check that you can see the subscription."
}

Write-Host "Subscription '$($subscriptionName.Trim())', Cosmos DB account '$CosmosDbAccountName'."

$showArguments = @(
    'cosmosdb', 'show',
    '--name', $CosmosDbAccountName,
    '--resource-group', $ResourceGroupName,
    '--subscription', $SubscriptionId.ToString(),
    '--query', 'id',
    '--output', 'tsv'
)
$accountId = az @showArguments
if ($LASTEXITCODE -ne 0) {
    throw "Could not find the Cosmos DB account '$CosmosDbAccountName' in the resource group '$ResourceGroupName'."
}

$accountId = $accountId.Trim()

$definitionArguments = @('cosmosdb', 'sql', 'role', 'definition', 'list') + $accountArguments
$definitions = @(Invoke-AzJson -Argument $definitionArguments -FailureMessage "Reading the role definitions of '$CosmosDbAccountName' failed.")

$assignmentArguments = @('cosmosdb', 'sql', 'role', 'assignment', 'list') + $accountArguments
$assignments = @(Invoke-AzJson -Argument $assignmentArguments -FailureMessage "Reading the role assignments of '$CosmosDbAccountName' failed.")

foreach ($roleKey in $Role) {
    $roleName = $roleNames[$roleKey]
    $definition = $definitions.Where({ $_.roleName -eq $roleName }) | Select-Object -First 1
    if ($null -eq $definition) {
        throw "The role '$roleName' doesn't exist on '$CosmosDbAccountName'. Deploy main.bicep first; it creates the Fabric Mirroring Reader role."
    }

    foreach ($principal in $PrincipalId) {
        $principalText = $principal.ToString()

        # An assignment of this role to this principal at the scope of the whole account. Cosmos DB
        # returns the scope as the account's resource ID, or as "/" for the account.
        $existing = $assignments.Where({
            $_.principalId -eq $principalText -and
            $_.roleDefinitionId -eq $definition.id -and
            ($_.scope -eq $accountId -or $_.scope -eq '/')
        })

        if ($existing.Count -gt 0) {
            Write-Host "'$principalText' already has '$roleName'; left unchanged."
            continue
        }

        if (-not $PSCmdlet.ShouldProcess($principalText, "Grant '$roleName' on '$CosmosDbAccountName'")) {
            continue
        }

        $createArguments = @('cosmosdb', 'sql', 'role', 'assignment', 'create') + $accountArguments + @(
            '--scope', '/',
            '--principal-id', $principalText,
            '--role-definition-id', $definition.name
        )
        $null = Invoke-AzJson -Argument $createArguments -FailureMessage "Granting '$roleName' to '$principalText' failed."
        Write-Host "Granted '$roleName' to '$principalText'."
    }
}
