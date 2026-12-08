[center][size=6][b]Crusader DE Tweaker (Unit Stat Editor)[/b][/size][/center]


[size=5][b]Reporting a Problem or Requesting a Feature[/b][/size]
Please use the issue tracker, not the comments: a comment cannot hold a log file, and without the log almost nothing can be investigated. Either site works, use the one you already have an account on. Each link opens a form that walks you through it step by step.
[list]
[*][b]Report a bug:[/b] [url=https://gitlab.com/ensrick7/crusader-de-tweaker/-/issues/new?issuable_template=Bug%20report]on GitLab[/url] (main repository) or [url=https://github.com/Ensrick/crusader-de-tweaker/issues/new?template=bug_report.yml]on GitHub[/url] (mirror)
[*][b]Request a feature:[/b] [url=https://gitlab.com/ensrick7/crusader-de-tweaker/-/issues/new?issuable_template=Feature%20request]on GitLab[/url] or [url=https://github.com/Ensrick/crusader-de-tweaker/issues/new?template=feature_request.yml]on GitHub[/url]
[*][b]Source code:[/b] [url=https://gitlab.com/ensrick7/crusader-de-tweaker]gitlab.com/ensrick7/crusader-de-tweaker[/url] (mirror: [url=https://github.com/Ensrick/crusader-de-tweaker]github.com/Ensrick/crusader-de-tweaker[/url]). Open source, MIT license.
[/list]
For a bug report, have these ready:
[list=1]
[*][b]The log.[/b] Launch the game, do the thing that fails once (for example: start a new skirmish, build a catapult, press restock, open the market), then quit and copy [b]BepInEx\LogOutput.log[/b] from the game folder. It is overwritten on every launch, so copy it right after that session. Attach it by dragging it into a text box of the form.
[*][b]The config file you edited[/b], the whole file (for example CrusaderDETweaker_GameplaySettings.toml).
[*][b]Versions:[/b] mod version (log line "Loading [Crusader DE Tweaker x.y.z]"), Script Extender version (log line "Loading [SHCDE-SE x.y.z]"), game version (bottom of the main menu).
[*][b]Game mode:[/b] new skirmish, loaded save, trail / campaign mission, or multiplayer. The mod applies settings at different moments in each.
[*][b]What you changed, what you expected, what happened[/b], with the exact keys and values.
[/list]
The log records every value the mod writes and, for trade prices, reads back from the game, so one log from one session usually shows exactly where a setting stops working.


[size=5][b]Getting Started (tutorial)[/b][/size]
[b]1. Install[/b]
[list=1]
[*]Install [url=https://www.nexusmods.com/strongholdcrusaderdefinitiveedition/mods/36]BepInEx 5 Bootstrapper[/url].
[*]Install [url=https://www.nexusmods.com/strongholdcrusaderdefinitiveedition/mods/35]Script Extender[/url] [b]2.14.0 or newer[/b]: extract SHCDESE.zip into the game folder.
[*]Extract this mod's zip into the game folder (it contains a BepInEx folder; merge it with the existing one).
[*]Launch the game once and go to the main menu, then quit. This creates the config files in [b]{GameDir}\BepInEx\config\CrusaderDETweaker\[/b].
[/list]
Check it worked: [b]BepInEx\LogOutput.log[/b] contains "Loading [Crusader DE Tweaker ...]" and "ALL 12 TEST SUITES PASSED". "missing dependencies: 000shcdese" means the Script Extender is not installed; "missing dependencies: 000shcdese (v2.14.0 or newer)" means it is too old: update it. With an older Script Extender the mod used to load anyway and then failed (apothecary healing, MaxCount), so the mod now refuses to load instead.

[b]2. Your first change: make Knights cost 5000 gold[/b]
[list=1]
[*]Open [b]CrusaderDETweaker_Units.toml[/b] in a text editor (Notepad works).
[*]Find the [b][CHIMP_TYPE_KNIGHT][/b] section and the line [b]GoldCost = -1 # Default: 40[/b].
[*]Change only the number: [b]GoldCost = 5000 # Default: 40[/b]. Keep the [b]#[/b]: everything after it is a comment, and a line without it (for example "GoldCost = 5000 Default: 40") is a syntax error that makes the game ignore the whole file.
[*]Save, then restart the game. TOML and CSV files are read at launch.
[*]Start a skirmish and recruit a Knight: it now costs 5000 gold.
[/list]
[b]-1[/b] means "use the game's value". Put -1 back to undo a change, or delete a config file to regenerate it with defaults.

[b]3. Global multipliers[/b]
Open [b]CrusaderDETweaker_GlobalMultipliers.cfg[/b] and set, for example, [b]UnitHealthMultiplier = 1.5[/b]. The file is read when the game starts: restart the game after editing it (before 2.11.10 this guide said most multipliers applied while the game was running; the mod never re-read the file).

[b]4. Gameplay settings (siege, stealth, trade prices)[/b]
[b]CrusaderDETweaker_GameplaySettings.toml[/b] is applied at every session start: new game, trail / campaign map, and loading a saved game. Example, cheaper bows at the market:
[code]
["Trade Prices".STORED_BOWS]
BuyPrice = 52  # default: 155
SellPrice = 25  # default: 75
[/code]
In the log, look for "[Trade Prices] STORED_BOWS: buy 155 -> 52" to confirm it applied.

[b]5. Updating the mod[/b]
Replace only the [b]BepInEx\plugins\CrusaderDETweaker[/b] folder. Keep your config files: the mod never resets your values, it only adds new settings on launch. A syntax error is reported in the log as "SYNTAX ERROR" with the line number.

[b]6. Multiplayer[/b]
The lobby host's configs are sent to everyone who joins (tab [b]Crusader DE Tweaker[/b] in the lobby's Mod Options window); your own files are not changed and apply again when you leave. See "Multiplayer: host config sync" below.

[b]6b. Unit and building limits in the lobby[/b]
The same tab has a box for each unit and building: type a MaxCount there instead of editing the Units / Structures files, in single-player skirmish too. See "Limits in the lobby (MaxCount)" below.

[b]7. Ranged units: range[/b]
Archers, crossbowmen, slingers, siege engines and the other ranged units have [b]AttackRange[/b] (the farthest they pick a target and shoot, in tiles) and [b]EngageRange[/b] (how far away an idle unit notices an enemy) in the Units file, for example [b]AttackRange = 80[/b] under [b][CHIMP_TYPE_ARCHER][/b]. Raising AttackRange alone is enough to make them shoot from farther away: with EngageRange left at -1, the distance at which idle units react grows with it (2.9.1; measured in game: an idle Archer with AttackRange 80 first shot and hit an enemy 72 tiles away, 48 with the game's values). Siege engines (fixed in 2.11.0, GitHub #5): before this fix they kept firing only from the game's range whatever AttackRange said; now they fire from AttackRange (measured: a Catapult with AttackRange 90 first fired at a building 90 tiles away, 75 before the fix). See the Units section below.

The sections below list every config file and setting.


[size=5][b]Config Files Location[/b][/size]

All config files are in the [b]game directory[/b] (not %APPDATA%):
[b]{GameDir}\BepInEx\config\CrusaderDETweaker\[/b]

Example: [b]C:\Program Files (x86)\Steam\steamapps\common\Stronghold Crusader Definitive Edition\BepInEx\config\CrusaderDETweaker\[/b]

Files:
[list]
[*]CrusaderDETweaker_GlobalMultipliers.cfg - Global multipliers (read at game start)
[*]CrusaderDETweaker_GameplaySettings.toml - Gameplay flags, siege, stealth, team colors, trade prices, auto-trade
[*]CrusaderDETweaker_Units.toml - Per-unit stats (health, speed, cost, weapon/armor requirements, max count)
[*]CrusaderDETweaker_Structures.toml - Per-structure stats (health, cost, housing, max count)
[*]DamageMatrices\CrusaderDETweaker_MeleeDamage.csv - Unit vs unit melee damage
[*]DamageMatrices\CrusaderDETweaker_RangedDamage.csv - Projectile (arrow/bolt/slinger/javelin) damage per unit
[*]DamageMatrices\CrusaderDETweaker_EunuchAoeDamage.csv - Eunuch AOE damage per unit
[*]DamageMatrices\CrusaderDETweaker_BallistaDamage.csv - Ballista damage: one Default value for every unit not listed, plus siege engines and portable shields
[*]DamageMatrices\CrusaderDETweaker_UnitFireDamage.csv - Fire damage per unit
[*]DamageMatrices\CrusaderDETweaker_BedouinHeal.csv - Bedouin healer amount per unit
[*]DamageMatrices\CrusaderDETweaker_BuildingFireDamage.csv - Fire damage per building type
[*]DamageMatrices\CrusaderDETweaker_SiegeProjectileDamage.csv - Mangonel, Catapult and Trebuchet damage per unit
[/list]

[b]Note:[/b] Config files are generated on first launch and migrated on updates — your values are preserved, and new properties are added automatically. Delete a file to reset it to defaults.

[b]Comments:[/b] everything after a [b]#[/b] is a comment. When you change a value, keep the [b]#[/b] in front of the "default:" note: [b]BuyPrice = 52  # default: 155[/b] is correct, [b]BuyPrice = 52 default: 155[/b] is a syntax error, and one syntax error makes the game ignore the [b]whole[/b] file (every setting in it stays vanilla). The log then shows [b]SYNTAX ERROR in ...[/b] with the line number.


[size=5][b]Load Order[/b][/size]
[code]
Game Defaults → TOML Configs → CSV Matrices → BepInEx Multipliers
[/code]
[list=1]
[*][b]Game Defaults[/b] - Base values from the game engine
[*][b]TOML Configs[/b] - Override unit/structure stats and gameplay settings (requires restart)
[*][b]CSV Matrices[/b] - Override specific damage matchups (requires restart)
[*][b]BepInEx Multipliers[/b] - Global scaling applied on top of everything else
[/list]


[size=5][b]1. CrusaderDETweaker_GlobalMultipliers.cfg[/b][/size]
[b]Global multipliers[/b] - read when the game starts; restart the game after editing this file. They scale the game's values while you play (damage as it is dealt, health as units appear).

[code]
[Debug]
DebugLogging = false   # Enable step-by-step logging for all event hooks. High log volume - use only when diagnosing issues.

[Compatibility]
GameActionHook = Auto   # Auto = APIShared's shared GameAction events when installed, else the mod's own hook; Own = always the own hook (2.11.12)

[Multipliers]
# Unit Multipliers
UnitHealthMultiplier = 1.0                 # All unit max health
UnitMeleeDamageTakenMultiplier = 1.0       # All melee damage taken by units (min 1)
UnitRangedDamageTakenMultiplier = 1.0      # Arrow/Bolt/Slinger/Javelin damage taken by units (min 1)

# Structure Multipliers
StructureDamageTakenMultiplier = 1.0       # All structure damage taken
WallDamageTakenMultiplier = 1.0            # Stone wall damage taken (stacks with StructureDamageTakenMultiplier)
TowerDamageTakenMultiplier = 1.0           # Tower and gatehouse damage taken (stacks with StructureDamageTakenMultiplier)
CivilStructureDamageTakenMultiplier = 1.0  # Civilian structure damage taken (non-tower, non-gatehouse)
DemolisherBuildingDamageMultiplier = 1.0   # Damage dealt by Bedouin Demolishers to structures
SapperBuildingDamageMultiplier = 1.0       # Damage dealt by Bedouin Sappers to structures

# Wall Cost Multipliers
LowWallCostMultiplier = 0.25               # Cost multiplier for short walls. Game default: 0.25
HighWallCostMultiplier = 0.5               # Cost multiplier for high/crenel walls. Game default: 0.5

# Fire, Heal & Disease Multipliers
UnitFireDamageTakenMultiplier = 1.0        # Fire damage taken by all units
StructureFireDamageTakenMultiplier = 1.0   # Fire damage taken by all structures
BedouinHealMultiplier = 1.0                # Healing amount from Bedouin healers. 0 = they heal nothing (no healing in battle)
DiseaseDamageMultiplier = 1.0              # Scales all three disease damage tiers (stacks with [Disease] TOML values)
[/code]

[b]Multipliers stack.[/b] Example: WallDamageTakenMultiplier = 0.5 and StructureDamageTakenMultiplier = 2.0 → walls take 1.0× damage (0.5 × 2.0).

[b][Compatibility] GameActionHook[/b] (new in 2.11.12) - how the recruit limits (MaxCount, RequiresHorse) catch a recruit request. [b]Auto[/b] (default): when Serpens66's APIShared is installed with its shared GameAction events, the mod registers there instead of putting its own hook on the game's recruit command, so it works together with mods such as UnitLimit and UnitCosts on one hook; without APIShared (or with one that lacks those events) the mod uses its own hook as before. [b]Own[/b]: always the mod's own hook (the behaviour before 2.11.12). Both decide the same way: the same requests are refused or trimmed. The log says which one is used ([b][UnitCaps] Recruit gate registered with APIShared's shared GameAction events[/b] or [b]MakeTroop recruit-cap hook installed[/b]). This setting is not sent to other players.

[b]UnitHealthMultiplier[/b] scales a unit's maximum health when it appears: spawned units at once, recruited soldiers (Barracks, Mercenary Post) and assigned workers on the next game tick (2.11.7; before, on the next screen frame, which in multiplayer could be a different game tick in each player's game). The unit starts at full (scaled) health.

[size=5][b]2. CrusaderDETweaker_GameplaySettings.toml[/b][/size]
[b]Gameplay-wide settings[/b] — covers siege engines, stealth, gates, flags, team colors, skirmish starting troops, trade, and auto-trade.

[b]Siege Engines[/b]
[code]
["Siege Engines"]
SiegeEngineRestockStoneAmount = 20  # Stone units added per restock
SiegeEngineRestockStoneCost = 10    # Gold cost per restock
[/code]

[b]Stealth[/b]
[code]
[Stealth]
StealthDetectionRange = 160           # Range at which assassins are detected
StealthTransparencyThreshold = 120    # Transparency level below which assassins are hidden
[/code]

[b]Stables[/b]
[code]
[Stables]
StablesHorseRegenTickTarget = 550     # Ticks before a horse charge regenerates. Lower = faster regen.
StablesHorsesCap = 4                  # Max horses tracked by the stable. WARNING: values above 4 break horse-link tracking.
[/code]

[b]Gatehouse[/b]
[code]
[Gatehouse]
GateHouseCloseDistance = 200          # Distance at which gates close to enemies
GateHouseReOpenDistance = 1200        # Distance at which gates re-open after threat passes
[/code]

[b]Disease[/b]
[code]
[Disease]
DiseaseDamage1 = 150    # Damage tier 1 (lowest)
DiseaseDamage2 = 200    # Damage tier 2
DiseaseDamage3 = 400    # Damage tier 3 (highest)
[/code]

[b]Gameplay Options[/b]

[b]All options only take effect when set to true.[/b] false means "leave the game default unchanged" — it does not actively disable anything.
[code]
["Gameplay Options"]
BetterHealers = false           # Improve healer unit effectiveness
FasterPeasants = false          # Increase peasant movement speed
ImprovedArabSwordsman = false   # Buff Arab Swordsman
ImprovedFletchers = false       # Buff Fletcher units
ImprovedLadderman = false       # Buff Ladderman
ImprovedSpearman = false        # Buff Spearman
NerfEunuchs = false             # Reduce Eunuch effectiveness
NoKnockdownWalls = false        # Walls cannot be knocked down (re-applied on each map load)
RebalancedHorseArchers = false  # Rebalance Horse Archer stats
UncappedPeasants = false        # Remove peasant population cap
# AI siege behaviour toggles — applied on each map load
GlobalImprovedSiegeBehaviour = false
GlobalMoreAggressiveSiegeBehaviour = false
# Master switches for the game's advanced options. Auto-enabled whenever any advanced
# option above is set, so you normally don't need to touch these.
AdvancedOptionsEnabled = false
AdvancedSkirmishOptionsEnabled = false
# Override map restrictions — only takes effect when set to true
AllBuildingsAvailable = false
AllUnitsAllowed = false
AllTradeGoodsAllowed = false
AllProductionGoodsAllowed = false
[/code]
[list]
[*][b]Where they apply:[/b] skirmish, trails, the campaign and loaded saves. The game counts an advanced option (BetterHealers, FasterPeasants, ImprovedArabSwordsman, ImprovedFletchers, ImprovedLadderman, ImprovedSpearman, NerfEunuchs, RebalancedHorseArchers, UncappedPeasants) only while that mode's master switch is on: [b]AdvancedSkirmishOptionsEnabled[/b] in skirmish and trails, [b]AdvancedOptionsEnabled[/b] in the campaign. The game turns both off at the start of every campaign and trail mission (only the skirmish lobby and coop trails turn them on), so the mod turns both on itself, after the game's reset, whenever one of these options is true. You do not need to set them.
[*]Each session start logs the switches, e.g. [b][GameplayOptions] ImprovedSpearman (session start): master switches AdvancedOptions (campaign, editor) = True, AdvancedSkirmishOptions (skirmish, trails) = True (raised: the game had turned them off)[/b].
[*]Measured in game (a custom skirmish started by the windowless self-test): after the mod's session start both switches were on, and a Spearman with ImprovedSpearman ordered to attack used the game's improved run (running animation, speed bonus 1). With AdvancedSkirmishOptions off it did not (the situation in a regular trail before the mod turned the switch on); with the game set to the campaign rule, AdvancedOptions on made it run.
[/list]

[b]Pathfinding[/b]
[code]
[Pathfinding]
PathfindingMaxTilesConstraint = 2000  # Max tiles a unit can pathfind through. Higher = longer paths allowed.
[/code]

[b]Food Consumption[/b]
[code]
["Food Consumption"]
FoodConsumptionTickThreshold = 15000  # Ticks between food consumption evaluations. Higher = slower eating.
FoodConsumptionRate = 3               # Base rate multiplier for food consumption per tick.
[/code]

[b]Peasant Spawning[/b]
[code]
["Peasant Spawning"]
PeasantRespawnTickTargetValue = 4000  # Ticks before a new peasant spawns. Lower = faster spawning.
PeasantRespawnTickResetValue = 2000   # Tick counter reset value after a spawn.
CampPeasantsCap = 24                  # Max peasants waiting at the campfire. 0 = no cap.
[/code]

[b]Army Size[/b] (v2.10.0+)

How many units the whole map can hold: one shared pool for every player's troops, workers and animals. [b]-1 = the game's value: 3000[/b], or 10000 when Extreme troops is on. Allowed values: 1000 to 10000 (10000 is the size of the game's unit table; a higher value is lowered to 10000 with a warning).
[code]
["Army Size"]
UnitLimit = 10000  # default: 3000
[/code]
[list]
[*][b]Each player's troop limit comes from it.[/b] In skirmish and trails: (UnitLimit - 100) / number of players - 40. With the game's 3000 that is 322 troops per player with 8 players and 1410 with 2 players; with 10000 it is 1197 and 4910. In the campaign, free build and invasion the player's limit is UnitLimit itself. The game recomputes these limits every moment from UnitLimit, so they follow it.
[*]The troop limit blocks the human player's recruiting (barracks, mercenary post, engineers guild, tunnelers, Bedouin units). The AI is held back only by the shared pool, except in online multiplayer.
[*][b]Side effects above 3000:[/b] the game uses "more than 3000" as its own Extreme troops test, so some Extreme troops rules also apply: outposts use their Extreme timing, and a per-player meter (probably the Extreme power bar) fills three times faster.
[*]Applied at every session start (new game, trail / campaign map, loaded save) and put back to the game's value when the map is unloaded. A game saved with a raised limit keeps that limit when loaded.
[*]Lowering it below the number of units already on the map does not remove any unit; new units simply cannot appear until enough are gone.
[*]Multiplayer: every player needs the same value (host config sync sends the host's file to everyone). The value is part of the game's own state check, so a different value very likely ends in a desync.
[*]Not possible yet: a per-player troop limit beyond the formula above (it would need a hook on the game's per-tick limit function).
[*]The log line [b][UnitLimit] Unit limit 10000 (game 3000) (session start); read back 10000.[/b] confirms it.
[*]Measured in game (a custom skirmish with 2 players, started by the windowless self-test): UnitLimit = 4000 gave each player a troop limit of 1910 (1410 with the game's 3000), and the game did not switch to Extreme troops. In the map editor, with the unit limit set so that only 3 unit slots were free, 3 of 6 new units were created and the other 3 were refused.
[*][b]Very large armies (reported, not reproduced yet):[/b] a player with about 8000 units saw siege engines on towers fire without their firing / reloading animation; lowering UnitLimit made it go away. Measured in the windowless self-test with 8500 units (8290 of them on screen): the game ran 5 to 13 times slower, but about 9 in 10 animation steps of a unit still reached the screen, the same as with few units; at most about 10300 of the game's 30000 sprites were in use; and in a battle of 2124 archers and Arabian bows against 1000 Pikemen at most 112 of the game's 3000 projectile places were used. So none of these game limits is full at that size; the cause is not found yet.
[*][b]Safeguard (2.11.0+):[/b] if the game's 30000 sprites for map objects ever run out, the mod now adds 2000 more instead. With the game's own code a new unit then fails in the drawing code, and after 6 such frames the game stops (measured). Log: [b][SpritePool] Sprite pool 0 was empty: added 2000 objects[/b].
[/list]

[b]Building Limit[/b] (v2.11.0+)

How many buildings the human player may have in skirmish, trails and multiplayer. The game shares a building total out among the players: your own limit is that total / number of players - 1, so [b]1999 buildings with 2 players, 999 with 4 and 499 with 8[/b] at the game's total of 4000. Placing one more shows the "limit reached" message. [b]-1 = the game's value: 4000.[/b] Allowed values: 1000 to 32000.
[code]
["Building Limit"]
BuildingLimit = 32000  # default: 4000
[/code]
[list]
[*][b]The map-wide limit cannot be raised.[/b] All buildings of all players live in one game table with room for 4000; the game refuses new buildings when fewer than 20 places are left (siege tents can still be placed while 11 or more are free, a tunnel while 3 or more are free). So all players together stop at about 3980 buildings, whatever this setting says. A raised BuildingLimit only lets you use more of that shared table: 32000 lets each player of up to 8 use all of it. The table is a fixed block in the game's memory and the game's code has its size built in, so no mod setting can make it bigger.
[*]Campaign and free build have no per-player share, only the map-wide limit, so this setting changes nothing there. If "limit reached" appears in the campaign, the map (all players together) is full.
[*]Only your own placements are checked against your share; the AI is not changed.
[*]Applied at every session start (new game, trail map, loaded save) and put back to the game's value when the map is unloaded. The check runs in the placing player's own game; in multiplayer, host config sync gives every player the host's value.
[*]The log line [b][BuildingLimit] Building limit 32000 shared among the players (game 4000) (session start); read back 32000.[/b] confirms it.
[*]Measured in game (windowless self-test, map editor, a Well clicked through the game's own placement path with the building counts set for the click): with the skirmish / trail rule and 2 players, 1998 own buildings were accepted and 1999 refused (the game's limit is 1999); with BuildingLimit = 32000 the same 1999 were accepted; with 1000, 498 were accepted and 499 refused; back at -1, 1999 were refused again. With fewer than 20 free places the click was refused in every case, also with 32000. With the campaign rule, 2000 own buildings were accepted.
[/list]

[b]Team Colors[/b] (v2.9.0+)

Changes a player colour: the team colour on units, lords, siege engines and flags, and the player's colour in chat, player names and the allies / score panels. One value per lobby colour (Red, Blue, Orange, Yellow, Purple, Grey, LightBlue, Green), not per player: whoever picks Blue in the lobby gets the Blue value. [b]-1 = keep the game's colour.[/b]
[code]
["Team Colors"]
Red = [255, 0, 0]   # [Red, Green, Blue], each 0-255
Blue = "#2050FF"    # or a hex string, in quotes
Yellow = -1         # default: [255, 210, 35] on units, [198, 195, 0] in the interface
[/code]
[list]
[*]The game uses different colours for units and for the interface (both are in each line's "# default:" note); your value is used for both.
[*]On units the game multiplies this colour into the cloth's shading, so units and chat can show the same value differently.
[*]Not changed: the minimap and the colour shields in the lobby.
[*]Applied in the menus and at every session start, no restart needed after editing; setting a colour back to -1 restores the game's colour at the next session start.
[*]A value outside 0-255 is clamped with a warning; an unreadable value is logged ([b][TeamColors] Red: ...[/b]) and that colour stays the game's. The log line [b][TeamColors] Applied (session start): Red=[255, 0, 0], ...[/b] confirms it.
[*]In multiplayer with host config sync, the host's colours are used by everyone in the lobby.
[/list]

[b]Apothecary Healing[/b] (UCP-style healing; v2.10.0+)

Every apothecary heals its owner's wounded soldiers and Lord standing near it, out of combat, like the Unofficial Crusader Patch's "Healer heals casualties". [b]Off by default:[/b] while HealPercent and HealHitPoints are both -1 the apothecary does what it does in the game (it only cures plague). Example with healing on:
[code]
["Apothecary Healing"]
HealPercent = 5         # -1 = off; % of the unit's max health per heal (up to 100, decimals allowed)
HealHitPoints = -1      # -1 = off; health points per heal (added to HealPercent if both are set)
RadiusTiles = 10        # how far from the apothecary's walls a unit is healed, in tiles
IntervalTicks = 100     # one heal every this many game ticks (minimum 1)
OutOfCombatTicks = 200  # a unit that hit or was hit (melee or projectile) waits this many ticks; 0 = heals during fights too
NeedsWorker = true      # true = only an apothecary that has its worker heals
[/code]
[list]
[*]Healed: soldiers (every unit you can recruit, mercenaries included) and the Lord, of the apothecary's owner only, standing within RadiusTiles of the building. Not healed: workers, siege engines, animals, allies' and enemies' units.
[*]Each heal adds HealPercent of the unit's max health plus HealHitPoints, never above max health; the health bar updates the way the game's own healing updates it. A unit near two apothecaries still heals once per interval.
[*]There is no walking healer: the Script Extender cannot drive the apothecary worker's own behaviour, so the building heals everyone in range at the same moment.
[*]"Out of combat" means: no melee hit and no projectile hit taken or dealt for OutOfCombatTicks. It counts from the last hit, so a unit in a long fight waits until the fight is over. Fire, disease, Eunuch fire pots and other damage do not count as combat.
[*]A switched-off apothecary never heals. With NeedsWorker = true an apothecary without its worker does not heal either.
[*]To stop healing in battle altogether, also set [b]BedouinHealMultiplier = 0[/b] in CrusaderDETweaker_GlobalMultipliers.cfg: Bedouin healers then heal nothing (or set single units to 0 in DamageMatrices\CrusaderDETweaker_BedouinHeal.csv).
[*]Applied at every session start (new game, trail / campaign map, loaded save). The log shows [b][ApothecaryHealing] On (session start): 5% of max health every 100 ticks within 10 tiles, ...[/b] and the first heal of each map ([b][ApothecaryHealing] First heal this map: ...[/b]).
[*]In multiplayer with host config sync, the host's values are used by everyone; every player's game heals the same units on the same ticks.
[/list]

[b]Skirmish Starting Troops[/b] (v2.10.0+)

The soldiers each player receives at the start of a custom skirmish, single player or multiplayer. The game delivers them in groups of up to 9 every 200 game ticks. One table per start option of the lobby: [b]Normal[/b], [b]Crusader[/b], [b]Deathmatch[/b]. [b]-1 = the game's number[/b] of that unit; 0 or more = exactly that many for every human player, whatever the lord (0 removes the unit). Maximum 1000.
[code]
["Skirmish Starting Troops"]
ApplyToAI = false   # true = AI lords get these numbers too, instead of the starting troops of their AI file

["Skirmish Starting Troops".Normal]
# Game (before the AI advantage scaling): European lord 5 Archer + 7 Spearman; Arabian lord 6 ArabianBow + 6 Slave; Bedouin lord 10 Skirmisher
Archer = 20         # 20 Archers for every human player
Spearman = -1       # the game's number (7 for a European lord, 0 for the others)
Knight = 4
[/code]
[list]
[*]Units: Archer, Crossbowman, Spearman, Pikeman, Maceman, Swordsman, Knight, Engineer, Monk, ArabianBow, Slave, Slinger, Assassin, HorseArcher, ArabianSwordsman, FireThrower, ArabianBallista, CamelLancer, BedouinHealer, Eunuch, Ambusher, Skirmisher, HeavyCamel, Sapper, Demolisher (the 25 kinds the game's own delivery can hand out).
[*]The comment above each table lists the game's own numbers, read from the game at launch. The game scales them with the lobby's AI advantage setting; a number you set is used as it is.
[*]Not changed: trails and their missions, campaign missions, and loading a saved game.
[*]Multiplayer: everyone needs the same values; host config sync sends this file to the players.
[*]The log shows every skirmish start: [b][Skirmish Starting Troops] Normal start: player 1 (human): Archer 5 -> 20; player 2 (AI) unchanged (ApplyToAI = false)[/b], or why nothing was changed. If a game update moves the troop table the setting switches itself off and the log says so.
[*]How it works: at every skirmish start the game fills a troop queue for each player from its table (humans) or the AI file (AI lords); the mod replaces the numbers you set in that queue right after the game filled it. Measured in a real skirmish: with Archer = 3, Spearman = 0, Knight = 2 the human player received exactly 3 Archers, no Spearmen and 2 Knights (the game: 5 Archers + 7 Spearmen), while the AI lord kept its own troops.
[/list]

[b]Trade Prices[/b]

Override the market buy/sell price for individual goods. [b]0 = use the game's default price[/b] (no override). Requires a Trade Post. Re-applied at every session start: new game, trail / campaign map, and loading a saved game (v2.6.5+; earlier versions skipped loaded saves). Every applied price is logged with a read-back from the game, e.g. [b][Trade Prices] STORED_BOWS: buy 155 -> 52, sell 75 -> 25 (read back 52/25)[/b].
[code]
["Trade Prices".STORED_WOOD_PLANKS]
BuyPrice = 0   # default: 20  — gold paid when buying
SellPrice = 0  # default: 5   — gold received when selling
[/code]
Buy and sell prices are configured independently. Setting only one leaves the other at the game default.

[b]Game default prices:[/b]
[code]
Good                   Buy   Sell
STORED_WOOD_PLANKS      20      5
STORED_RAW_HOPS         75     40
STORED_STONE_BLOCKS     70     35
STORED_IRON_INGOTS     225    115
STORED_PITCH_REFINED   100     50
STORED_RAW_WHEAT       115     40
STORED_FOOD_BREAD       40     20
STORED_FOOD_CHEESE      40     20
STORED_FOOD_MEAT        40     20
STORED_FOOD_FRUIT       40     20
STORED_FOOD_ALE        100     50
STORED_FLOUR           160     50
STORED_BOWS            155     75
STORED_CROSSBOWS       290    150
STORED_SPEARS          100     50
STORED_PIKES           180     90
STORED_MACES           290    150
STORED_SWORDS          290    150
STORED_LEATHER_ARMOUR  125     60
STORED_METAL_ARMOUR    290    150
[/code]

[b]Auto Trade[/b]

Sets the market's auto-trade for a good at every session start and when your Marketplace is built. [b]Single player only:[/b] in multiplayer the file is not applied (it would change your own game only and break the match); use the market there. Every value is [b]-1 = no override[/b] by default (2.11.5): what you set in the market stays.
[list]
[*][b]Enabled[/b] - true / false switches auto-trade for this good on / off; -1 leaves the good alone (BuyLevel and SellLevel are then ignored)
[*][b]BuyLevel[/b] - auto-buy when stock falls BELOW this amount (0 = no buying); -1 = keep the market's value
[*][b]SellLevel[/b] - auto-sell when stock rises ABOVE this amount (0 = no selling); -1 = keep the market's value
[/list]
Before 2.11.5 every good was written as Enabled = false, BuyLevel = 0, SellLevel = 0, which switched off auto-trade set in the market. At the next launch exactly that old default is changed to -1 in your file; any other value you wrote is kept.
[code]
["Auto Trade".STORED_WOOD_PLANKS]
Enabled = -1
BuyLevel = -1
SellLevel = -1

["Auto Trade".STORED_SWORDS]
Enabled = true
BuyLevel = 10   # buy swords when you have fewer than 10
SellLevel = 0
[/code]


[size=5][b]3. CrusaderDETweaker_Units.toml[/b][/size]
[b]Per-unit stats[/b] — one section per unit type. Each numeric stat defaults to [b]-1[/b] = "use the game default": the mod leaves that stat unchanged. The game's current value is shown in the [b]# Default:[/b] comment, refreshed every launch. Set any real number to override.

[code]
[CHIMP_TYPE_KNIGHT]
Health = -1 # Default: 20000       # -1 = use game default; set a number to override
Speed = -1 # Default: 1
GoldCost = 5000 # Default: 40       # example override: 5000-gold Knights
WeaponType = "STORED_SWORDS"       # equipment requirements are set directly (no -1); "NONE" = no weapon needed
ArmorType = "STORED_METAL_ARMOUR"  # "NONE" = no armour needed (gold-only hire, like Arabian mercenaries)
RequiresHorse = true               # hiring needs a free stable horse; the unit occupies that slot
MaxCount = 20                      # cap (separate convention: -1 = unlimited, 0 = disabled)

[CHIMP_TYPE_ARCHER]
Health = -1 # Default: 2500
Speed = -1 # Default: 1
GoldCost = -1 # Default: 12
WeaponType = "STORED_BOWS"
AttackRange = -1 # Default: <game value>   # tiles; ranged units only (2.8.0)
EngageRange = -1 # Default: <game value>   # tiles; ranged units only
MaxCount = -1                      # -1 = unlimited (default)
[/code]

[b]Note:[/b] [b]-1[/b] means "don't touch this stat" — only stats you give a real number are overridden. (Existing configs migrate automatically: a value that equals its default becomes -1; your genuine overrides are kept.) This is the same idea as Trade Prices' [b]0 = use default[/b], using -1 because 0 is a valid stat value.

[b]Available Properties:[/b]
[list]
[*][b]Health[/b] — Unit max health
[*][b]Speed[/b] — Movement delay, [b]0 to 30, smaller = faster[/b] (0 = fastest). It is the number of game ticks a unit waits between steps (the Catapult's 6 is the slowest value in the unmodded game). Values above 6 need 2.9.0 or newer (the Script Extender's own limit is 6; the game has none). A change applies to units created after the game starts: units already on the map or in a saved game keep the speed they were created with. Workers, animals, the lord and miners switch to the game's own speeds while working, so for them Speed only sets the starting value. Engineers keep their Speed in every task (2.11.3 or newer): Speed + 1 while they carry something or, for the computer's Engineers, in one of its AI roles, the same difference as the game's 1 and 2. Siege engines (Catapult, Siege Tower, Battering Ram, Portable Shield) use it while they move. Trebuchet, Mangonel and Ballista do not move and have no Speed.
[*][b]GoldCost[/b] — Recruitment cost (Crusader recruitable units only)
[*][b]WeaponType[/b] — Weapon resource: STORED_SWORDS, STORED_BOWS, STORED_CROSSBOWS, STORED_PIKES, STORED_MACES, STORED_SPEARS, or [b]"NONE"[/b] for no weapon requirement (gold-only hire, like the Arabian mercenaries). Deleting the line does NOT remove the requirement: a missing key means "use the game default" and the line is re-added on the next launch.
[*][b]ArmorType[/b] — Armor resource: STORED_METAL_ARMOUR, STORED_LEATHER_ARMOUR, or [b]"NONE"[/b].
[*][b]KnightRunSpeedBonus / ArabHorsemanRunSpeedBonus / BedouinCamelLancerRunSpeedBonus / BedouinHeavyCamelRunSpeedBonus[/b] (only in that unit's section) — how much faster the mounted unit is while it runs. [b]Higher = faster[/b], the opposite of Speed; the game's value is 2 for all four. 0 = walking pace. Gains get smaller as the value rises (traced in the game code). Values of 32768 and above count as negative and stop the unit while it runs, so stay well below that. It does not change a normal move order: a Knight walked 20 tiles in the same time at 0, 2 and 8 (311-315 ticks, measured in game); the game applies the bonus only in one AI state of the unit.
[*][b]ShieldHealth[/b] — Bedouin Demolisher only: shield durability (game default 40000). The game stores it in 16 bits, so [b]65535 is the maximum[/b]; a larger value is clamped to 65535 and a warning is logged.
[*][b]RequiresHorse[/b] — When true, hiring needs a free stable horse and the unit occupies that stable slot until it dies. Add [b]RequiresHorse = true[/b] to any recruitable unit's section: Barracks units are checked by the game itself, Mercenary Post units (Horse Archer, Camel Lancer, Heavy Camel, ...) by the mod at hire time (the hire is refused when no horse is free; a batch request is trimmed to the free horses). The Mercenary Post hover shows no horse icon - that UI is hard-wired to the Barracks. Multiplayer (2.11.6, not yet tested in a two-PC match): every player's game links the units of every human player to their stables in the same way, so the stables stay the same in every game (before, each game linked only its own player's units). Like every other stat it returns to the game's value when you leave a host-synced lobby or remove the line (2.11.8; before, a unit once set to true kept needing a horse until the game was restarted).
[*][b]GoodYieldMultiplier[/b] (workers only, new in 2.10.0) - how many goods a worker carries back per work cycle, as a multiple of the game's amount: [b]2[/b] = twice as much, [b]0.5[/b] = half, [b]-1[/b] or [b]1[/b] = the game's amount. Greater than 0, at most 100. Fractions add up over the trips: 1.25 on a trip of 3 gives 3, 4, 4, 4. The game's productivity bonus is added on top of the multiplied amount, and one trip is at most 32767. Workers: Woodcutter, Fletcher, Hunter, Quarry Grunt (stone), Pitchman, Wheat / Hops / Apple / Dairy farmer, Miller, Baker, Brewer, Poleturner, Blacksmith, Armourer, Tanner, Miner (iron; [b]CHIMP_TYPE_MINER2[/b]). The Quarry Mason, the quarry Ox and [b]CHIMP_TYPE_MINER1[/b] never deliver goods themselves, so they do not get the setting. Measured in game: a Woodcutter with GoodYieldMultiplier = 2 carried 24 planks instead of 12, and the Stockpile gained exactly 24 wood. [b]Quarry Grunt and Miller (fixed in 2.11.1; before, both settings did nothing):[/b] the quarry's stone reaches the Stockpile on its ox, 8 stones per trip in the game, and the Quarry Grunt's multiplier now sets that load (3 = 24 stones per ox trip, plus the productivity bonus). The ox only leaves with 8 or more, so below 1 an ox trip still carries 8. The Miller now delivers its multiplied flour (3 = 3 bags per trip); the game itself always delivers exactly 1, so while the Miller's multiplier is not 1 the productivity bonus reaches the Miller as well. Measured in game: an ox trip delivered 8 stones with the game's value and 24 with GoodYieldMultiplier = 3 (2.11.0: 8); a Miller trip delivered 1 flour with the game's value and 3 with 3 (2.11.0: 1). [b]With APIShared (2.11.14):[/b] Serpens66's APIShared (0.52 or newer) takes over the Miller's flour pickup and drop-off in the game's code, so the mod hands the Miller's multiplier to APIShared's worker production service instead (log: "GoodYieldMultiplier 3 handed to APIShared"). APIShared multiplies the Miller's flour output of 1 (3 = 3 bags per trip; fractions add up over the trips) without the productivity bonus, and a changed value applies from the next map start. If APIShared reports it cannot start a map with the value, the mod withdraws it so the map still starts; the Miller then delivers 1 flour and the log says why. In 2.11.13 and older the Miller's multiplier did nothing while APIShared was installed. The other workers, the Quarry Grunt included, are not affected by APIShared (measured with APIShared 0.84.0).
[*][b]MaxCount[/b] — Limit on units of this type alive at once for the local player. [b]-1[/b] = unlimited (default), [b]0[/b] = disabled (cannot be recruited at all), [b]>0[/b] = max alive at once. Recruiting at/over the cap is refused up front (no gold spent); a request for more than the remaining room is trimmed to fit. A value typed into the lobby tab replaces this one (see "Limits in the lobby (MaxCount)"). [b]Siege engines[/b] (2.11.4): placing a siege tent, or a Mangonel / Ballista on a tower, is refused once your engines of that type plus your tents still being built reach MaxCount, so no gold is spent on an engine that would be removed. [b]Multiplayer[/b] (2.11.4, not yet tested in a two-PC match): recruiting and placement over your MaxCount are refused in your own game, as in single player. A unit that appears without being recruited (a siege engine leaving its tent) is removed in every player's game for every human player, but only with a value that is the same for everyone: a lobby value, or the host's file while "Players who join use my configs" is on. Your own file's value alone does not remove such units in multiplayer (the log says so once per unit type), because removing a unit in one player's game only would make the games go out of sync.
[*][b]AttackRange[/b] (ranged units only, new in 2.8.0) - how far the unit picks targets and, for normal arrows, bolts, stones and siege shots, how far the projectile flies, in [b]map tiles[/b]. The [b]# Default:[/b] comment shows the game's current range. Maximum 32767 (larger values are clamped with a warning). Units: Archer, Arabian Bow (Arab archer), Horse Archer, Crossbowman, Slinger, Fire Thrower (grenadier), Bedouin Ambusher, Bedouin Skirmisher, Catapult, Trebuchet, Mangonel, Ballista, Arabian Ballista. While [b]EngageRange[/b] is -1, the distance at which idle units react is scaled with AttackRange (game value x your AttackRange / game AttackRange), so a higher AttackRange really makes idle soldiers start shooting from farther away (2.9.1).
[*][b]AttackRange on siege engines[/b] (fixed in 2.11.0, GitHub #5) - the Catapult, Trebuchet, Mangonel, Ballista and Arabian Ballista now fire from your AttackRange, higher or lower than the game's. Before, the game's own range (Catapult 75, Trebuchet 85, Mangonel 70, Ballista 85, Arabian Ballista 54 tiles) still decided when they fired, so a raised value did nothing and a lowered one did nothing against buildings. For engines AttackRange is [b]1 to 127[/b] tiles (a larger value is lowered to 127, with a warning in the log). Measured in game (engine crewed by Engineers, enemy target due east, distance of the first shot): Catapult 75 tiles with the game's range, 90 with AttackRange 90, 70 with AttackRange 70; Trebuchet 85, 100 with 100; Mangonel 70, 85 with 85; Ballista 85, 100 with 100; Arabian Ballista 54, 77 with 77. Before the fix every one of them still fired from its game range. Limits: Catapults and Trebuchets owned by the computer pick their targets in their own code, which AttackRange does not change (not tested: in the map editor a computer-owned Catapult did not fire at all). A Mangonel of a human player only aims at Engineers and siege engines on its own (game behaviour); give it an order for anything else.
[*][b]EngageRange[/b] (ranged units only, new in 2.8.0, reworked in 2.9.1) - in [b]map tiles[/b]: how far away an enemy can be when an idle unit notices it and starts to engage. The [b]# Default:[/b] comment shows the game's value: 50 tiles for archers, crossbowmen, Arabian bows, slingers, fire throwers and skirmishers, 54 for horse archers and Bedouin heavy camels; for the siege engines see below. [b]-1[/b] = the game's value, scaled with AttackRange when you set one. EngageRange does not change how far the unit can shoot: an enemy noticed beyond AttackRange is only shot once it comes within AttackRange (measured: EngageRange 80 with the game's AttackRange 54 still first shot at 48 tiles). An idle unit never walks toward an enemy because of EngageRange. Measured with an idle Crossbowman and an enemy that does not move: AttackRange 62 / EngageRange 58 shot at 56, 58 and 60 tiles and ignored the enemy at 62, 64 and 66; AttackRange 58 / EngageRange 62 shot at 56 and 58 and ignored it from 60 on. So a unit reacts a little beyond its EngageRange (the game's second check is 8 percent farther), but only shoots within AttackRange. Maximum 4000 tiles. Units: Archer, Arabian Bow, Horse Archer, Crossbowman, Slinger, Fire Thrower, Bedouin Skirmisher, Bedouin Heavy Camel, Ballista, Arabian Ballista, Mangonel. [b]Siege engines that aim on their own (Ballista, Arabian Ballista, Mangonel; 2.11.2):[/b] EngageRange is how far the engine aims and shoots on its own, at most its AttackRange (it cannot fire farther, so a larger value is lowered to AttackRange, with a warning in the log). The [b]# Default:[/b] shows that distance with the game's values: Ballista 85, Arabian Ballista 54, Mangonel 70. With -1 the engine aims on its own as far as its AttackRange reaches. Measured in game (an idle engine crewed by Engineers, an enemy moved closer one tile at a time, distance of the first shot): Arabian Ballista with AttackRange 75 / EngageRange 75: 75 (2.11.1: 45), with 75 / 60: 60 (2.11.1: no shot down to 40); Mangonel with AttackRange 67: 67 with EngageRange -1 and with 67, 55 with EngageRange 55 (2.11.1: 67, it had no EngageRange); Ballista with EngageRange 70: 70; with the game's values 85, 54 and 70. The Catapult and Trebuchet have no such check in the game's code, so they do not get the setting.
[*][b]BuildingDamage[/b], [b]FortificationDamage[/b], [b]WallDamage[/b] (new in 2.12.0, contributed by CrynCara) - damage one hit of this unit does to buildings, to towers and gatehouses, and to walls. [b]-1[/b] = the game's value, otherwise [b]1 to 30000[/b]. 0 is not offered (with any structure damage multiplier other than 1.0 a hit of 0 became 1), and neither are very large values (the game adds ten times every hit to a running total). Offered only where the game has its own constant for the unit (for example no FortificationDamage for archers and spearmen). The structure damage multipliers still apply on top. Tested in game for BuildingDamage (an Apothecary) and FortificationDamage (a Round Tower); gatehouses and walls are not confirmed yet (in the test a Pikeman's hits on a small stone gatehouse did 0 with any value, as in the unmodded game, and the test could not order an attack on a wall). See "Settings that change the game's code" below.
[*][b]Running[/b] (new in 2.12.0, contributed by CrynCara) - [b]"game"[/b] (default), [b]"always"[/b] or [b]"never"[/b]. [b]RunStrength[/b] 1 to 4, [b]-1[/b] = the unit's own run value: the run speed bonus above for Knights, Arab Horsemen, Camel Lancers and Heavy Camels (game value 2), 1 for every other unit. Value n gives n+1 steps per speed+n+1 ticks, so slow units gain more than fast ones. With Running = "game" a RunStrength only affects running the unit starts by itself (a Knight's charge, for example). Units with run frames also show them while they run toward an attack (on a plain move order they move at the run speed with their usual frames); the others only get faster. How it works: on every movement tick of a configured unit the mod sets the unit's run value and, for units with run frames, its animation; "never" makes the unit walk. Values the game uses for special states (a Tunneler digging, for example) are left alone. [b]Saves:[/b] a unit that was running when the game was saved can keep running after loading with Running = "game" until its next order or change of task, when the game's own code sets the run value again (read from the game's code; the self-test checks a switch from "always" to "game" within one session, loading a real save was not tested).
[/list]

[b]Settings that change the game's code (BuildingDamage, FortificationDamage, WallDamage, Running, RunStrength, SiegeProjectileDamage.csv; 2.12.0):[/b]
[list]
[*]They rewrite fixed places in the game's code and only work with the game version they were made for (Steam build 24816905). After a game update, or when another mod already changes one of those places, this PC refuses them and plays the game's values: [b]LogOutput.log[/b] has an ERROR at every map start naming each refused setting, and in a multiplayer lobby the Crusader DE Tweaker tab says so, because this PC's match then differs from the other players'.
[*]The code is changed only when the game starts and between maps (before a map or a save loads), never during a match. Values received from a lobby host (host config sync) therefore reach the game's code at the next map start; the log says so.
[*]A setting left at -1 (or, in the CSV, at the game's own value) does not change the game's code at all.
[/list]

[b]Range notes (AttackRange / EngageRange):[/b]
[list]
[*]They apply to the listed ranged unit types only; melee units do not get the settings.
[*]Each applied range is logged, e.g. [b][AttackRange] CHIMP_TYPE_ARCHER: 80 tiles (game default 54); Script Extender reports 80.[/b] and [b][EngageRange] CHIMP_TYPE_ARCHER: idle units notice enemies within 80 tiles (game 50; from EngageRange 80)[/b].
[*]How it works (2.9.1): AttackRange goes through the Script Extender. EngageRange is written into the game's own distance checks for that unit type, because the Script Extender's engage-range function missed the check idle units use (they kept reacting at 50 tiles) and crashed the game for the Crossbowman and Bedouin Heavy Camel. The game's small gap between engaging and giving up is kept.
[*]Special projectile modes and some unusual unit behaviour can ignore AttackRange in part (Script Extender limitation).
[*]Not exposed on purpose: the Script Extender's "interact range" (it only changes the player's click/UI check, not what units do, and large values overflow inside the Script Extender).
[*]Like every other stat, they follow the host in multiplayer (host config sync) and are put back to your own values, or the game default, when you leave.
[/list]

[b]Note:[/b] Damage against units is not set here: it is controlled by the CSV matrices below. Only the damage a unit does to structures (BuildingDamage, FortificationDamage, WallDamage) is in this file.


[size=5][b]4. CrusaderDETweaker_Structures.toml[/b][/size]
[b]Per-structure stats[/b] — one section per building type.

[code]
[STRUCT_BARRACKS]
Health = -1 # Default: 400        # -1 = use game default; set a number to override
GoldCost = -1 # Default: 15
MaxCount = -1                     # -1 = unlimited (default)

[STRUCT_HOVEL]
Health = -1 # Default: 100
WoodCost = 3 # Default: 6          # example override: cheaper Hovels
HousingPopulationSpace = -1 # Default: 8
MaxCount = 3                      # cap: limit Hovels to 3
[/code]

Same as units: each numeric stat defaults to [b]-1[/b] = "use the game default" (unchanged); set a real number to override. Cost properties with a default of 0 are omitted for cleanliness — you can add them manually (e.g. [b]StoneCost = 10[/b]) and the mod will apply them.

[b]Available Properties:[/b] Health, GoldCost, WoodCost, StoneCost, IronCost, PitchCost, HousingPopulationSpace, MaxCount

[b]Stockpile[/b] ([b][STRUCT_GOODS_YARD][/b], new): free in the game. Its section has only the five costs ([b]GoldCost[/b], [b]WoodCost[/b], [b]StoneCost[/b], [b]IronCost[/b], [b]PitchCost[/b], each [b]-1 # Default: 0[/b]); no Health, housing or MaxCount. With a cost set, placing a Stockpile costs it like any other building, and the build menu shows the cost. Measured in game: with GoldCost = 20 and WoodCost = 5, placing a Stockpile took exactly 20 gold and 5 wood.

[b]MaxCount[/b] for buildings: [b]-1[/b] = unlimited (default), [b]0[/b] = disabled, [b]>0[/b] = max placed at once. Unlike units, building placement is refused [b]up front[/b] (like the game's own placement rules) — no resources are spent, and loading a save never removes buildings you already had.

[b]Note:[/b] Wall costs are controlled by [b]LowWallCostMultiplier[/b] and [b]HighWallCostMultiplier[/b] in the CFG file, not here.


[size=5][b]5. CSV Damage Matrices[/b][/size]
[b]Surgical damage overrides[/b] — override specific attacker vs. defender pairs.

[b]Tip:[/b] Open CSV files in Excel or Google Sheets — they're hard to read as plain text.

[b]MeleeDamage.csv[/b] — Melee damage: rows = defender, columns = attacker
[code]
,CHIMP_TYPE_KNIGHT,CHIMP_TYPE_SWORDSMAN,CHIMP_TYPE_ARCHER
CHIMP_TYPE_KNIGHT,50,80,80
CHIMP_TYPE_SWORDSMAN,50,100,100
CHIMP_TYPE_ARCHER,25,25,25
[/code]

[b]RangedDamage.csv[/b] — Projectile damage: rows = defender, columns = projectile type (Arrow, Bolt, Slinger, Javelin)
[code]
,Arrow,Bolt,Slinger,Javelin
CHIMP_TYPE_KNIGHT,150,2500,150,200
CHIMP_TYPE_ARCHER,2500,2500,2500,2500
[/code]

[b]Other matrices[/b] follow the same row/column format:
[list]
[*][b]EunuchAoeDamage.csv[/b] — Eunuch AOE damage per defender unit
[*][b]BallistaDamage.csv[/b] — Ballista projectile damage. The game has no per-unit value here: the [b]Default[/b] row applies to every unit not listed (all soldiers and engineers), and the other rows are siege engines and portable shields.
[*][b]UnitFireDamage.csv[/b] — Fire damage per unit type
[*][b]BedouinHeal.csv[/b] — Heal amount from Bedouin healers per unit type
[*][b]BuildingFireDamage.csv[/b] — Fire damage per building type
[*][b]SiegeProjectileDamage.csv[/b] — damage of one Mangonel, Catapult or Trebuchet stone per target unit (columns [b]Mangonel[/b], [b]Catapult[/b], [b]Trebuchet[/b]). Generated with the game's values. A cell at the game's value or [b]-1[/b] keeps the game's own result; only other values change the game's code (see "Settings that change the game's code" above). [b]Instant kill:[/b] a value above 20000 kills the unit at once whatever the number (the game's 30000, its value for most units, does exactly that). That threshold is the game's Ballista damage to Battering Rams and Siege Towers, so changing that row of BallistaDamage.csv moves it for stones too. Ballista bolts stay in BallistaDamage.csv.
[/list]

[b]Note:[/b] CSV files are only generated if missing. Existing files are never overwritten — your edits are safe.


[size=5][b]Multiplayer: host config sync[/b][/size]
[b]New in 2.7.0, not yet tested in a real multiplayer match.[/b] In a multiplayer lobby, everyone plays with the [b]host's[/b] Crusader DE Tweaker configs. Nobody has to copy config files before a match.

[b]What is sent:[/b] the host's Units, Structures and GameplaySettings files, all 8 damage matrices, and the [b][Multipliers][/b] values of the CFG file ([b][Debug][/b] stays local). The host's files as they were when the host started the game: after editing configs, the host restarts the game before opening the lobby. Since 2.11.9 the host also plays exactly those launch-time files while hosting with sync on (a copy in [b]{GameDir}\BepInEx\config\CrusaderDETweaker\HostSnapshot\[/b]), so an edit made after starting the game can no longer give the host other values than the players.

[b]The switch:[/b] open the lobby's [b]Mod Options[/b] window, tab [b]Crusader DE Tweaker[/b]. [b]Players who join use my configs[/b] is on by default and only the host can change it; players see it greyed out. Turning it off (or on) in the lobby takes effect for everyone immediately.

[b]Your own files are never changed.[/b] A player's copy of the host's files is stored in [b]{GameDir}\BepInEx\config\CrusaderDETweaker\HostSync\[/b] and used only for that lobby's matches. The multiplier values are applied in memory, the CFG file is not saved. When you leave the lobby, the match ends, or the host turns sync off, your own configs apply again, no restart needed. One exception: a GameplaySettings value your own file leaves at "no override" (a [b]false[/b] gameplay option, a [b]0[/b] trade price) may keep the host's value until you restart the game.

[b]Versions:[/b] use the same Crusader DE Tweaker version on every PC. Host and players need the same major.minor version (2.7 and 2.8 do not work together), and since 2.11.9 a different patch version (2.11.9 and 2.11.10) works only when both play the same files the same way; otherwise the player's own configs apply and the tab says "these play differently". A host older than 2.11.9 does not say, so its configs are refused by 2.11.9 and later unless the version is exactly the same. [b]Since 2.11.11 the Script Extender checks this in the lobby:[/b] the mod tells it that it changes the game in multiplayer (NetworkMode 1), so a player who joins without Crusader DE Tweaker, with a different version of it, or a lobby whose host lacks it, gets the Script Extender's "missing mods!" message and cannot join (the log says which mod and versions). Before, the Script Extender treated the mod as client-side and let players with other versions, or without it, join. A host on an older version, or without the mod, sends nothing: everyone keeps their own configs.

[b]Status line[/b] in the tab:
[list]
[*][b]Using the host's configs for this lobby.[/b] - synced; the line below shows a short hash, the same one the host's log shows.
[*][b]Host has config sync turned off[/b] - everyone uses their own configs.
[*][b]Nothing received from the host[/b] - the host runs an older version (or no Crusader DE Tweaker), or has sync off.
[*][b]... were rejected (reason)[/b] / [b]incompatible Crusader DE Tweaker[/b] - your own configs apply; the reason is in the log.
[/list]
[b]In the log[/b] ([b]BepInEx\LogOutput.log[/b]) every step starts with [b][ConfigSync][/b]: "Packed your configs" (host, at launch), "Received the host's configs ... Verified OK", "Applied the host's configs", "match starting with the host's configs", "Reverted to your own configs". Include these lines in a bug report.

Single player and skirmish are not affected.


[size=5][b]Limits in the lobby (MaxCount)[/b][/size]
[b]New in 2.10.0.[/b] The [b]Crusader DE Tweaker[/b] tab of the [b]Mod Options[/b] window (the Script Extender's Mod Options button on the skirmish and multiplayer lobby screens) lists every recruitable unit and every building, each with a box (siege engines are not in the tab since 2.11.4, until a two-PC multiplayer test passes; set their MaxCount in the Units file):
[list]
[*][b]empty[/b] = use the MaxCount of the Units / Structures file
[*][b]-1[/b] = no limit in this lobby, even if the file has one
[*][b]0[/b] = not allowed
[*][b]a number[/b] = at most that many at once (units alive, buildings placed)
[/list]
[list]
[*]A value applies as soon as you leave the box, and works exactly like the file's MaxCount: recruiting over the limit is refused, building placement over the limit is blocked. Only your own (human) player is limited, as with the file values.
[*]In multiplayer only the host can type; players see the host's values (greyed out) and every player is limited by them, whether "Players who join use my configs" is on or off. When you leave the lobby your own values return.
[*]Your values are kept for the next game (the Script Extender stores them in [b]BepInEx\plugins\CrusaderDETweaker\LobbyModSettings\[/b]); the config files are not changed. Clear a box to go back to the file's value.
[*]The log shows [b][LobbyMaxCounts] Lobby MaxCount values (you): CHIMP_TYPE_KNIGHT=10, ...[/b] whenever they change.
[/list]


[size=5][b]Quick Tips[/b][/size]
[list]
[*][b]TOML and CSV changes require a game restart[/b]
[*][b]CFG changes also require a game restart[/b] (the file is read at game start)
[*][b]Delete a config file to reset it[/b] — it will be regenerated with defaults on next launch
[*][b]Multipliers stack[/b] — UnitMeleeDamageTakenMultiplier and StructureDamageTakenMultiplier both apply independently
[*][b]Minimum damage is always 1[/b] — setting multipliers to 0 still results in 1 damage
[*][b]Wall costs[/b] use multipliers in the CFG, not values in the TOML
[*][b]Auto Trade[/b] requires a Trade Post, is re-applied at every session start (including a loaded save) in single player, and -1 keeps the market's setting
[*][b]Check BepInEx\LogOutput.log[/b] in the game directory for errors
[/list]
