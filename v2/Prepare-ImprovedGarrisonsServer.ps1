#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $SourceModule,
    [Parameter(Mandatory)][string] $GameRoot,
    [Parameter(Mandatory)][string] $ServerModules,
    [Parameter(Mandatory)][string] $CecilDll,
    [switch] $PrepareInstalled
)

$ErrorActionPreference = 'Stop'
$id = 'ImprovedGarrisons'
$serverBin = 'bin\Win64_Shipping_Server'
$clientBin = 'bin\Win64_Shipping_Client'
$source = (Resolve-Path -LiteralPath $SourceModule).Path
$game = (Resolve-Path -LiteralPath $GameRoot).Path
$modules = (Resolve-Path -LiteralPath $ServerModules).Path
$target = Join-Path $modules $id
if ($modules -eq (Join-Path $game 'Modules') -or
    !(Test-Path -LiteralPath (Join-Path $modules 'DedicatedServer.Windows\SubModule.xml') -PathType Leaf) -or
    ($PrepareInstalled -and $source -ne $target) -or
    (!$PrepareInstalled -and (Test-Path -LiteralPath $target))) {
    throw 'Choose the Improved Garrisons copy in the dedicated server Modules folder.'
}

foreach ($folder in @($modules, (Split-Path -Parent $modules), $source, (Join-Path $source 'bin'), (Join-Path $source $clientBin), (Join-Path $source $serverBin))) {
    if ((Test-Path -LiteralPath $folder) -and (Get-Item -LiteralPath $folder -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw 'Improved Garrisons server preparation needs regular, unlinked directories.'
    }
}
# 4.3.1.0 ships an older server DLL that still calls Bannerlord's two-argument
# party-size API. Its Windows client DLL uses the three-argument 1.5.7 API.
$sourceDll = Join-Path $source "$clientBin\ImprovedGarrisons.dll"
$serverDll = Join-Path $target "$serverBin\ImprovedGarrisons.dll"
$clientHash = '5CB75C0291FFAF95D1D0B01BF6C6BC9DCF73449F817756792E3DF4AB9DCF0564'
$upstreamServerHash = 'C1845966BE591FCF2C35D07BF93348ABB6F50F8D5FF1B512E7FDC0FF8757B122'
$oldPreparedHash = '8657299EE05D33415E46687035EC72A8709D5B352C056B68F7F43321021C8BD8'
$preparedHash = '99F2FD8D67C05F34F91BE5D0B6A7CD1EB37C332C8DC1F7BC4B480BE8AA0306D1'
if ((Get-FileHash -LiteralPath $sourceDll).Hash -ne $clientHash) {
    throw 'Improved Garrisons is not the verified 4.3.1.0 build for Bannerlord 1.5.7.'
}
$installedHash = if (Test-Path -LiteralPath $serverDll) { (Get-FileHash -LiteralPath $serverDll).Hash }
if ($installedHash -and $installedHash -notin @($upstreamServerHash, $oldPreparedHash, $preparedHash)) {
    throw 'Improved Garrisons already has an unrecognized server DLL. Reinstall the original module.'
}
$alreadyPatched = $installedHash -eq $preparedHash

$manifest = New-Object System.Xml.XmlDocument
$manifest.PreserveWhitespace = $true
$manifest.Load((Join-Path $source 'SubModule.xml'))
$sideTags = $manifest.SelectNodes('/Module[Id/@value="ImprovedGarrisons" and Version/@value="v4.3.1.0"]/SubModules/SubModule[DLLName/@value="ImprovedGarrisons.dll" and SubModuleClassType/@value="ImprovedGarrisons.Main"]/Tags/Tag[(@key="DedicatedServerType" and @value="none") or (@key="IsNoRenderModeElement" and @value="false")]')
$ig = $manifest.SelectSingleNode('/Module[Id/@value="ImprovedGarrisons" and Version/@value="v4.3.1.0"]/SubModules/SubModule[DLLName/@value="ImprovedGarrisons.dll" and SubModuleClassType/@value="ImprovedGarrisons.Main"]')
if (!$ig -or ($sideTags.Count -ne 2 -and !(($alreadyPatched -or $installedHash -eq $oldPreparedHash) -and $sideTags.Count -eq 0))) {
    throw 'Unexpected Improved Garrisons manifest.'
}
foreach ($tag in @($sideTags)) { [void]$tag.ParentNode.RemoveChild($tag) }

[xml]$native = Get-Content -LiteralPath (Join-Path $game 'Modules\Native\SubModule.xml') -Raw
if ($native.Module.Version.value -notmatch '^v1\.5\.7(?:\.\d+)?$') {
    throw 'Use matching Bannerlord 1.5.7 game assemblies.'
}
$dependencies = @(
    (Join-Path $game "Modules\SandBox\$clientBin\SandBox.View.dll")
    (Join-Path $game "$clientBin\TaleWorlds.GauntletUI.dll")
    (Join-Path $game "$clientBin\TaleWorlds.TwoDimension.dll")
)
foreach ($dependency in $dependencies) {
    if (!(Test-Path -LiteralPath $dependency -PathType Leaf)) { throw "Missing game assembly: $dependency" }
}
function Write-PatchedAssembly([string] $destination) {
    Add-Type -Path (Resolve-Path -LiteralPath $CecilDll).Path
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($sourceDll)
    try {
        $type = $assembly.MainModule.GetType('ImprovedGarrisons.SaveSystem.SaveSystemManager')
        $method = @($type.Methods | Where-Object Name -eq 'LoadSettlementSaveDataAndGlobalSettings')
        if ($method.Count -ne 1 -or !$method[0].HasBody) { throw 'Unexpected Improved Garrisons save method.' }
        $body = $method[0].Body
        if ($body.ExceptionHandlers.Count -ne 1 -or
            $body.Variables[1].VariableType.FullName -ne 'StoryMode.CampaignStoryMode') {
            throw 'Unexpected Improved Garrisons save method layout.'
        }
        # The pinned method loads settlement and global data before the StoryMode update inquiry.
        # Keep the original leave instruction and catch handler.
        $inquiry = @($body.Instructions | Where-Object { $_.Offset -ge 0x27 -and $_.Offset -lt 0xf4 })
        $leave = @($body.Instructions | Where-Object Offset -eq 0xf4)
        if (!$inquiry.Count -or $leave.Count -ne 1 -or $leave[0].OpCode.Code -ne 'Leave_S') {
            throw 'Unexpected Improved Garrisons update inquiry.'
        }
        foreach ($instruction in $inquiry) {
            $instruction.OpCode = [Mono.Cecil.Cil.OpCodes]::Nop
            $instruction.Operand = $null
        }
        $body.Variables[1].VariableType = $assembly.MainModule.TypeSystem.Object
        $assembly.Write($destination)
    }
    finally { $assembly.Dispose() }
    if ((Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash -ne $preparedHash) {
        throw 'The prepared Improved Garrisons DLL did not match the verified build.'
    }
}

if ($PrepareInstalled) {
    $bin = Join-Path $source $serverBin
    New-Item -ItemType Directory -Path $bin -Force | Out-Null
    # Install support files and DLL before exposing the submodule to the dedicated loader.
    foreach ($dependency in $dependencies) {
        $destination = Join-Path $bin (Split-Path -Leaf $dependency)
        if (Test-Path -LiteralPath $destination) {
            $existing = Get-Item -LiteralPath $destination -Force
            if (($existing.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-FileHash -LiteralPath $destination).Hash -ne (Get-FileHash -LiteralPath $dependency).Hash) {
                throw "A different game assembly already exists: $destination"
            }
        }
        else {
            $temporary = "$destination.$([guid]::NewGuid().ToString('N')).tmp"
            try {
                Copy-Item -LiteralPath $dependency -Destination $temporary
                [IO.File]::Move($temporary, $destination)
            }
            finally {
                if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
            }
        }
    }
    $manifestPath = Join-Path $source 'SubModule.xml'
    foreach ($file in @($sourceDll, $serverDll, $manifestPath)) {
        if ((Test-Path -LiteralPath $file) -and (Get-Item -LiteralPath $file -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Improved Garrisons server preparation cannot replace linked files.'
        }
    }
    if (!$alreadyPatched) {
        $temporary = "$serverDll.$([guid]::NewGuid().ToString('N')).tmp"
        try {
            Write-PatchedAssembly $temporary
            if ($installedHash) { [IO.File]::Replace($temporary, $serverDll, [NullString]::Value) }
            else { [IO.File]::Move($temporary, $serverDll) }
        }
        finally {
            if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
        }
    }
    if ($sideTags.Count -gt 0) {
        $temporary = "$manifestPath.$([guid]::NewGuid().ToString('N')).tmp"
        try {
            $manifest.Save($temporary)
            [IO.File]::Replace($temporary, $manifestPath, [NullString]::Value)
        }
        finally {
            if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
        }
    }
    return
}

# Prepare outside Modules so the manager cannot see a partial module.
$staging = Join-Path (Split-Path -Parent $modules) ('.ig-preparing-' + [guid]::NewGuid().ToString('N'))
$parent = (Resolve-Path -LiteralPath (Split-Path -Parent $modules)).Path
New-Item -ItemType Directory -Path $staging -ErrorAction Stop | Out-Null
try {
    foreach ($item in Get-ChildItem -LiteralPath $source -Force) {
        Copy-Item -LiteralPath $item.FullName -Destination $staging -Recurse
    }
    $manifest.Save((Join-Path $staging 'SubModule.xml'))
    $bin = Join-Path $staging $serverBin
    New-Item -ItemType Directory -Path $bin -Force | Out-Null
    Copy-Item -LiteralPath $dependencies -Destination $bin
    Write-PatchedAssembly (Join-Path $bin 'ImprovedGarrisons.dll')
    if (Test-Path -LiteralPath $target) { throw 'The Improved Garrisons target appeared during preparation.' }
    [IO.Directory]::Move($staging, $target)
} finally {
    if (Test-Path -LiteralPath $staging) {
        $owned = Get-Item -LiteralPath $staging -Force
        if ($owned.Parent.FullName -ne $parent -or $owned.Name -notmatch '^\.ig-preparing-[a-f0-9]{32}$' -or
            ($owned.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected staging directory during cleanup.' }
        Remove-Item -LiteralPath $owned.FullName -Recurse -Force
    }
}
Get-Item -LiteralPath $target
