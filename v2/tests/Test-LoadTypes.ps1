#requires -Version 7
# Loads the built server module and its network part next to a real server, without starting it, and
# reads every type. Shows when a Coop or game update moved something the module needs.
param(
    [Parameter(Mandatory)][string] $Dll,
    # The dedicated server's engine folder.
    [Parameter(Mandatory)][string] $Engine
)
$ErrorActionPreference = 'Stop'
$folders = (Join-Path $Engine 'Modules\Coop\bin\Win64_Shipping_Server'), (Join-Path $Engine 'bin\Win64_Shipping_Server')
$context = [Runtime.Loader.AssemblyLoadContext]::new('module')
$context.add_Resolving({
    param($from, $name)
    foreach ($folder in $folders) {
        $file = Join-Path $folder "$($name.Name).dll"
        if (Test-Path -LiteralPath $file) { return $from.LoadFromAssemblyPath($file) }
    }
})
$module = $context.LoadFromAssemblyPath((Resolve-Path -LiteralPath $Dll).Path)
$common = $context.LoadFromAssemblyPath((Join-Path $folders[0] 'Common.dll'))
# The same choice GarrisonNetworkLoader makes in the game.
$api = -not $common.GetType('Common.Messaging.IMessage', $false)
$name = $api ? 'CoodszCoopCompat.Network.CoopApi.dll' : 'CoodszCoopCompat.Network.dll'
$stream = $module.GetManifestResourceStream($name)
if (!$stream) { throw "$name is not in the module. Build with the Coop API folders for this Coop." }
$network = $context.LoadFromStream($stream)
foreach ($assembly in $module, $network) {
    try { "$($assembly.GetName().Name): $($assembly.GetTypes().Count) types load" }
    catch [Reflection.ReflectionTypeLoadException] { $_.Exception.LoaderExceptions.Message | Sort-Object -Unique; throw "types of $($assembly.GetName().Name) do not load" }
}
# Compiling every method also resolves the members it calls.
$bad = foreach ($type in $network.GetTypes()) {
    if ($type.ContainsGenericParameters) { continue }
    foreach ($method in $type.GetMethods('Public,NonPublic,Static,Instance,DeclaredOnly')) {
        if ($method.IsAbstract -or $method.ContainsGenericParameters) { continue }
        try { [Runtime.CompilerServices.RuntimeHelpers]::PrepareMethod($method.MethodHandle) } catch { "$($type.Name).$($method.Name): $($_.Exception.GetBaseException().Message)" }
    }
}
if ($bad) { $bad; throw 'some methods do not fit this Coop' }
"OK, $name fits this server"
