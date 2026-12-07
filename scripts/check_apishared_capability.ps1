# scripts/check_apishared_capability.ps1
#
# PURPOSE: Offline check of the plugin's two APIShared soft dependencies against one APIShared build, without the game:
#   - the recruit gate's GameActionEvents adapter (APISharedGameActionAdapter.CheckCapability, 2.11.12)
#   - the Miller's worker production profile (APISharedMillerOutput.CheckCapability and ProbeProfile, 2.11.14): binds
#     every member and builds the profile the plugin would hand over for factors 3 and 1.25, without registering.
#   Reflection only: nothing is registered, hooked or written. Run with Windows PowerShell 5.1 (.NET Framework), e.g.
#     powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\check_apishared_capability.ps1 `
#       -PluginDir bin\Release\net481 -APISharedDll <game>\BepInEx\plugins\APIShared_Serp\APIShared.dll
#   Exit 0 when every check passes.
#
param(
    [Parameter(Mandatory = $true)][string]$PluginDir,
    [Parameter(Mandatory = $true)][string]$APISharedDll,
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Stronghold Crusader Definitive Edition'
)
$ErrorActionPreference = 'Stop'
$PluginDir = (Resolve-Path $PluginDir).Path
$APISharedDll = (Resolve-Path $APISharedDll).Path
$searchDirs = @(
    $PluginDir,
    (Split-Path $APISharedDll -Parent),
    (Join-Path $GameDir 'BepInEx\core'),
    (Join-Path $GameDir 'BepInEx\plugins\000shcdese'),
    (Join-Path $GameDir 'Stronghold Crusader Definitive Edition_Data\Managed')
)
$resolver = [ResolveEventHandler]{
    param($sender, $e)
    $name = (New-Object System.Reflection.AssemblyName($e.Name)).Name
    foreach ($d in $searchDirs) {
        $p = Join-Path $d ($name + '.dll')
        if (Test-Path $p) { return [System.Reflection.Assembly]::LoadFrom($p) }
    }
    return $null
}.GetNewClosure()
[AppDomain]::CurrentDomain.add_AssemblyResolve($resolver)

$flags = [System.Reflection.BindingFlags]'Static,NonPublic,Public'
$cdt = [System.Reflection.Assembly]::LoadFrom((Join-Path $PluginDir 'CrusaderDETweaker.dll'))
$api = [System.Reflection.Assembly]::LoadFrom($APISharedDll)
$ver = ($api.GetCustomAttributes($false) | Where-Object { $_.GetType().Name -eq 'AssemblyInformationalVersionAttribute' } | Select-Object -First 1).InformationalVersion
$fail = 0

$gate = $cdt.GetType('CrusaderDETweaker.Config.BepInEx.Systems.Handlers.APISharedGameActionAdapter')
$a = @($api, $null)
$ok = $gate.GetMethod('CheckCapability', $flags).Invoke($null, $a)
Write-Output ("APIShared {0}: recruit gate (GameActionEvents) capable={1} missing='{2}'" -f $ver, $ok, $a[1])
if (-not $ok) { $fail++ }

$miller = $cdt.GetType('CrusaderDETweaker.Config.Core.APISharedMillerOutput')
$a = @($api, $null)
$ok = $miller.GetMethod('CheckCapability', $flags).Invoke($null, $a)
Write-Output ("APIShared {0}: Miller worker production capable={1} missing='{2}'" -f $ver, $ok, $a[1])
if (-not $ok) { $fail++ }
foreach ($factor in @([decimal]3, [decimal]1.25)) {
    $a = @($api, $factor, $null)
    $ok = $miller.GetMethod('ProbeProfile', $flags).Invoke($null, $a)
    Write-Output ("APIShared {0}: Miller profile x {1}: built={2} ({3})" -f $ver, $factor, $ok, $a[2])
    if (-not $ok) { $fail++ }
}
if ($fail -gt 0) { Write-Output "RESULT: $fail check(s) failed"; exit 1 }
Write-Output 'RESULT: all checks passed'
exit 0
