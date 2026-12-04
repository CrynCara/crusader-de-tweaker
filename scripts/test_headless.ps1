<#
.SYNOPSIS
    Windowless in-game self-test of the installed Crusader DE Tweaker (Tests/HeadlessSelfTest.cs), run ONLY through the
    Byzantine project's shared silent runner (shcde-byzantine-mod tools/selftest/run_headless.ps1 -Scenario T1).

.DESCRIPTION
    Since 2026-12-04 (ISSUES SELFTEST-OWNLAUNCH-01 in shcde-byzantine-mod) this script no longer starts the game. The
    previous version launched it itself (private desktop and config restore, but no WORK_LOG claim, no runner or install
    lock, no memory admission or kill floors, no Saves check), outside the shared runner that every SHCDE self-test on
    this PC must go through (shcde-byzantine-mod CONVENTIONS.md section 10). It now hands the run to run_headless.ps1
    -Scenario T1 (harness 0.1.66 or later), which:
      - takes the WORK_LOG claim, the runner lock (one run per PC) and the install lock, checks memory and disk first;
      - writes the Tweaker's test values into its four config files right before the launch (RunnerLib.ps1
        Get-TweakerTestEdits: the values this script used to write; keep them in sync with Tests/HeadlessSelfTest*.cs);
      - starts the game in -batchmode on a never-activated private desktop inside a kill-on-close job with a memory cap,
        passes -cdt-selftest <run>\cdt-result.txt (plus -cdt-selftest-only <stage> / -cdt-selftest-quick);
      - maps the plugin's PASS / FAIL / SKIP lines and END line into its verdict and puts the author's configs back.
    The runner tests the INSTALLED Tweaker; it never deploys it (installing needs the author's go: scripts\deploy.ps1 on
    the author's PC, or a test copy installed by receipt on the D: rig).
    Evidence: the runner's run folder (shcde-byzantine-mod\_work\selftest\run-<stamp>, or -EvidenceRoot):
    overall.txt, cdt-result.txt, LogOutput.log, unity.log, runner.log.

    -Only <stage> runs one stage (T1 -TweakerOnly): economy, pools, engines, engage, speed (2.11.3+), skirmish (2.11.14+).
    -Quick runs only the unit limit / gameplay options stages (T1 -TweakerQuick).
    -Only recruit is refused: the recruit gate stage (Tests/HeadlessSelfTest.Recruit.cs) needs two launches, CFG
    [Compatibility] GameActionHook = Auto and then = Own, with Knight MaxCount 5, and T1 has no such mode yet.
    Without -Only and -Quick: the full run (measured 908 s on the rig, run-20261204-120854).

.EXAMPLE
    .\scripts\test_headless.ps1 -Only economy -WorkLogClaim "<claim>" -DryRun
.EXAMPLE
    .\scripts\test_headless.ps1 -GamePath D:\SHCDE-rig\game -Only skirmish -WorkLogClaim "<claim>" -Detach
#>
[CmdletBinding()]
param(
    [string]$GamePath = 'C:\Program Files (x86)\Steam\steamapps\common\Stronghold Crusader Definitive Edition',
    [ValidateSet('', 'economy', 'pools', 'engines', 'engage', 'speed', 'recruit', 'skirmish')][string]$Only = '',
    [switch]$Quick,
    [ValidateRange(0, 3690)][int]$TimeoutSeconds = 0,   # 0: the runner's T1 default for the stage
    [string]$WorkLogClaim = '',
    [string]$EvidenceRoot = '',
    [string]$ByzantineRepo = (Join-Path $PSScriptRoot '..\..\shcde-byzantine-mod'),
    [switch]$DryRun,
    [switch]$Detach
)
$ErrorActionPreference = 'Stop'

if ($Only -eq 'recruit') {
    throw ('-Only recruit has no shared-runner mode yet: it needs two launches (CFG [Compatibility] GameActionHook = Auto, then = Own) ' +
           'with Knight MaxCount 5. Its old direct game launch broke shcde-byzantine-mod CONVENTIONS.md section 10 and was removed ' +
           '(ISSUES SELFTEST-OWNLAUNCH-01); ask the runner owner to add it to run_headless.ps1 -Scenario T1.')
}
if ($Only -and $Quick) { throw '-Only and -Quick exclude each other.' }

$runner = Join-Path ([IO.Path]::GetFullPath($ByzantineRepo)) 'tools\selftest\run_headless.ps1'
if (-not (Test-Path -LiteralPath $runner -PathType Leaf)) {
    throw ("The shared self-test runner was not found: $runner. This script only delegates to shcde-byzantine-mod " +
           "tools/selftest/run_headless.ps1 -Scenario T1 (pass -ByzantineRepo <path>); it never starts the game itself.")
}

# Information only: the runner tests the installed DLL, which may differ from this checkout's Release build.
$installed = Join-Path $GamePath 'BepInEx\plugins\CrusaderDETweaker\CrusaderDETweaker.dll'
$built = Join-Path (Split-Path -Parent $PSScriptRoot) 'bin\Release\CrusaderDETweaker.dll'
if ((Test-Path -LiteralPath $installed) -and (Test-Path -LiteralPath $built) -and
    (Get-FileHash -LiteralPath $built).Hash -ne (Get-FileHash -LiteralPath $installed).Hash) {
    Write-Warning "The installed CrusaderDETweaker.dll differs from bin\Release; the runner tests the installed one."
}

$arguments = @('-NoProfile', '-NonInteractive', '-File', $runner, '-Scenario', 'T1', '-GamePath', ([IO.Path]::GetFullPath($GamePath)))
if ($Only) { $arguments += @('-TweakerOnly', $Only) }
if ($Quick) { $arguments += '-TweakerQuick' }
if ($TimeoutSeconds -gt 0) { $arguments += @('-TimeoutSeconds', [string]$TimeoutSeconds) }
if ($WorkLogClaim) { $arguments += @('-WorkLogClaim', $WorkLogClaim) }
if ($EvidenceRoot) { $arguments += @('-EvidenceRoot', $EvidenceRoot) }
if ($DryRun) { $arguments += '-DryRun' }
if ($Detach) { $arguments += '-Detach' }
Write-Host ('Delegating to the shared runner: pwsh ' + ($arguments -join ' '))
& pwsh @arguments
exit $LASTEXITCODE
