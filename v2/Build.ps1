#requires -Version 5.1
# Builds the client and the server module and packs them into artifacts\ImprovedGarrisonsCoopCompat.zip.
[CmdletBinding()]
param(
    # A Bannerlord 1.5.7 folder.
    [Parameter(Mandatory)][string] $GameRoot,
    # The bin\Win64_Shipping_Client folder of the released Coop client module.
    [Parameter(Mandatory)][string] $ClientCoopBin,
    # The folder of the official dedicated server. It holds the engine folder.
    [Parameter(Mandatory)][string] $ServerRoot,
    # Optional, both or none: the client and server Coop bin folders of a Coop build with the
    # Coop API (they hold Coop.Api.dll). Each module then also carries the network part for that Coop.
    [string] $ClientCoopApiBin = '',
    [string] $ServerCoopApiBin = ''
)

$ErrorActionPreference = 'Stop'
if ([bool]$ClientCoopApiBin -ne [bool]$ServerCoopApiBin) { throw 'Pass both Coop API folders or none.' }
$out = Join-Path $PSScriptRoot 'artifacts'
$pack = Join-Path $out 'pack'
$zip = Join-Path $out 'ImprovedGarrisonsCoopCompat.zip'
# Start from an empty folder, so a file an earlier build left there can never ship.
foreach ($old in $pack, $zip) { if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force } }

foreach ($side in 'Client', 'Server') {
    $client = $side -eq 'Client'
    $gameBin = if ($client) { Join-Path $GameRoot 'bin\Win64_Shipping_Client' } else { Join-Path $ServerRoot 'engine\bin\Win64_Shipping_Server' }
    $coopBin = if ($client) { $ClientCoopBin } else { Join-Path $ServerRoot 'engine\Modules\Coop\bin\Win64_Shipping_Server' }
    $apiBin = if ($client) { $ClientCoopApiBin } else { $ServerCoopApiBin }
    foreach ($file in (Join-Path $gameBin 'TaleWorlds.Core.dll'), (Join-Path $coopBin 'Common.dll')) {
        if (!(Test-Path -LiteralPath $file)) { throw "$side build: not found: $file" }
    }
    if ($apiBin -and !(Test-Path -LiteralPath (Join-Path $apiBin 'Coop.Api.dll'))) { throw "$side build: no Coop.Api.dll in $apiBin" }

    $built = Join-Path $PSScriptRoot "src\bin\module-$side"
    & dotnet build (Join-Path $PSScriptRoot 'src\CoodszCoopCompat.csproj') -c Release "-p:CompatSide=$side" "-p:GameBin=$gameBin" "-p:CoopBin=$coopBin" "-p:CoopApiBin=$apiBin" -o $built
    if ($LASTEXITCODE -ne 0) { throw "The $side build failed." }

    [xml]$manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot "src\$side.SubModule.xml") -Raw
    $module = Join-Path $pack $manifest.Module.Id.value
    $bin = Join-Path $module "bin\Win64_Shipping_$side"
    New-Item -ItemType Directory -Path $bin -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $built 'CoodszCoopCompat.dll') -Destination $bin
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "src\$side.SubModule.xml") -Destination (Join-Path $module 'SubModule.xml')
    foreach ($file in 'README.md', 'LICENSE') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $module }
    if (!$client) {
        # The server looks for Harmony beside the module when it reads the module's types.
        Copy-Item -LiteralPath (Join-Path $coopBin '0Harmony.dll') -Destination $bin
        foreach ($file in 'Harmony-LICENSE.txt', 'Prepare-ImprovedGarrisonsServer.ps1') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $module }
    }
}

# Windows' own tar writes / in zip entry names. Compress-Archive on Windows PowerShell 5 writes \.
& "$env:SystemRoot\System32\tar.exe" -a -c -f $zip -C $pack (Get-ChildItem -LiteralPath $pack).Name
if ($LASTEXITCODE -ne 0) { throw 'Making the zip failed.' }
Write-Host "Done. $zip"
