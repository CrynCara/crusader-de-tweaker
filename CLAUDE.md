# CLAUDE.md - AI Agent Reference

> **Purpose**: Primary reference for AI coding agents working on this codebase.
> **Last Updated**: December 2026 (2.12.0 unit patches: structure damage, Running, siege projectile damage)

---

## Quick Start (30 Seconds)

1. **Build**: `.\scripts\build.ps1` (to `bin\Release\`; never writes the game folder), then `.\scripts\deploy.ps1` with the game closed
2. **Test**: `.\scripts\launch_game.ps1` → Check BepInEx console for test output
3. **Pattern**: PropertyHandler for properties, Template Method pattern
4. **Config**: Three tiers - TOML (per-entity stats) → CSV (per-matchup damage) → BepInEx (real-time multipliers)

---

## Project Overview

**Crusader DE Tweaker** - BepInEx 5 plugin for Stronghold Crusader: Definitive Edition. Modifies unit/structure properties via configuration files using SHCDE-SE API.

| Technology | Purpose |
|------------|---------|
| C# .NET 4.8.1 | Plugin language |
| BepInEx 5 | Plugin framework |
| SHCDE-SE | Game API access |
| Tomlyn 0.19.0 | TOML parsing |

---

## Critical Rules

### DO
- **Check the Script Extender version at the start of every task** (bug triage, tests, replies, ships): installed
  `<game>\BepInEx\plugins\000shcdese\info.json` `Version` vs the latest release
  (`https://gitlab.com/api/v4/projects/74440776/releases?per_page=1`). Say when it is behind; findings and test
  results from an older SE must be re-checked on the latest. A self-test run's `overall.txt` (shared runner) names the SE
  it ran on (AbiCheck and LibraryLoaded lines). Installing a new SE into the shared game folder needs the owner's go.
- Keep the SE floor true: `Plugin.cs` `BepInDependency("000shcdese", "2.14.0")` + `info.json` MinimumVersion (and the guide,
  NEXUS_DESCRIPTION, workshop text, make_readme.ps1). Raise it when the code starts using a newer SE member: list the SE
  types / fields / methods the built DLL references (Mono.Cecil from BepInEx\core) and diff them against the SE release
  DLLs (GitLab package SHCDESE.zip per tag). 2.14.0 because of GameUnit.r_IsKilledByProjectile (new) and
  r_ControllableForPlayerId (byte -> UInt16); SE 2.13.1 threw MissingFieldException in ApothecaryHealing (2026-10-12).
- Use PropertyHandler system for properties
- Follow Template Method pattern for handlers
- Add AI dev comments at top of every .cs file
- Test in-game after changes
- Keep solutions simple

### DO NOT
- Call `Plugin.UnitApi` directly (use PropertyHandler)
- Add complex lookup tables or ML systems
- Skip error handling
- Change Plugin GUID, or bump the version anywhere but `PluginInfo.cs` + `info.json` (kept equal; preflight checks)
- Write a user config with `File.WriteAllText`: use `Config/Core/AtomicFileWriter` (via `ConfigFileHelper.WriteConfigFile` / `CsvHelper.WriteMatrix`)
- Write a game-table value (unit / building stats, matrices, template multipliers) outside `ConfigLoader.ReapplyTemplateConfigs`, or without reporting it to `TemplateBaseline.BeforeWrite` first: SE resets the tables on every map unload and the re-apply must be idempotent (v2.6.8)
- **Write game state or touch `GameGlobalsManager` during `LibraryLoaded` / `ConfigManager.Initialize()`** — that causes a native ACCESS_VIOLATION crash. No game session exists yet. See "Initialization Flow" for what IS safe there (API *reads* during TOML generation are, and are relied on).

---

## Directory Structure

```
PluginInfo.cs                # Single source of truth: GUID / name / version
Plugin.cs                    # BepInEx entry point
Config/
├── ConfigManager.cs         # Orchestrates the 4 IConfigSystems
├── Core/                    # IConfigSystem, AtomicFileWriter, StableTracking, TemplateBaseline, UnitTransitionDispatcher,
│                            #   GameCode (native pattern lookup), GoodYield, SkirmishStartingTroops
├── Sync/                    # Multiplayer host config sync: ConfigSyncCodec (pure), ConfigSyncManager, ConfigSyncLobbySettings
├── BepInEx/                 # Real-time multipliers (event hooks, no restart)
│   ├── Core/                # BepInExConfigHelper, ConfigSystemInitializer, IBepInExConfigSystem
│   ├── BepInExConfigManager.cs
│   └── Systems/             # UnitMultipliers, StructureMultipliers, WallCost, FireAndHealMultipliers
│       └── Handlers/        # Damage/health hooks, Unit+Building cap handlers, MakeTroopRecruitHook
├── DamageMatrix/            # CSV damage matrices — the live per-matchup damage tier
│   ├── Core/                # CsvHelper, MatrixLoader, MatrixGenerator, MatrixApplicationLoop,
│   │                        #   MatrixPaths, UnitMatrixHelper, BuildingMatrixHelper, ProjectileApiHelper
│   ├── Melee/ Ranged/ EunuchAoe/ Ballista/ UnitFireDamage/ BedouinHeal/ BuildingFireDamage/ SiegeProjectile/
│   ├── DamageMatrixManager.cs      # GenerateDefaults() + LoadAll() for all 8 matrices
│   └── DamageMatrixConfigSystem.cs
└── Toml/                    # TOML property system
    ├── ConfigGenerator.cs   # Writes/migrates the TOML files (reads live API values)
    ├── ConfigLoader.cs      # Applies TOML + registers the session hooks
    ├── ConfigPaths.cs
    ├── Core/
    │   ├── Handlers/        # PropertyHandler, PropertyRegistry, EntityProcessor
    │   ├── Helpers/         # ConfigFileHelper, ConfigFileHeaderWriter, ErrorHandlingHelper, TypeConverter
    │   └── Logging/         # ErrorLogging
    ├── Systems/             # BaseConfigSystem + Global/Unit/StructureConfigSystem
    ├── Units/Properties/
    └── Structures/Properties/
Data/                        # UnitCategories, StructureCategories, StructureTypeHelpers, ProjectileType
Tests/                       # CoreTestRunner + PropertyHandler/PropertyRegistry/EntityProcessor/CsvHelper/TemplateBaseline/ConfigSync suites
Override/                    # Shipped plugin-folder assets (SE mod-menu sprite, lobby tab XAML)
workshop/                    # Steam Workshop preview + description (ship.ps1 workshop stage)
scripts/                     # build / deploy / package_release / ship (see scripts/README.md)
```

---

## Configuration System

### Three-Tier Priority

```
Game Defaults → TOML Properties → CSV Damage Matrices → BepInEx Multipliers
```

| Tier | Files | Purpose | Restart? |
|------|-------|---------|----------|
| **TOML** | `*_Units.toml`, `*_Structures.toml`, `*_GameplaySettings.toml` | Per-entity stats + gameplay globals | Yes |
| **CSV** | `DamageMatrices\*.csv` (8 files) | The **only** per-matchup damage/heal tier | Yes |
| **BepInEx** | `CrusaderDETweaker_GlobalMultipliers.cfg` | Global multipliers scaling on top, at runtime | Yes (read once at launch; nothing re-reads the file, 2.11.10 doc fix) |

### CSV damage matrices (the live damage tier)

Damage is configured **exclusively** through the CSVs — there is no formula/armor-multiplier tier and
no tag system; both were deleted. Eight matrices, all generated by `DamageMatrixManager.GenerateDefaults()`
and applied by `DamageMatrixManager.LoadAll()`:

| Matrix | File | Shape |
|--------|------|-------|
| Melee | `CrusaderDETweaker_MeleeDamage.csv` | unit x unit |
| Ranged | `CrusaderDETweaker_RangedDamage.csv` | unit x projectile type |
| Eunuch AOE | `CrusaderDETweaker_EunuchAoeDamage.csv` | unit x 1 |
| Ballista | `CrusaderDETweaker_BallistaDamage.csv` | unit x ballista attacker |
| Unit fire | `CrusaderDETweaker_UnitFireDamage.csv` | unit x 1 |
| Bedouin heal | `CrusaderDETweaker_BedouinHeal.csv` | unit x 1 |
| Building fire | `CrusaderDETweaker_BuildingFireDamage.csv` | building x 1 |
| Siege projectile | `CrusaderDETweaker_SiegeProjectileDamage.csv` | unit x Mangonel / Catapult / Trebuchet stone (2.12.0; a code patch, see Unit patches) |

**Orientation (all matrices): ROWS (first column) = DEFENDERS, COLUMNS (header row) = ATTACKERS.**
`CsvHelper.WriteCsvHeaderComments` stamps this into every generated file and
`MatrixApplicationLoop.ApplyMatrix` indexes `matrix[row=defender, col=attacker]`.

**Apply rule**: loaders read the CSV values directly (`CsvHelper.ReadMatrix`) and apply **every value >= 0**
to the game. A **negative value (`-1`) means "leave the game's value unchanged"** — it is also what an
unparseable or missing cell falls back to, so corrupt input can never silently zero real damage. There is
no comparison against captured original defaults; that subsystem was deleted.

### Unit ranges: AttackRange / EngageRange (v2.8.0; engage rewritten in 2.9.1)

`Config/Toml/Units/Properties/UnitRangeProperties.cs` + `EngageDistancePatch.cs`.
- AttackRange (ranged types, list mirrors SE's `GetDefaultAttackRangeProjectileType` + arrow users) = map tiles
  through SE `SetUnitAttackRange` (acquisition 0x18E9A0 and fire check 0x19B630, both hooked by SE). Stored by
  SE as signed 16-bit (clamped at 32767 with a warning). **It persists across map loads and is NOT cleared by
  SE's OnUnloadMap reset**; its TemplateBaseline restore is SE's `ResetUnitAttackRange`.
- EngageRange (tiles) = how far an IDLE unit notices an enemy. **Never use SE's `SetEngageRange`** (SE #195,
  SE 2.10.0 - 2.14.0): its walker misses the idle-state compares (idle units kept waking at 400 world units =
  50 tiles, measured 48 in every phase) and its stub clobbered r13-r15 (Crossbowman / Heavy Camel crash).
  `EngageDistancePatch` decodes each unit update from CrusaderDE.dll on disk (Iced), finds every
  `mov reg32, imm32` feeding `cmp word [unit+8FEh], reg16` (+0x8FE = nearest-enemy distance, world units, 8 per
  tile), checks the bytes in memory are unchanged, and rewrites the immediates with RedBird's
  `ManagedAssemblyImmediate<int>` (restore = `ClearOverrides`). All constants of a unit scale by E / D (D = the
  state-0 constant: 400 for most, 432 Horse Archer / Heavy Camel, 680 ballistas). E = EngageRange x 8, else
  D x AttackRange / game AttackRange when AttackRange is set, else D. The `# Default:` is D / 8 (exact).
- Measured 2026-10-08 (selftest-20261008-101052, SE 2.14.0, 30/30 PASS): idle Archer first shot 48 tiles (game), 72 with
  AttackRange 80 alone, 48 with EngageRange 80 alone (AttackRange 54 still limits acquisition), 72 with both;
  Crossbowman 48 -> 72; every shot damaged the target. Crossbowman / Heavy Camel / Arabian Ballista with
  EngageRange 80 run without crashing.
- Siege engines (GitHub #5, `EngineRangePatch.cs`): SE's AttackRange alone never moved where an engine FIRES from. Each
  engine's update checks "dx^2 + dy^2 <= (R + half building size)^2" in state 8 with R = disp8 of `lea eax, [reg + R]`
  (Catapult 75 RVA 0x152C6E, Trebuchet 85 0x153EA7, Mangonel 70 0x155150, Ballista 85 0x1625AE, Arabian Ballista 54
  0x1729EB); 0x18E9A0 range-checks unit targets only. EngineRangePatch rewrites R (RedBird `ManagedAssemblyDisplacement`,
  1..127 tiles) and the Mangonel's 680 look-out (0x154908, register compare). Measured (selftest -Only engines): first shot
  Catapult 75 -> 90 / 70, Trebuchet 85 -> 100, Mangonel 70 -> 85, Ballista 85 -> 100, Arabian Ballista 54 -> 77; the
  2.10.0 code fired at the game range in every case. AI-owned Catapult / Trebuchet use 0x18FC00 (search 73 / 83 tiles,
  straight to state 2): not changed, and an AI Catapult never fired in the editor map. Engines need crew: +0xA0C = 2 (3 for
  the Trebuchet); the test gives Engineers +0x9F4 = 0x10, +0x9F6 = engine id and lets the engine's own scan take them.
  A human Mangonel auto-targets only Engineers and siege engines (0x18F4D0). Self-test: remove units with
  `DeleteUnitSafe`, not `KillUnit` (a killed unit's record is cleared later, wiping a unit spawned into its id).
- Engines that aim on their own (2.11.2): EngageRange = how far the engine aims and shoots by itself, clamped to the
  AttackRange in effect (warning only from the EngageRange setter: the file applies AttackRange first, restores reset
  AttackRange first). Ballista / Arabian Ballista through EngageDistancePatch, where an engine's EngageRange sets EVERY
  constant (they are per-owner look-outs, not state gaps: Arabian Ballista AI 680 at 0x171DAF, human 432 = its 54-tile
  AttackRange at 0x171ED8; scaling 432 by E/680 made 75/75 fire at 45). Mangonel through EngineRangePatch's look-out
  (0x154908). `UnitRanges.ApplyEngageRange` / `ResetEngageRange` feed both. `# Default:` = min(look-out, game AttackRange):
  85 / 54 / 70. Measured (selftest-20261014-220027, `-Only engage`): first shot = min(EngageRange, AttackRange) in all 9 phases.
- InteractRange is not exposed (UI-only; SE squares it in a signed 32-bit int).
- Known limit (document, do not work around): special projectile modes can bypass AttackRange.

### Economy settings (v2.10.0)

- **Stockpile cost** (GitLab #8): `STRUCT_GOODS_YARD` stays in `StructureCategories.NonModable` (matrices, multipliers)
  but is "cost only" (`IsCostOnly`, `TomlNonModable`): its Structures section has just the five costs (`-1 # Default: 0`),
  no Health / housing / MaxCount. The game charges the row like any building: pay function RVA 0xC8A90 (no Stockpile
  exception), called by the build RVA 0x6D580 at 0x6DF40 unless free, affordability RVA 0xCC420. The map editor
  never charges (game type 1, 0xC8ABE), so the self-test switches the game type to 2 for two `CreatePrefab` calls.
  [unverified in game] The game copies the default cost table into the per-map table only once per process (RVA
  0xC33A0, guard byte 0x8F9BE0 is only ever set), so building costs written after the first map (host sync) may
  not reach the per-map table.
- **GoodYieldMultiplier** (GitHub #1, `Config/Core/GoodYield.cs`): 17 worker types call the yield function RVA
  0x18D940 at the end of a work cycle; SE's `OnCalculateBonusYield` Pre scales `GoodAmount` (per-unit remainder in
  thousandths), Post clamps the 16-bit carried count. Never use `SkipOriginalFunction` there (returns 0).
  Two exceptions (2.11.1): the Quarry Grunt's call (0x131C8F) is for the quarry's OX (workplace +0x2C8), so ox yields use
  the Grunt's multiplier (`YieldOwner`), at least 8 (the ox leaves only with >= 8, 0x132A09); the Miller's count is
  overwritten with 1 at the flour pickup (0x138162) and its drop-off adds 1 and zeroes it (0x138290):
  `Config/Core/MillerFlourPatch.cs` NOPs / turns them into `dec` while its multiplier is not 1. APIShared (>= 0.52)
  owns those sites (its `Economy.WorkerProductionOutputs`), so the patch cannot apply; since 2.11.14 (GitLab #30)
  `Config/Core/APISharedMillerOutput.cs` then hands the factor to APIShared `WorkerProductionModifiers` (reflection;
  profile fixed per mission, pushed once per template re-apply only when changed, withdrawn if APIShared could no
  longer start a map) and the yield hook skips the Miller (`GoodYield.ChooseMillerPath`). Every other worker
  decrements its count per delivered good. Self-test: `Tests/HeadlessSelfTest.Production.cs` (the editor map staffs no
  Quarry / Ox Tether, so the test makes the Grunt's load call itself and measures the real ox trip).
- **Skirmish starting troops** (GitHub #2, `Config/Core/SkirmishStartingTroops.cs`): the per-player queue at RVA
  0x382D354 + p * 0x70 (28 slots) that the skirmish start handler RVA 0x94350 rebuilds; written on `OnStartMap` Post
  for custom skirmishes only (canary in unread slot 7 proves the rebuild). Measured in a real headless skirmish (self-test,
  `FRONT_Multiplayer.RestartSkirmishGame`): Archer 3 / Spearman 0 / Knight 2 arrived exactly; control 5 + 7. Never use SE's
  `Get/SetPlayerSkirmishDefaultUnitsAmount` (AIV buffer, `(0x220A + unit) / 4` puts 4 unit types in one slot).

### Team colours (v2.9.0, GameplaySettings `["Team Colors"]`)

`Config/Core/TeamColors.cs`. One `[R, G, B]` / `"#RRGGBB"` / `-1` per lobby colour slot 1..8. Writes managed
arrays only (no native memory, no SE API): the sprite palettes in `spriteLoader` (`defaultColours`,
`lordLadyColours`, `jesterColours` and every array in `gmColors`, recoloured only where the entry still holds
the game's default-palette colour for that slot) and the UI tables `OnScreenText.MPTeamColours` +
`HUD_MPChatMessages.MPTeamColours` (Noesis). Own `BaselineJournal` (restore-then-apply), NOT the template
`TemplateBaseline`. Applied from `ApplyAllGlobalConfigs` (session start) and quietly after every `OnUnloadMap`
Post (menus). Minimap (native `DLL_SetMPRadarColours`) and lobby shield images are out of reach.

### Apothecary healing (v2.10.0, GameplaySettings `["Apothecary Healing"]`, GitLab #4)

`Config/Core/ApothecaryHealing.cs`. Session state, not a template table (no TemplateBaseline): settings come from
`ApplyAllGlobalConfigs` (off when the file is missing or has a syntax error). A heal pass runs on SE
`GameTimeManagerAPI.OnTick` whenever `tick / IntervalTicks` changes; it heals the owner's recruitable units + Lord
within RadiusTiles of each alive, not switched-off STRUCT_HEALER (and, with NeedsWorker, `r_TotalCurrentWorkers > 0`),
in unit id order, writing health, percentage (+0x2D0) and health-bar blocks (+0x34, 16 bits) like the game's Bedouin
heal (RVA 0x17491A). Combat stamps: `OnUnitTakeMeleeDamage` (Pre) and `OnUnitTakeProjectileDamageEx` (Pre), damaged and
attacking unit. MULTIPLAYER: deterministic by construction; `Configure` must never reset stamps or the schedule (it
runs on one client only when the local market spawns). `BedouinHealMultiplier = 0` is allowed (heal 0). Measured
2026-10-08 (selftest-20261008-103828, 47/47 PASS); staffed-apothecary detection is [unverified].
### Unit limit and advanced-options master switches (GameplaySettings, v2.10.0)

- `["Army Size"] UnitLimit` (`Config/Core/UnitLimit.cs`, GitHub #3): writes the int at SE's
  `LocalPlayerUnitLimitVA` (RVA 0x3668E34, game default 3000, 10000 = Extreme troops and the unit table size).
  The game derives the per-player troop limits from it every tick (0xCBD90). Written ONLY from the Post hooks
  (`ApplyAllGlobalConfigs` + `OnPostLoad`): in a Pre phase the skirmish start handler would read > 3000 as Extreme.
  Game value remembered before the first write; `-1` and every `OnUnloadMap` Post put it back.
- Advanced gameplay options (GitLab #1) count only while the mode's master switch is on
  (mode 0x63 skirmish/trails -> AdvancedSkirmishOptions, else AdvancedOptions); the map start resets both.
  `LoadPlayerOptions` raises both whenever a sub-option is true and logs it at Info when it had to.
- `OnPostLoad` (after `EditorDirector.postLoading`) re-applies only these two (`ConfigLoader.ApplyAfterLoad`), plus BuildingLimit.

### Building limit and pools (v2.11.0, GitLab #9 / #10)

- `["Building Limit"] BuildingLimit` (`Config/Core/BuildingLimit.cs`): the 4000 in the human player's placement check
  (RVA 0x90CD0 from DLL_MapAction; "mov eax, 4000" at 0x91BAF, found by pattern, rewritten with RedBird's
  `ManagedAssemblyImmediate`, restore = clear the override). Refusal (message 333 BHELP_TEXT_MAX_LIMIT, 0x91BF4) when
  free records (building manager +0x54 = 4000 - live, recounted every tick at 0xC60F0) < 20, or, only when the game
  mode != 0, 4000 / players - own buildings (manager +4 + 4 * player) < 2. The table itself (4000 records at manager
  +0x5C, allocator 0xB47E0 with 3999 in its code, SE `NUM_PREALLOC_BUILDINGS`) cannot grow: never patch the allocator.
  Session state like UnitLimit (Post hooks + OnPostLoad, restored on unload / -1).
- `0x3668E38` (next to the unit pool) caps the projectile / effect pool (allocator 0x9B2B0, 0xE8-byte records at RVA
  0x2F7A680, slots 1-24 kept for economy indicators; 3000, Extreme troops 6000 = SE `NUM_PREALLOC_PROJECTILES`).
  `Config/Core/SpritePool.cs` hooks `ObjectPool.GetObjectForType` (MonoMod) so an empty Unity sprite pool (30000) grows
  instead of returning null: with the game's code a new unit then throws in `GameMap.processTestMap`, and 6 such
  exceptions leak all 6 render buffers (`MemoryBuffers`), which stops the game (measured). GitLab #10 itself is not
  reproduced; see the CHANGELOG entry for what was ruled out.
- Self-test: `Tests/HeadlessSelfTest.Pools.cs` (`test_headless.ps1 -Only pools`). Durations there are counted on SE
  `GameTimeManagerAPI.OnTick`: SE's `CurrentGameTick` is `Director.getSimTickCount`, which keeps counting while the game
  skips ticks under load (no free render buffer).
- Unit ids (2.11.18, GitLab #10 logs): SE `GetCurrentContextUnitId()` names a unit only inside that unit's own tick. The
  units tick (0x182B00) uses the global as its loop counter up to the high-water mark (`GameUnitManager +0`), and the
  projectile tick after it sees that end value; DLL_LoadSaveGame sets the mark to 10000 (0x7188B), one past the table,
  so check `IsValidId` before any lookup (`StructureDamageMultiplierHandler.AttackerType`). `OnUnitCreate` Post fires
  with `ReturnValue` 0 when the spawn failed (no free slot): every Post subscriber returns early on `unitId <= 0`.
  Self-test: `Tests/HeadlessSelfTest.UnitIds.cs` (full run, after the limits stages; the plugin flag
  `-cdt-selftest-only unitids` is not passed by the shared runner yet).
- Tower engines (GitLab #10): the Mangonel / Ballista frame comes from the unit's step counter (+0x908, advanced with the
  "stepped" flag +0x6A8 in the units tick, 0x183D1A / 0x183D2F) and a shot fires only on a stepped tick (0x15534D,
  0x1627CF). The pools stage watches crewed engines on the ground and on Round Towers (`Tests/HeadlessSelfTest.Towers.cs`,
  plugin flag `-cdt-selftest-only towers` for the placement alone); how the game makes a tower engine's unit is not traced [unverified].

### Engineer Speed (2.11.3; Nexus comment 179239047, GitHub #6, GitLab #28)

- Movement step (units tick, RVA 0x184203) waits more than +0x9A2 (SE `r_CurrentSpeed2`) + bonus +0x916 + +0x74C ticks;
  unit init (0x19A240) copies the speed table (RVA 0x3230C0) into +0x9A2 and +0x9A4 (`r_CurrentSpeed`); the speed
  function 0x19B2C0 sets +0x9A2 from +0x9A4 plus slope / terrain each step.
- Engineer update (vtable entry 30, RVA 0x14AED0, the only writer of an Engineer's +0x9A4 after init) writes constants:
  state 0x65 (0x14B5C4 `mov [unit+9A4h], r12w`: r12 = 1 from 0x14B5AB, or the function-wide 2 via the carrying branch
  0x14B6F0 -> 0x14B5B7) and 0x7A (0x14B806, `setne al; inc ax`): 1, or 2 while +0x9E0 != 0; 2 when +0xA82
  (`r_AITribeRole`) == 10 for an AI player (0x14AF4B, every update, before the state switch).
- `EngineerSpeedPatch` (from `SpeedProperty.SetToAPI`, Engineer only; restore = game bytes) rewrites all three in place,
  same length, so they store game value - 1 + Speed: A 0x14AF3F (21 bytes, compare and store through rax at unit
  +0xA13 +/- 0x6F), B 0x14B5AB (34 bytes; the animation value moves r15d -> ecx, `add r12d, Speed-1`) + carrying branch
  0x14B6F0 (11 bytes, jumps to the add), C 0x14B7F8 (`inc ax` -> `add eax, Speed`). r12 / r15 / rax are dead after the
  stores; no jump in .text lands inside a rewritten range. Speed 1 = game bytes. Sites found by pattern on disk, must be
  in the function `GameUnitFunctionsVTable[30]` points to (an SE AIStateTracker clone of the Engineer update = no patch).
- Measured before the fix (`test_headless.ps1 -Only speed`, `Tests/HeadlessSelfTest.EngineerSpeed.cs`): on a move order
  Speed works (states 0-2); forcing r_AIState 0x65 / 0x7A made a Speed 6 Engineer speed 1 for good. The stage now checks
  the forced Engineers keep Speed. That AI siege Engineers walk in 0x65 / 0x7A or role 10 is [unverified] (no AI siege run).

### Unit patches: structure damage, Running, siege projectile damage (2.12.0, GitHub PR 7 by CrynCara)

Three features that rewrite fixed places in CrusaderDE.dll (no Script Extender API exists for them):
- Units `BuildingDamage` / `FortificationDamage` / `WallDamage` (`StructureDamagePatch.cs`, 59 imm32 sites in the unit
  updates, 1..30000: 0 was raised to 1 by StructureDamageMultiplierHandler unless every multiplier is 1.0, and the game adds
  hit x 10 to the 32-bit total at 0x3665F48).
- Units `Running` / `RunStrength` (`RunningPatch.cs`): one stub at the movement tick 0x1841E6 (`inc [rax+0x9AC]`, jump back
  0x1841EC) sets the run value +0x916 and, for types with run frames, the animation +0x660 (1 walk, 0x81 run; a plain move order uses 0, left alone: measured on a Knight) EVERY tick for
  configured types; holding (-1) and values above the type's highest run value (Tunneler 101/110/303) are left alone.
  RunStrength -1 = the type's own value, read at commit from the immediates the SE run-bonus settings write (Knight
  0x1496B5, Arab Horseman 0x16E7E1, Camel Lancer 0x1734B1, Heavy Camel 0x17A8A4), 1 for the rest. The game itself
  rewrites +0x916 in every unit update (444 writes; the Swordsman writes 0 at each new move, 0x148624 / 0x14876F), so a
  value from a save clears at the unit's next order [static reading; the self-test switches always -> game in-process,
  no real save load].
- `CrusaderDETweaker_SiegeProjectileDamage.csv` (`Config/DamageMatrix/SiegeProjectile/`): one stub where the damage chains
  of the projectile function 0x192750 meet (0x192F7E `cmp ebx, r10d; jle`); a set cell replaces ebx for Mangonel /
  Catapult / Trebuchet stones only, -1 and the game's own value leave the chain's result (so the generated CSV installs
  nothing). r10d (20000) is the instant-kill threshold = SE `BallistaDamageToBatteringRamAndSiegeTower`, so the Ballista
  matrix moves it. Unlike the other matrices, a cell equal to the game value is NOT applied (`SiegeProjectilePatch.Cell`).

Rules (`Config/Core/NativeCode.cs`, `Config/Core/UnitPatches.cs`; the PR 7 review items):
- Exact build only: CrusaderDE.dll SHA-256 `NativeCode.KnownBuildSha256` (Steam build 24816905), every site's bytes checked
  on disk AND in memory, and the function-table owner check (`InUnitFunction`, as EngineerSpeedPatch). After a game
  update the RVAs must be re-derived; until then every configured value is refused.
- APIShared NativeSiteRegistry (found through `APISharedGameActionAdapter.FindAPIShared`): Exclusive spans for what we
  write, Observe for where stubs jump back. A refused claim = refused setting.
- Handlers only set a desired state; `UnitPatches.Commit` changes code only where no game code runs: launch, after the
  SE unload reset, before a map start / save load (`ReapplyTemplateConfigs(reason, safePoint: true)`). Host sync applies
  are deferred to the next map start (`UnitPatches.Defer`, logged).
- Stub code in its own page (written once, then RX); stub tables in a separate RW page. No counters in the hot path.
- A configured value this PC refuses: ERROR at every map start / save load (`UnitPatches.ReportAtMapStart`) and the lobby
  tab status (`UnitPatches.LobbyWarning`, all roles).
- Self-test: `Tests/HeadlessSelfTest.UnitPatches.cs` (`-Only unitpatches`; after the engines stage in the full run):
  Pikeman hits on an Apothecary / Round Tower / gatehouse / wall (runner sets Pikeman 100 / 40 / 60), Swordsman walks and
  Knight charges per Running mode, CreateProjectile stones on pinned Pikemen (default-CSV control, set cells, above the
  threshold, Ballista bolt with and without the hook), and a one-process host sync apply + exact revert through
  `ConfigSyncManager.SelfTestJoinAsClient` / `SelfTestLeave`.
### `-1` = "use game default" sentinel (Units/Structures TOML, v2.3.0+)

Numeric stat properties (Health, Speed, GoldCost, ShieldHealth, structure health/costs, housing,
killing-pit damage, run-speed bonuses) default to **`-1` = "leave the game value unchanged"**.
Only a real number overrides; the live game value is shown in the `# Default:` comment (generation
runs before apply each launch, so it stays current). Mechanics (all centralized — do NOT edit the
20+ handlers):
- Skip-on-apply: `PropertyHandlerWrapper.TryLoadFromObject` returns early if the **raw** TOML value
  is `-1` (matched via `NoOpSentinel` before the typed cast, so it works for `uint`/`ushort` too).
- Generation + migration: `PropertyHandler.TryGenerateCore` writes `-1` for fresh entries and
  migrates any existing `value == default` to `-1` (genuine overrides preserved). Float comparison
  uses an epsilon (`AreValuesEqual`).
- Different conventions elsewhere, do not unify: `MaxCount` uses `-1 = unlimited`; Trade Prices use
  `0 = no override`; Auto Trade uses `-1` per key, single player only, written by `Config/Core/AutoTrade.cs`
  (never SE `SetAutoTrade`: player 1 only, 16-bit store into the byte flags; 2.11.5); Globals (siege/stealth/etc.)
  still bake the default value (not yet converted).
See memory `reference_shcde_se_modding_gotchas` for the broader SHCDE-SE init/event constraints.

### Config Paths

All configs in: `{GameDir}\BepInEx\config\CrusaderDETweaker\`
CSV damage matrices in: `{GameDir}\BepInEx\config\CrusaderDETweaker\DamageMatrices\`
Lobby host's synced copies (multiplayer clients only): `{GameDir}\BepInEx\config\CrusaderDETweaker\HostSync\`
(read instead of the player's own files while `ConfigPaths.UseHostSyncFiles` is set; see the host sync section).

Both resolve through BepInEx `Paths.ConfigPath`, which for this game points at the **game directory**,
e.g. `C:\Program Files (x86)\Steam\steamapps\common\Stronghold Crusader Definitive Edition\BepInEx\config\`.

> The only thing written under `%APPDATA%` is `Plugin.cs`'s `plugin_initialized.ready` marker file,
> which uses an explicit `SpecialFolder.ApplicationData` path for `launch_game.ps1`.

Config writes are atomic (`Config/Core/AtomicFileWriter`): `<file>.tmp` then `File.Replace` keeping the
previous content as `<file>.bak`, and no write at all when the regenerated content is unchanged. A TOML
syntax error in the Units / Structures / GameplaySettings file is logged as a plain-English `SYNTAX ERROR`
(`ErrorLogging.LogTomlSyntaxError`) and that file is left untouched.

---

## PropertyHandler System

**Pattern**: Template Method - base class defines workflow, subclasses implement specifics

**Location**: `Config/Toml/Core/Handlers/PropertyHandler.cs`

### Creating a New Property

```csharp
// 1. Create handler in Config/Toml/Units/Properties/
internal class YourProperty : PropertyHandler<eChimps, int>
{
    public YourProperty() : base("PropertyName") { }
    
    protected override bool TryGetFromAPI(eChimps unit, out int value)
    {
        return ErrorHandlingHelper.TryGetValueWithResult(
            $"Get {Name}", unit.ToString(),
            () => Plugin.UnitApi.GetYourProperty(unit),
            out value, defaultValue: 0);
    }
    
    protected override void SetToAPI(eChimps unit, int value)
    {
        ErrorHandlingHelper.TryExecute(
            $"Set {Name}", unit.ToString(),
            () => Plugin.UnitApi.SetYourProperty(unit, value));
    }
}

// 2. Register in UnitPropertyRegistry.cs Initialize()
_instance.Register(new YourProperty());

// 3. Add to .csproj <Compile Include="..." />
```

---

## Initialization Flow

```
Plugin.Awake()
    ↓
CrusaderLibrary_LibraryLoaded()  ← SHCDE-SE API available; APIs cached on Plugin.*
    ↓
ConfigManager.Initialize(runValidation: true)
    ├─ GenerateDefaults() for each system  ← writes/migrates TOML + CSV;
    │                                         performs API *READS* (see below)
    ├─ Load() for each system              ← registers the deferred session hooks (no table writes)
    └─ Validate() for each system
    ↓
BepInExConfigManager.Initialize(...)  ← Multipliers, unit caps, wall costs
    ↓
ConfigLoader.ReapplyTemplateConfigs("launch")  ← the ONE template write path: baseline restore, Units/Structures TOML,
    ↓                                              CSV matrices, wall-cost / fire / heal multipliers
ConfigSyncManager.Initialize()    ← packs this machine's configs for hosting (tab registered in Awake)
    ↓
CoreTestRunner.RunAllTests()      ← runs EVERY launch as a QA self-check (see Unit Tests)
    ↓
OnUnloadMap (Post) + OnStartMap / OnLoadSave (Pre)  ← ReapplyTemplateConfigs again (same path)
    ↓                                  (SE resets every stat table to vanilla on EVERY map unload, menus included; v2.6.7)
OnStartMap / OnLoadMap / OnLoadSave (Post) fire  ← session-state writes happen here
```

Systems, in order (`ConfigManager.ConfigSystems`): `GlobalConfigSystem`, `UnitConfigSystem`,
`StructureConfigSystem`, `DamageMatrixConfigSystem`. Order matters: TOML applies before the CSV
matrices, so a CSV value wins over TOML for the same matchup.

### CRITICAL: what is and isn't safe during init

`LibraryLoaded` fires before any game session exists. The rule is **not** "no API calls" — TOML
generation deliberately reads the live API on every launch:

**Reads are performed and currently work.** `PropertyHandler.TryGenerateCore` calls
`TryGetOriginalValue()` → `TryGetFromAPI()` → `Plugin.UnitApi` / `Plugin.BuildingApi` for every
entity+property, so the `# Default:` comment beside each `-1` sentinel stays current. Generation runs
on every launch (it migrates an existing file, it does not early-return), so these reads happen every
launch. Template-table *writes* also happen here and work: `ConfigLoader.ApplyAllUnitConfigs` /
`ApplyAllStructureConfigs` push TOML values through `SetToAPI`, and the seven matrix loaders push CSV
values through calls like `Plugin.UnitApi.SetMeleeDamageFromTo`.

**NOT safe during init**: `GameGlobalsManager` access and per-session state writes. `Plugin.GlobalsApi`
and the session-scoped `Plugin.PlayerApi` setters (`SetNoKnockdownWalls`, `SetAutoTrade`, gameplay
options, trade prices, disease tiers) write native memory that no session owns yet, causing a native
`ACCESS_VIOLATION`. The crash appears inside SHCDE-SE's own init in the log — misleading; the cause is
our write. These are why `GlobalConfigSystem.Load()` only calls `ConfigLoader.RegisterSessionHooks()`
and defers `ApplyAllGlobalConfigs()` to the `OnStartMap`/`OnLoadMap`/`OnLoadSave` **Post** hooks. `OnLoadSave`
(SE's `DLL_LoadSaveGame` detour) is a separate session-start path from `OnStartMap`; dropping it means a session
resumed from a save gets none of the GameplaySettings file (v2.6.5 fix).

Known crash from violating this:
- `ApplyAllGlobalConfigs` calling `GameGlobalsManager.SetValue()` at load time

> If you add a new global/session setting, wire it into `ApplyAllGlobalConfigs()` (hook-driven), never
> into a `Load()` body.

---

## Multiplayer host config sync (2.7.0)

Design, SE 2.8.0 source citations and failure modes: [docs/HOST_SYNC_DESIGN.md](docs/HOST_SYNC_DESIGN.md);
acceptance test: [docs/HOST_SYNC_TEST_PLAN.md](docs/HOST_SYNC_TEST_PLAN.md). Not yet tested in a real match.

- The lobby host's Units/Structures/GameplaySettings TOML, 8 CSVs and `[Multipliers]` values are packed at
  launch (`ConfigSyncCodec`, wire format v1, SHA-256, <= 200,000 bytes) and pushed by SE's lobby mod
  settings (`ConfigSyncLobbySettings`, tab "Crusader DE Tweaker", registered in `Plugin.Awake`).
- A client writes them to `config\CrusaderDETweaker\HostSync\` and sets `ConfigPaths.UseHostSyncFiles`;
  **its own files are never written**. Multipliers are overridden in memory with BepInEx autosave off.
- **Every template write must go through `TemplateBaseline.BeforeWrite`** (PropertyHandler, matrix
  loaders, wall-cost and fire/heal init multipliers already do). A new template writer that skips it
  breaks exact revert.
- **All template (re-)application goes through `ConfigLoader.ReapplyTemplateConfigs(reason)`**: after every
  SE unload reset, before every session start, and for sync apply ("host sync applied") and revert ("host
  sync ended"). It asks `ConfigSyncManager.BeforeTemplateReapply` to drop the host's files if the player is
  no longer a client, runs `TemplateBaseline.RestoreAll()` (without it the `-1` sentinel leaks one side's
  overrides into the other, and fire/heal multipliers would scale twice), then Units, Structures, matrices
  and `BepInExConfigManager.ReapplyTemplateMultipliers()` from `ConfigPaths.ActiveConfigDir`.
- Revert: host turns sync off, player stops being a multiplayer client (`Tick`, 1 s), or any re-apply while
  no longer a client. GameplaySettings is session state and follows the session hooks through
  `ConfigPaths.Globals`; never write it from the sync code.
- Log prefix `[ConfigSync]`; on-load suites `ConfigSync` (codec) and `TemplateBaseline` (journal, apply N times == once).
- Lobby MaxCount (GitLab #5, v2.10.0): `Config/Sync/LobbyMaxCounts.cs`. One `[SyncHostOnly]` string property
  `MaxCounts` ("KEY=V;KEY=V", -1 = unlimited, empty = file value) on the ViewModel; UI-only rows
  (`UnitMaxCounts` / `BuildingMaxCounts`) rebuild it. Overlaid on the file caps inside the SAME dictionaries
  `UnitCapHandler` / `MakeTroopRecruitHook` / `BuildingCapHandler` read (`LoadUnitCaps` / `LoadBuildingCaps` hand
  over the file caps after every re-apply). Applies on every peer whatever the file-sync switch says; own value
  restored in `LeaveClientRole`. The tab is reachable in single-player skirmish: SE's `SE_ModOptionsHost`
  (FrontendMenus.xaml patch) shows on `Show_MultiplayerSetup`, which the game's skirmish setup also sets
  (FRONT_Multiplayer, `skirmishGame`), and on `Show_StandaloneSetup`.

---

## Key Code Locations

| Task | File |
|------|------|
| Version / GUID / name (single source) | `PluginInfo.cs` |
| Entry point | `Plugin.cs` |
| Config orchestration | `Config/ConfigManager.cs` |
| TOML generation + migration | `Config/Toml/ConfigGenerator.cs` |
| TOML loading + session hooks | `Config/Toml/ConfigLoader.cs` |
| Property base class + `-1` sentinel | `Config/Toml/Core/Handlers/PropertyHandler.cs` |
| Unit properties | `Config/Toml/Units/Properties/*.cs` |
| Unit registry | `Config/Toml/Units/UnitPropertyRegistry.cs` |
| Unit categories | `Data/UnitCategories.cs` |
| CSV read/write + stamped header | `Config/DamageMatrix/Core/CsvHelper.cs` |
| Matrix apply loop (row/col indexing) | `Config/DamageMatrix/Core/MatrixApplicationLoop.cs` |
| Matrix orchestration (all 8) | `Config/DamageMatrix/DamageMatrixManager.cs` |
| CSV file paths | `Config/DamageMatrix/Core/MatrixPaths.cs` |
| Unit cap handler | `Config/BepInEx/Systems/Handlers/UnitCapHandler.cs` |
| Building cap handler | `Config/BepInEx/Systems/Handlers/BuildingCapHandler.cs` |
| Test runner | `Tests/CoreTestRunner.cs` |
| MP host config sync (orchestration) | `Config/Sync/ConfigSyncManager.cs` |
| MP host config sync (wire format, pure) | `Config/Sync/ConfigSyncCodec.cs` |
| Game-value baseline for exact revert | `Config/Core/TemplateBaseline.cs` |
| `["Team Colors"]` (sprite palettes + UI colour tables, managed only) | `Config/Core/TeamColors.cs` |
| `["Apothecary Healing"]` (heal pass on the game tick, combat stamps) | `Config/Core/ApothecaryHealing.cs` |
| Lobby MaxCount boxes (lobby tab -> cap tables) | `Config/Sync/LobbyMaxCounts.cs` |
| Units `GoodYieldMultiplier` (worker yield hook) | `Config/Core/GoodYield.cs` |
| `["Skirmish Starting Troops"]` (start troop queue) | `Config/Core/SkirmishStartingTroops.cs` |
| Native code / data lookup by pattern (CrusaderDE.dll on disk) | `Config/Core/GameCode.cs` |
| `["Army Size"]` UnitLimit (native unit pool, written only in session Post hooks) | `Config/Core/UnitLimit.cs` |
| In-game self-test limits stages (editor map first, a real custom skirmish last): unit limit + gameplay-options master switches | `Tests/HeadlessSelfTestLimits.cs` |
| `["Building Limit"]` BuildingLimit (human player's share of the building table, code constant) | `Config/Core/BuildingLimit.cs` |
| Unity sprite pool growth (empty pool no longer stops the game) | `Config/Core/SpritePool.cs` |
| In-game self-test pools stage: building limit clicks, units / sprites / animations up to 8500 units, projectile pool in a battle | `Tests/HeadlessSelfTest.Pools.cs` |
| AttackRange for siege engines (their own range check in the game code) | `Config/Toml/Units/Properties/EngineRangePatch.cs` |
| Engineer Speed while working (the Engineer code's speed constants, 2.11.3) | `Config/Toml/Units/Properties/EngineerSpeedPatch.cs` |
| Unit patches (2.12.0): exact-build gate, owner check, APIShared spans, stub pages | `Config/Core/NativeCode.cs` |
| Unit patches: commit at safe points, refusals (log ERROR + lobby status) | `Config/Core/UnitPatches.cs` |
| Units BuildingDamage / FortificationDamage / WallDamage (59 code constants) | `Config/Toml/Units/Properties/StructureDamagePatch.cs` |
| Units Running / RunStrength (movement tick stub) | `Config/Toml/Units/Properties/RunningPatch.cs` |
| Siege projectile damage CSV (damage chain stub) | `Config/DamageMatrix/SiegeProjectile/SiegeProjectilePatch.cs` |
| In-game self-test unit patches stage (`-Only unitpatches`) | `Tests/HeadlessSelfTest.UnitPatches.cs` |
| Recruit gate (MaxCount + RequiresHorse at recruit time): decision core + own GameAction hook | `Config/BepInEx/Systems/Handlers/MakeTroopRecruitHook.cs` |
| Recruit gate on APIShared GameActionEvents (soft dependency, reflection only, capability check; CFG `[Compatibility] GameActionHook` Auto / Own, 2.11.12) | `Config/BepInEx/Systems/Handlers/APISharedGameActionAdapter.cs` |
| In-game self-test recruit stage (`-Only recruit`, two launches: Auto then Own; path, over-cap refusal, Ctrl trim + reservation, identical outcomes) | `Tests/HeadlessSelfTest.Recruit.cs` |
| In-game self-test engines stage: engine first-shot distance (game / 2.10.0 code / fix), Crossbowman EngageRange < AttackRange (`-Only engines`), idle engine EngageRange phases (`-Only engage`) | `Tests/HeadlessSelfTest.Engines.cs` |

---

## Removed subsystems (do not resurrect, do not document)

These were deleted in the 2026-08 overhaul. If a doc, comment, or memory still mentions them, it is stale:

- **Tag system** — `Config/Toml/UnitTags/*`, `TagsProperty`, `Data/UnitTagInteraction.cs`, `UnitTagRegistry`, its test suite. Damage is CSV-only.
- **Original-defaults capture** — `CsvMatrixReader`, `CsvMatrixFallback`, `OriginalDefaultsCapture`, all `*DefaultsCapture.cs`. Loaders apply CSV values directly; `-1` means "skip".
- **Formula damage/armor handlers** — `BaseMeleeDamageProperty`, `EunuchAoeDamageProperty`, `ArmorMultiplierPropertyBase`, `Melee`/`RangedArmorMultiplierProperty`.
- **Projectile TOML leg** — `ProjectilePropertyRegistry`, `ProjectileBaseDamageProperty`, `[ProjectileSettings]`, `RangedDamageCap`. (`Data/ProjectileType.cs` stays: it indexes the ranged CSV.)
- **Shim helpers** — `ConfigHelpers`, `TomlFormatter`, `ValueValidator`. `TypeConverter` survives with only `TryParseEnum`.
- **Dead methods** — `ConfigManager.{GetStatus, GetDetailedStatus, GetAllSystems, ReloadAll}`, `DamageMatrixManager.{Initialize + per-matrix wrappers}`, `ConfigLoader.ApplyConfigs<T>`.
- **UnitCategories arrays** — the Crusader/Arab/Bedouin/Workers/Animals/Special/Military lists are gone. The live surface is `IsNonModifiable` / `NonModable`, `IsNonMeleeAttacker`, `IsRecruitable`.

---

## API Access

```csharp
// Static instances (available after library load)
Plugin.UnitApi        // GameUnitManagerAPI
Plugin.BuildingApi    // GameBuildingManagerAPI
Plugin.GlobalsApi     // GameGlobalsManager   — session-scoped, hook-time ONLY
Plugin.PlayerApi      // GamePlayerManagerAPI — session-scoped setters are hook-time ONLY
Plugin.Logger         // BepInEx logging
```

**Important**: Use PropertyHandler, not direct API calls for properties.

---

## Logging

```csharp
Plugin.Logger.LogInfo("Message");     // General info
Plugin.Logger.LogWarning("Warning");  // Potential issues
Plugin.Logger.LogError("Error");      // Failures
Plugin.Logger.LogDebug("Debug");      // Verbose (disabled by default)
```

Enable debug: `BepInEx\config\BepInEx.cfg` → `LogLevels = ..., Debug`

---

## Unit Tests

`Plugin.cs` calls `CoreTestRunner.RunAllTests()` on **every launch**, right after
`BepInExConfigManager.Initialize()`. It is a QA self-check, not a dev-only path: the suites use mock
handlers only, make no game-API calls, and log PASS/FAIL to `BepInEx\LogOutput.log`. A regression in
core logic shows up in the log immediately. Do not gate or remove it.

Twelve suites run: **PropertyHandler**, **PropertyRegistry**, **EntityProcessor**, **CsvHelper**, **TemplateBaseline** (the one template write path: apply N times == once), **ConfigSync** (host config sync package), **TeamColors** (team colour parsing + palette restore-then-apply), **ApothecaryHealing** (section parsing, heal amount, footprint distance, healed types), **LobbyMaxCounts** (lobby MaxCount box input, synced string, overlay), **Economy** (GoodYieldMultiplier scaling, starting troops parsing and apply decision), **GameActionGate** (recruit gate: own hook and APIShared adapter decide the same, capability check on test doubles), **UnitPatch** (structure damage sites, Running table words and own run values, siege cells, stub tails). Look for:
```
=== CORE LOGIC UNIT TEST SUITE ===
  [PASS] PropertyHandler: N test(s)
  [PASS] PropertyRegistry: N test(s)
  [PASS] EntityProcessor: N test(s)
  [PASS] CsvHelper: N test(s)
  [PASS] TemplateBaseline: N test(s)
  [PASS] ConfigSync: N test(s)
  [PASS] TeamColors: N test(s)
  [PASS] ApothecaryHealing: N test(s)
  [PASS] LobbyMaxCounts: N test(s)
  [PASS] Economy: N test(s)
  [PASS] GameActionGate: N test(s)
  [PASS] UnitPatch: N test(s)
=== ALL 12 TEST SUITES PASSED ===
```

Test files: `Tests/CoreTestRunner.cs`, `Tests/PropertyHandlerTest.cs`, `Tests/PropertyRegistryTest.cs`,
`Tests/EntityProcessorTest.cs`, `Tests/CsvHelperTest.cs`, `Tests/TemplateBaselineTest.cs`, `Tests/ConfigSyncTest.cs`, `Tests/TeamColorsTest.cs`, `Tests/ApothecaryHealingTest.cs`, `Tests/LobbyMaxCountsTest.cs`, `Tests/EconomyTest.cs`, `Tests/GameActionGateTest.cs`, `Tests/UnitPatchTest.cs`. (The former `UnitTagRegistry` suite was deleted with the tag system.)

---

## Common Tasks

### Building and deploying
```powershell
.\scripts\build.ps1             # -> bin\Release\ (repo only)
.\scripts\deploy.ps1            # -> game plugins folder; refuses while the game runs; never touches config
.\scripts\build.ps1 -Deploy     # both
```

### Shipping
```powershell
.\scripts\ship.ps1                          # dry run of every stage (default)
.\scripts\ship.ps1 -Version 2.6.6 -Publish  # tag + GitHub/GitLab releases + Workshop + Nexus + deploy
```
See `scripts/README.md` for the stage list; the payload whitelist is in `scripts/_release_common.ps1`.
- The Nexus mod 38 DESCRIPTION page is `CONFIGURATION_GUIDE.md` verbatim (checked 2026-10-09). ship.ps1 does not
  update it; after a ship run `py -3 ..\nexus-author-tools\nexus_author.py description set --game
  strongholdcrusaderdefinitiveedition --mod 38 --file CONFIGURATION_GUIDE.md --dry-run`, then `--yes`.
- Shipping from a git worktree: copy the ignored `scripts/nexus/nexus.local.json` (Nexus API key) from the main
  checkout first, or the nexus stage fails with "No API key found" (2.10.0; rerun `-Stage nexus` after).
- Skip the `deploy` stage (`-Stage preflight,build,package,tag,github,gitlab,workshop,nexus`) when CDT is not
  installed in the shared game folder or the game is running; game-folder writes go through the Byzantine
  install lock (`shcde-byzantine-mod/tools/game_install/install_lock.py`).
- Steam Workshop title = `[SE] Unit Stat Editor`: every Script Extender mod on the SHCDE Workshop is titled
  `[SE] <name>` (checked 2026-10-12, 13 of 13, five authors). `$script:DefaultWorkshopTitle` in
  `_release_common.ps1`; ship.ps1 and workshop_description.ps1 send it, refuse a title without `[SE] ` and verify it.
  Uploader = `repos\shcde-workshop-uploader` (pdengine.steamugc.tool hangs on any `[SE]` title; never go back to it).
  Live since 2026-10-12 (title-only update, verified through GetPublishedFileDetails).
Every package ships a generated `README.txt` (`scripts/make_readme.ps1`: CONFIGURATION_GUIDE.md + the version's
CHANGELOG entry + install/uninstall header). Never hand-edit it; edit the guide or the CHANGELOG instead.

### Testing in Game
```powershell
.\scripts\launch_game.ps1                       # visible launch, waits for init, closes the game
.\scripts\test_headless.ps1 -Only economy -WorkLogClaim "<claim>" -DryRun   # windowless self-test via the shared runner
```
`Tests/HeadlessSelfTest.cs` (opt-in: only `-batchmode -cdt-selftest <result>` starts it) reaches what the mock suites
cannot: real palettes / UI tables and real units on a disposable editor map. **The game is started only by the shared
silent runner** `shcde-byzantine-mod/tools/selftest/run_headless.ps1 -Scenario T1` (`-TweakerOnly <stage>`,
`-TweakerQuick`); `scripts/test_headless.ps1` just delegates to it and refuses without the Byzantine checkout (2026-12-04,
ISSUES SELFTEST-OWNLAUNCH-01: WORK_LOG claim, runner and install locks, memory admission, private desktop, restore;
shcde-byzantine-mod CONVENTIONS.md section 10). Never add a direct game launch here again. The runner's
`RunnerLib.ps1` `Get-TweakerTestEdits` holds the test values; keep it in sync with the constants in
`Tests/HeadlessSelfTest*.cs` (tell the runner owner when they change). It tests the installed DLL and never deploys
it. `-Only recruit` (two launches, GameActionHook Auto / Own) goes to the runner's `tools/selftest/run_t1_recruit.ps1`
(PASS = both runs PASS with identical OUTCOME lines). Batch mode raises no menu map unload before the
editor map, so the menu-path colour apply is called directly there. Extend it for new in-game features. Economy stages: `Tests/HeadlessSelfTest.Economy.cs` (partial class); `test_headless.ps1 -Only economy` runs just those (minutes, for iterating). The hidden game skips its intro video (`IntroSequence.forceSkipIntro` + `ForceStopVideo` before the editor map): a late intro end switches the game to the front end mid-run (2026-10-11, sim stopped at tick ~900); a `Director.stopSimThread` hook notes who stops the simulation. Engine stage: `-Only engines` (Tests/HeadlessSelfTest.Engines.cs).

### Checking Unit Categories
```csharp
if (UnitCategories.IsNonModifiable(unit)) return;
if (UnitCategories.IsRecruitable(unit)) { /* ... */ }
```

### Error Handling Pattern
```csharp
return ErrorHandlingHelper.TryGetValueWithResult(
    "Operation Name", entityName,
    () => apiCall(),
    out value, defaultValue);
```

---

## Related Documentation

| File | Purpose |
|------|---------|
| [README.md](README.md) | User overview |
| [DEVELOPER_NOTES.md](DEVELOPER_NOTES.md) | Critical build info, version single-sourcing, config order |
| [CONFIGURATION_GUIDE.md](CONFIGURATION_GUIDE.md) | **Authoritative** user config format (BBCode) — every config file and its current semantics |
| [DAMAGE_NOTES.md](DAMAGE_NOTES.md) | Historical pre-rework damage analysis. Background only; its formula/tag content describes deleted code |
| [scripts/README.md](scripts/README.md) | Script documentation |
| [CHANGELOG.md](CHANGELOG.md) | Version history |

### SHCDE-SE API References (`docs/shcde-se/`)

| File | Purpose |
|------|---------|
| [API_REFERENCE.md](docs/shcde-se/API_REFERENCE.md) | SHCDE-SE API usage guide with examples |
| [GameUnitManagerAPI.md](docs/shcde-se/GameUnitManagerAPI.md) | Unit management API |
| [GameBuildingManagerAPI.md](docs/shcde-se/GameBuildingManagerAPI.md) | Building management API |
| [GamePlayerManagerAPI.md](docs/shcde-se/GamePlayerManagerAPI.md) | Player/resource management API |
| [GameGlobalsManager.md](docs/shcde-se/GameGlobalsManager.md) | Global constants and session settings |

---

## Plugin identity and version

`PluginInfo.cs` is the single source of truth:

```csharp
PluginInfo.PLUGIN_GUID    // "CrusaderDETweaker"
PluginInfo.PLUGIN_NAME    // "Crusader DE Tweaker"
PluginInfo.PLUGIN_VERSION // e.g. "2.7.0"
```

`Plugin.cs` uses them in `[BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]`,
`Properties/AssemblyInfo.cs` references `PLUGIN_VERSION`, and `scripts/build.ps1` stamps the OUTPUT copy
of `info.json` from it (the tracked file is never rewritten). **To bump the version, edit `PluginInfo.cs`
and `info.json`**; packaging and ship preflight refuse a mismatch.

**Critical**: GUID must match folder `BepInEx/plugins/CrusaderDETweaker/`

---

## Summary

1. **PropertyHandler** for all property access
2. **Template Method** pattern for handlers
3. **Three-tier config**: TOML → CSV matrices → BepInEx multipliers
4. **CSV is the only damage tier**; rows = defenders, columns = attackers; `-1` = leave unchanged
5. **Build**: `.\scripts\build.ps1` then `.\scripts\deploy.ps1`; **ship**: `.\scripts\ship.ps1`
6. **Test**: Launch game, check `LogOutput.log` (the 12 test suites run on load)
7. **AI dev comments** at top of every .cs file
