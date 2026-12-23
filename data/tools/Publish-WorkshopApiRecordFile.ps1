#Requires -Version 7

<#
.SYNOPSIS
    Uploads WorkshopApiRecords.csv to the workshop-api container and restarts the North Pole Hotline
    web app, so the Workshop API serves the new records.

.DESCRIPTION
    Checks that the file has the columns the Workshop API reads, then uploads it to the
    workshop-api container, overwriting the blob that is there. The web app reads the records
    only when it starts, so the script then restarts it. A restart clears the Hotline's scenario
    state, so don't run this script while a scenario is running.

    Idempotent: when the blob already has the same content (the same MD5 hash), the script
    changes nothing and does not restart the app.

    A person runs it by hand after the generator runs. It signs in with the Azure CLI identity
    (az login), which needs Storage Blob Data Contributor on the storage account (the admin
    group has it) and the right to restart the web app. It never changes the storage account,
    the container, or the app settings.

    The overwrite and the restart can't be undone, so PowerShell asks before each one. Pass
    -Confirm:$false to run it without prompts.

.PARAMETER SubscriptionId
    The subscription that holds the storage account and the web app.

.PARAMETER StorageAccountName
    The storage account of the workshop-api container: storageAccountName in
    infra/main.bicepparam.

.PARAMETER LiteralPath
    The records file. Defaults to data/output/workshop-api/WorkshopApiRecords.csv, where the
    generator writes it.

.PARAMETER ContainerName
    The container that the Workshop API reads. Defaults to workshop-api.

.PARAMETER ResourceGroupName
    The resource group of the web app. Required with -HotlineAppName.

.PARAMETER HotlineAppName
    The North Pole Hotline web app to restart: hotlineAppName in infra/main.bicepparam. When it is
    not given, the script uploads the file and warns that the app must be restarted.

.EXAMPLE
    ./Publish-WorkshopApiRecordFile.ps1 -SubscriptionId <subscription-id> -StorageAccountName <storageAccountName> -ResourceGroupName <resourceGroupName> -HotlineAppName <hotlineAppName> -WhatIf
    Shows whether the file would be uploaded and the app restarted, without changing anything.
    Replace each <placeholder> with the value from infra/main.bicepparam and your subscription.

.EXAMPLE
    ./Publish-WorkshopApiRecordFile.ps1 -SubscriptionId <subscription-id> -StorageAccountName <storageAccountName> -ResourceGroupName <resourceGroupName> -HotlineAppName <hotlineAppName> -Confirm:$false
    Uploads the file and restarts the app without prompts.
