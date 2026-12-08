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

    -Only <stage> runs one stage (T1 -TweakerOnly): economy, pools, engines, engage, speed (2.11.3+), skirmish (2.11.14+),
    unitpatches (2.12.0+: structure damage, Running, siege projectile damage, host sync; Tests/HeadlessSelfTest.UnitPatches.cs).
    The plugin also knows -cdt-selftest-only unitids and towers (2.11.18, GitLab #10 logs), but the shared runner does not
    pass them yet (run_headless.ps1 -TweakerOnly ValidateSet), so they are not offered here: both run inside the full run
    (the unit id stage after the limits stages, the tower engines inside the pools stage).
    -Quick runs only the unit limit / gameplay options stages (T1 -TweakerQuick).
    -Only recruit (2.11.13+) hands the run to tools/selftest/run_t1_recruit.ps1 (harness ba2274489): two T1 runs with CFG
    [Compatibility] GameActionHook = Auto and then = Own, Knight MaxCount 5 (Tests/HeadlessSelfTest.Recruit.cs); PASS needs
    both runs OVERALL PASS with identical, non-empty OUTCOME lines (recruit-<stamp>.txt). It needs -WorkLogClaim and has no
    -Detach (it detaches its two runs itself).
    Without -Only and -Quick: the full run (measured 908 s on the rig, run-20261204-120854).

.EXAMPLE
    .\scripts\test_headless.ps1 -Only economy -WorkLogClaim "<claim>" -DryRun
.EXAMPLE
    .\scripts\test_headless.ps1 -GamePath <test copy of the game> -Only skirmish -WorkLogClaim "<claim>" -Detach
.EXAMPLE
    .\scripts\test_headless.ps1 -GamePath <test copy of the game> -Only recruit -WorkLogClaim "<claim>"
#>
[CmdletBinding()]
param(
    [string]$GamePath = 'C:\Program Files (x86)\Steam\steamapps\common\Stronghold Crusader Definitive Edition',
    [ValidateSet('', 'economy', 'pools', 'engines', 'engage', 'speed', 'recruit', 'skirmish', 'unitpatches')][string]$Only = '',
    [switch]$Quick,
    [ValidateRange(0, 3690)][int]$TimeoutSeconds = 0,   # 0: the runner's T1 default for the stage
    [string]$WorkLogClaim = '',
    [string]$EvidenceRoot = '',
    [string]$ByzantineRepo = (Join-Path $PSScriptRoot '..\..\shcde-byzantine-mod'),
    [switch]$DryRun,
    [switch]$Detach
)
$ErrorActionPreference = 'Stop'

$recruit = $Only -eq 'recruit'
if ($Only -and $Quick) { throw '-Only and -Quick exclude each other.' }
if ($recruit -and $Detach) { throw '-Only recruit has no -Detach: run_t1_recruit.ps1 detaches its two runs itself.' }
if ($recruit -and -not $WorkLogClaim) { throw '-Only recruit needs -WorkLogClaim (run_t1_recruit.ps1 requires it).' }

$runnerName = if ($recruit) { 'run_t1_recruit.ps1' } else { 'run_headless.ps1' }
$runner = Join-Path ([IO.Path]::GetFullPath($ByzantineRepo)) (Join-Path 'tools\selftest' $runnerName)
if (-not (Test-Path -LiteralPath $runner -PathType Leaf)) {
    throw ("The shared self-test runner was not found: $runner. This script only delegates to shcde-byzantine-mod " +
           "tools/selftest/$runnerName (pass -ByzantineRepo <path>); it never starts the game itself.")
}

# Information only: the runner tests the installed DLL, which may differ from this checkout's Release build.
$installed = Join-Path $GamePath 'BepInEx\plugins\CrusaderDETweaker\CrusaderDETweaker.dll'
$built = Join-Path (Split-Path -Parent $PSScriptRoot) 'bin\Release\CrusaderDETweaker.dll'
if ((Test-Path -LiteralPath $installed) -and (Test-Path -LiteralPath $built) -and
    (Get-FileHash -LiteralPath $built).Hash -ne (Get-FileHash -LiteralPath $installed).Hash) {
    Write-Warning "The installed CrusaderDETweaker.dll differs from bin\Release; the runner tests the installed one."
}

$arguments = @('-NoProfile', '-NonInteractive', '-File', $runner, '-GamePath', ([IO.Path]::GetFullPath($GamePath)))
if (-not $recruit) {
    $arguments += @('-Scenario', 'T1')
    if ($Only) { $arguments += @('-TweakerOnly', $Only) }
    if ($Quick) { $arguments += '-TweakerQuick' }
}
if ($TimeoutSeconds -gt 0) { $arguments += @('-TimeoutSeconds', [string]$TimeoutSeconds) }
if ($WorkLogClaim) { $arguments += @('-WorkLogClaim', $WorkLogClaim) }
if ($EvidenceRoot) { $arguments += @('-EvidenceRoot', $EvidenceRoot) }
if ($DryRun) { $arguments += '-DryRun' }
if ($Detach) { $arguments += '-Detach' }
Write-Host ('Delegating to the shared runner: pwsh ' + ($arguments -join ' '))
& pwsh @arguments
exit $LASTEXITCODE
