# Scripts — CrusaderDETweaker

Development and release automation scripts. Building never writes into the game folder;
`deploy.ps1` is the only script that installs plugin files there, and none of them touch
`BepInEx\config` except the explicit config tools (`backup_` / `reset_` / `restore_configs.ps1`).

---

## Shipping: `ship.ps1` ⭐

**The one end-to-end ship path.** Named stages, each idempotent, each verifying its own result,
each re-runnable alone with `-Stage`.

```powershell
.\scripts\ship.ps1                                        # full DRY RUN (default)
.\scripts\ship.ps1 -Version 2.6.6 -Publish                # the real ship
.\scripts\ship.ps1 -Stage preflight,build,package         # local stages only
.\scripts\ship.ps1 -Stage workshop -Version 2.6.6 -Publish  # redo one stage
```

| Stage | Kind | Does | Verified by |
|-------|------|------|-------------|
| `preflight` | local | clean tree; the shipped README.txt generates and names the version; `-Version` = `PluginInfo.cs` = `info.json`; CHANGELOG entry exists; tag `v<ver>` not on origin/github (or already at HEAD); tools present; Workshop description <= 8000 chars and names the version; Workshop title starts with `[SE] ` | the checks |
| `build` | local | Release rebuild into `dist\stage\<ver>\build\` | payload whitelist + DLL AssemblyVersion/FileVersion + info.json = version |
| `package` | local | `dist\stage\<ver>\Crusader DE Tweaker.zip`; with `-Publish` also copied (+ BBCode txt) to `D:\Game Mods\Stronghold\Crusader DE Tweaker` | zip entry list = whitelist |
| `tag` | public | annotated `v<ver>` at HEAD, pushed to `origin` (GitLab) and `github` | `git ls-remote` on both = HEAD |
| `github` | public | `gh release create` with the zip | `gh release view` asset size |
| `gitlab` | public | `glab release create` with the zip | `glab release view` |
| `workshop` | public | stage (`workshop\steam-preview.png` + built plugin) -> `SHCDESE.WorkshopPackager.exe` (.map, local) -> `shcde-workshop-uploader.exe -u` item 3726034964 with `-z workshop\workshop-description.txt` and `-k "[SE] Unit Stat Editor"` | `Steam\logs\workshop_log.txt` "Uploaded new content" + Web API `file_size` = .map size and `title` = the title sent |
| `nexus` | public | `nexus\Publish-NexusMod.ps1` (mod 38) | script completes; receipt |
| `deploy` | local | `deploy.ps1` from the packaged tree, LAST | deploy.ps1 hash check |

- **Dry run is the default.** Without `-Publish` the local stages build and package into `dist\` only;
  every public stage, the release-folder copy and the game-folder deploy print what they would do.
- `-Publish` requires `-Version <x.y.z>` equal to `PluginInfo.PLUGIN_VERSION`.
- Idempotent: a stage whose result already exists reports `SKIP` (receipts for Workshop / Nexus live in
  `dist\receipts\<ver>\`; `-Force` redoes them).
- Tool paths (`-PackagerExe`, `-UploaderExe`, `-SteamDir`), repos and IDs are parameters with defaults.
- Before shipping: bump `PluginInfo.cs` + `info.json`, add the CHANGELOG entry, and update the first
  line (and version block) of `workshop\workshop-description.txt`. Nexus's mod description is not
  API-editable; refresh it by hand. After a Workshop upload, restart Steam fully before testing.
- **Workshop title: `[SE] <name>`.** Every Script Extender mod on the SHCDE Workshop is titled that way
  (checked 2026-10-12: all 13 found, by five authors). The title lives in `$script:DefaultWorkshopTitle`
  (`_release_common.ps1`, `[SE] Unit Stat Editor`); the workshop stage and `workshop_description.ps1` send it
  with every upload, refuse one without the `[SE] ` prefix and verify the live title.
- **Uploader: `shcde-workshop-uploader.exe`** (`repos\shcde-workshop-uploader`, same flags as
  `pdengine.steamugc.tool.exe`). pdengine 1.0.2 prints the current and new title through console markup,
  so any `[SE]` title makes it throw "Could not find color or style 'SE'" and hang, on every update of an
  item already titled `[SE] ...` too. Do not go back to it.

### `workshop_description.ps1`
Updates only the Steam Workshop description (`workshop\workshop-description.txt`, <= 8000 chars) and title
(`[SE] Unit Stat Editor`) and, with
`-ChangeNoteVersion x.y.z`, posts that CHANGELOG entry as a Steam **Change Note**. Dry run by default; `-Publish`
sends and then verifies the live description and title through the Steam Web API. The Workshop description carries no
changelog: Steam users read changes in the Change Notes tab, which `ship.ps1`'s workshop stage also fills on
every release (`ConvertTo-SteamChangeNote` in `_release_common.ps1`: Markdown -> Steam BBCode).
### `release.ps1`
Local rehearsal: `backup_configs.ps1`, then `ship.ps1 -Stage preflight,build,package`.

---

## Build and deploy

### `build.ps1`
Compiles the plugin with MSBuild (falls back to `dotnet build`) into `bin\<Configuration>\`, a complete
plugin folder (DLL, `Tomlyn.dll`, `info.json`, `Override\`). Stamps the OUTPUT `info.json` with
`PLUGIN_VERSION`; the tracked `info.json` is never rewritten (a mismatch is warned about). Also generates
`README.txt` (`make_readme.ps1`), the user README that ships in every package.

### `make_readme.ps1`
Builds the shipped `README.txt` from `CONFIGURATION_GUIDE.md` (BBCode converted to plain text), the
`CHANGELOG.md` entry of the version ("What's new") and a header (requirements, install / update / uninstall,
config locations, bug-report links, license). Wrapped at 100 columns, CRLF, UTF-8 without BOM, second line
`Version: <x.y.z>`. Never edit a README.txt by hand. `Assert-PluginPayload` (build / package / ship) refuses a
missing or empty README or one naming another version. Standalone: `.\scripts\make_readme.ps1 -ReadmeOutPath dist\README.txt`.

```powershell
.\scripts\build.ps1
.\scripts\build.ps1 -Configuration Debug
.\scripts\build.ps1 -Deploy                      # then deploy.ps1
.\scripts\build.ps1 -ShcdeseDir <extracted SE>\BepInEx\plugins\000shcdese -OutputPath dist\x -Rebuild
```

### `deploy.ps1`
Copies a built plugin folder (default `bin\Release\`) into
`{GamePath}\BepInEx\plugins\CrusaderDETweaker\`. Refuses while the game is running
(`check_game_running.ps1`), backs up every replaced file to `dist\deploy-backups\<timestamp>\`
(outside `plugins\`, so BepInEx never loads a backup), hash-verifies the result, never touches
`BepInEx\config`. It mirrors the build: files in the plugin folder that the build does not ship are moved
into the same backup (never deleted) and listed; the Script Extender's `LobbyModSettings\` state is kept.
`-WhatIf` lists what it would do.

### `package_release.ps1`
Builds a Release from a **clean** tree (refuses a dirty one unless `-AllowDirty`) into
`dist\stage\<ver>\build\`, verifies it (exact file whitelist in `_release_common.ps1`, DLL
AssemblyVersion/FileVersion and info.json = `PLUGIN_VERSION`), zips it with forward-slash entries, and
copies the zip + `NEXUS_DESCRIPTION.txt` / `CONFIGURATION_GUIDE.txt` to the release folder (an older zip
there is renamed `*.zip.bak.v<old>`). `-NoReleaseDirCopy` keeps everything in `dist\`. It never reads
the game's plugin folder (before 2.6.6 it zipped whatever was deployed there).

### `_release_common.ps1`
Shared helpers (dot-sourced): version reads, payload whitelist, zip, CHANGELOG entry parsing.

---

## Config tools (these DO touch `BepInEx\config\CrusaderDETweaker\`)

### `backup_configs.ps1`
Copies all config files and damage matrices to a named backup folder.

```powershell
.\scripts\backup_configs.ps1                  # timestamp name
.\scripts\backup_configs.ps1 -Name "pre-v2.2" # named backup
```

Backs up: `GlobalMultipliers.cfg`, `GameplaySettings.toml`, `Structures.toml`, `Units.toml`, `DamageMatrices\*.csv` (11 files total).

Destination: `{GamePath}\BepInEx\config\CrusaderDETweaker\Backups\<name>\`

### `reset_configs.ps1`
Deletes all live config files so the game regenerates defaults on next launch. Always runs
`backup_configs.ps1` first (aborts if that fails) and asks for confirmation unless `-Force`.

```powershell
.\scripts\reset_configs.ps1            # back up, confirm, delete
.\scripts\reset_configs.ps1 -WhatIf    # show what would happen
.\scripts\reset_configs.ps1 -Force     # back up, delete without the prompt
```

### `restore_configs.ps1`
Restores configs from a previous backup.

```powershell
.\scripts\restore_configs.ps1                  # list available backups
.\scripts\restore_configs.ps1 -Name "pre-v2.2" # restore named backup
```

---

## Game helpers

### `launch_game.ps1`
Launches Stronghold Crusader DE via Steam, forces windowed mode, waits for plugin initialization, then
kills the game. Shared with CrusaderDEHandicap's release pipeline (both mods load in the same session).

### `test_headless.ps1`
Windowless in-game self-test of the INSTALLED Tweaker (`Tests/HeadlessSelfTest*.cs`), run ONLY through the Byzantine
project's shared silent runner: the script delegates to `shcde-byzantine-mod/tools/selftest/run_headless.ps1
-Scenario T1` and never starts the game itself (2026-12-04, shcde-byzantine-mod ISSUES SELFTEST-OWNLAUNCH-01; the
previous version launched the game on its own, outside the runner's WORK_LOG claim, runner and install locks, memory
admission and Saves check of shcde-byzantine-mod CONVENTIONS.md section 10). It refuses when the Byzantine checkout is
missing (`-ByzantineRepo <path>`, default `..\..\shcde-byzantine-mod` from `scripts\`).
The runner writes the Tweaker's test values into its four config files right before the launch (`RunnerLib.ps1`
`Get-TweakerTestEdits`, the values this script used to write: keep them in sync with `Tests/HeadlessSelfTest*.cs`),
passes `-cdt-selftest <run>\cdt-result.txt`, maps the plugin's PASS / FAIL / SKIP and END lines into its verdict and
puts the author's configs back. It tests the installed DLL and never deploys it (installing needs the author's go;
the script warns when the installed DLL differs from `bin\Release`). Evidence: the runner's run folder
(`shcde-byzantine-mod\_work\selftest\run-<stamp>`, or `-EvidenceRoot`): `overall.txt`, `cdt-result.txt`, `LogOutput.log`.
Parameters passed through: `-GamePath`, `-Only <stage>` (T1 `-TweakerOnly`), `-Quick` (T1 `-TweakerQuick`),
`-TimeoutSeconds` (0 = the runner's T1 default), `-WorkLogClaim`, `-EvidenceRoot`, `-DryRun`, `-Detach`.
- Full run (no `-Only`): every stage; 908 s on the D: rig (run-20261204-120854, 2.11.13, SE 2.15.2).
- `-Only economy`: menu / colour / speed-table checks and the economy stages (Stockpile cost, worker
  `GoodYieldMultiplier` with the quarry and mill trips, skirmish starting troops).
- `-Only skirmish` (2.11.14): the full run without the pools, engines and economy stages (unit limit and gameplay
  options, team colours, Speed table and Archer walk, Knight, Apothecary healing, Bedouin heal, lobby MaxCount, the
  Crossbowman guard and the Archer / Crossbowman range phases, then the limits custom skirmish). Its stage time limits
  (each one a hard FAIL) add up to at most about 97 minutes; the real time is not measured yet.
- `-Only engines`: siege engine first-shot distances (game range, the 2.10.0 code, the fix) and the Crossbowman
  EngageRange < AttackRange rungs (GitHub #5). `-Only engage`: the idle-engine phases only.
- `-Only pools`: building limit and sprite pool stages (thousands of units).
- `-Only speed` (2.11.3): the Engineer speed stage (the runner writes Engineer Speed 8 in this mode only).
- `-Quick`: only the unit limit / gameplay options stages.
- `-Only recruit` (Tweaker 2.11.13+) delegates to `tools/selftest/run_t1_recruit.ps1` instead (harness ba2274489): two
  T1 runs, CFG `[Compatibility] GameActionHook = Auto` and then `= Own`, Knight MaxCount 5 (the runner writes both);
  PASS needs both runs OVERALL PASS with identical, non-empty `OUTCOME` lines (`recruit-<stamp>.txt`; exit 0 PASS,
  1 FAIL, 3 REFUSED). Needs `-WorkLogClaim`; no `-Detach` (the wrapper detaches its two runs itself).

### `check_game_running.ps1`
Checks whether Stronghold Crusader DE is currently running. Exit 0 = running, Exit 1 = not.
Used by `deploy.ps1`.

### `test_initialization_order.ps1`
Verifies config system initialization order (BepInEx cfg before TOML, damage matrix before property handlers).

### `check_apishared_capability.ps1`
Offline, no game: checks a built `CrusaderDETweaker.dll` against one APIShared DLL for both soft dependencies, the
recruit gate's GameActionEvents adapter (2.11.12) and the Miller's worker production profile (2.11.14, which it also
builds for factors 3 and 1.25). Reflection only: nothing is registered or written. Run with Windows PowerShell 5.1:
`powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts\check_apishared_capability.ps1 -PluginDir <build dir> -APISharedDll <path>\APIShared.dll`.
Exit 0 when every check passes.

---

### `nexus/`
Nexus Mods upload tooling — see [nexus/README.md](nexus/README.md). Called by `ship.ps1`'s `nexus` stage.