#>
[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param(
    [Parameter(Mandatory)]
    [guid] $SubscriptionId,

    [Parameter(Mandatory)]
    [ValidatePattern('^[a-z0-9]{3,24}$')]
    [string] $StorageAccountName,

    [string] $LiteralPath = (Join-Path $PSScriptRoot '..' 'output' 'workshop-api' 'WorkshopApiRecords.csv'),

    [ValidatePattern('^[a-z0-9](?:[a-z0-9]|-(?=[a-z0-9])){2,62}$')]
    [string] $ContainerName = 'workshop-api',

    [ValidateNotNullOrEmpty()]
    [string] $ResourceGroupName,

    [ValidateNotNullOrEmpty()]
    [string] $HotlineAppName
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# The name the Workshop API reads (WorkshopApi:RecordsBlobName).
$blobName = 'WorkshopApiRecords.csv'

# The columns that WorkshopRecordsCsvParser needs. A file from before the generator change has
# WorkbenchId in place of WorkbenchName, and the app would fail to load it.
$requiredColumns = @(
    'ApiPage', 'ReportId', 'CountryCode', 'WorkbenchName', 'GiftTier', 'AgeRange', 'GiftsOnHand',
    'ProductionRatePerDay', 'ElvesAssigned', 'ReportedAt', 'ReportedBy'
)

function Get-ContentMd5 {
    # The base64 MD5 hash of a file, in the form that Blob Storage keeps as Content-MD5.
    param([string] $FilePath)

    $bytes = [System.IO.File]::ReadAllBytes($FilePath)
    return [Convert]::ToBase64String([System.Security.Cryptography.MD5]::HashData($bytes))
}

if ($HotlineAppName -and -not $ResourceGroupName) {
    throw 'Pass -ResourceGroupName with -HotlineAppName, so the script can restart the web app.'
}

if (-not (Test-Path -LiteralPath $LiteralPath -PathType Leaf)) {
    throw "The records file '$LiteralPath' does not exist. Run the generator first (see data/README.md)."
}

$filePath = Convert-Path -LiteralPath $LiteralPath

$header = (Get-Content -LiteralPath $filePath -TotalCount 1).TrimStart([char] 0xFEFF).Split(',')
$missingColumns = $requiredColumns.Where({ $_ -notin $header })
if ($missingColumns.Count -gt 0) {
    throw "'$filePath' has no $($missingColumns -join ', ') column. Run the generator again to make a file in the current format."
}

$subscriptionName = az account show --subscription $SubscriptionId --query name --output tsv
if ($LASTEXITCODE -ne 0) {
    throw "Could not read the subscription '$SubscriptionId'. Run az login, and check that you can use the subscription."
}

Write-Host "Subscription '$($subscriptionName.Trim())'."

$localMd5 = Get-ContentMd5 -FilePath $filePath

$blobArguments = @(
    '--subscription', $SubscriptionId,
    '--account-name', $StorageAccountName,
    '--container-name', $ContainerName,
    '--name', $blobName,
    '--auth-mode', 'login'
)

# A missing blob is an expected answer, so its error output is not shown.
$remoteMd5 = az storage blob show @blobArguments --query 'properties.contentSettings.contentMd5' --output tsv 2>$null
$blobExists = $LASTEXITCODE -eq 0
$global:LASTEXITCODE = 0

$blobPath = "$StorageAccountName/$ContainerName/$blobName"

if ($blobExists -and $remoteMd5 -and $remoteMd5.Trim() -eq $localMd5) {
    Write-Host "'$blobPath' has the same content as '$filePath'; left unchanged. The app was not restarted."
    return
}

$uploaded = $false
$action = if ($blobExists) { "Overwrite with '$filePath'" } else { "Upload '$filePath'" }
if ($PSCmdlet.ShouldProcess($blobPath, $action)) {
    $uploadArguments = @('storage', 'blob', 'upload') + $blobArguments + @(
        '--file', $filePath,
        '--overwrite',
        '--content-type', 'text/csv; charset=utf-8',
        '--content-md5', $localMd5,
        '--no-progress',
        '--output', 'none'
    )
    $null = az @uploadArguments
    if ($LASTEXITCODE -ne 0) {
        throw "Uploading '$filePath' to '$blobPath' failed. Check that you have Storage Blob Data Contributor on '$StorageAccountName'."
    }

    $uploaded = $true
    Write-Host "Uploaded '$filePath' to '$blobPath'."
}

if (-not $HotlineAppName) {
    if ($uploaded) {
        Write-Warning 'The Workshop API reads its records only when it starts. Restart the North Pole Hotline web app to serve the new file.'
    }

    return
}

# Restart only after an upload. Under -WhatIf, ShouldProcess shows the restart and returns false.
if (($uploaded -or $WhatIfPreference) -and
    $PSCmdlet.ShouldProcess($HotlineAppName, 'Restart the web app, which clears its scenario state')) {
    $null = az webapp restart --subscription $SubscriptionId --resource-group $ResourceGroupName --name $HotlineAppName --output none
    if ($LASTEXITCODE -ne 0) {
        throw "Restarting '$HotlineAppName' failed. Restart it in the portal, or run az webapp restart."
    }

    Write-Host "Restarted '$HotlineAppName'. Check GET /api/status: workshop.isLoaded must be true."
}
