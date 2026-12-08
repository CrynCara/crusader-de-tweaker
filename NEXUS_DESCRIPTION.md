Version 2.12.0

Updated for SHC DE v2.8.2 and Script Extender 2.14.0 or newer!

[b]2.12.0: structure damage, running and siege stone damage per unit (by CrynCara)[/b]
[list]
[*][b]Structure damage per unit[/b]: BuildingDamage, FortificationDamage and WallDamage in the Units file set how hard each unit hits buildings, towers and gatehouses, and walls (1 to 30000, -1 = the game's value; tested in game on buildings and towers, gatehouses and walls not confirmed yet).
[*][b]Running per unit[/b]: Running = "game", "always" or "never", and RunStrength 1 to 4 (-1 = the unit's own run value, for example 2 for the Knight).
[*][b]Siege stone damage per target[/b]: the new CrusaderDETweaker_SiegeProjectileDamage.csv sets what a Mangonel, Catapult or Trebuchet stone does to each unit. Ballista bolts stay in the Ballista matrix.
[*]These three change the game's code, so they only work on the current Steam build of the game. On another build every value you set is refused: the log shows an ERROR at each map start and the lobby tab says which settings are off.
[*]Everyone in a lobby needs 2.12.0 (simulation version 4).
[/list]

[b]2.11.18: no more Script Extender error lines for unit 10000 and unit 0[/b]
[list]
[*][b]Fix: after loading a save, every rock or fire that hit a building wrote two Script Extender error lines[/b] to the log (GitLab #10 logs: "unit index out of range [10000/9999]"). The damage itself was never changed.
[*][b]Fix: when every unit slot was taken, each Knight the game could not spawn wrote two Script Extender error lines[/b] ("[0/9999]", "Could not find unit by id: 0").
[*]The missing firing and reloading animations of tower Ballistas and Mangonels at about 8000 units (GitLab #10) are not fixed yet.
[/list]

[b]2.11.4 to 2.11.14: multiplayer fixes and APIShared (not yet tested in a two-PC match)[/b]
[list]
[*][b]Miller with APIShared[/b] (2.11.14): with Serpens66's APIShared installed, the Miller's GoodYieldMultiplier now works through APIShared's worker production service (before, it did nothing while APIShared was installed). 3 = 3 bags of flour per trip, from the next map start.
[*][b]Works with Script Extender 2.15[/b] (2.11.3 and older stop at the start of a game on Script Extender 2.15).
[*][b]Works with APIShared's shared recruit hook[/b] (2.11.12): with Serpens66's APIShared installed, the recruit limits (MaxCount, RequiresHorse) register on its shared GameAction events instead of a second hook on the same game command; without it, nothing changes. CFG [Compatibility] GameActionHook = Own keeps the old hook. 2.11.13 makes the APIShared lookup reliable.
[*][b]Everyone in a lobby needs the same Crusader DE Tweaker version[/b] (2.11.11): the Script Extender now refuses a player with another version or without the mod ("missing mods!").
[*][b]Siege engine MaxCount[/b] (2.11.4): placing a siege tent (or a Mangonel / Ballista on a tower) over the cap is refused; in multiplayer a spawned engine is removed in every player's game, never in one only. Siege engines left the lobby MaxCount boxes until a two-PC test.
[*][b]Auto Trade[/b] (2.11.5): -1 = keep what you set in the market (the new default; the old false / 0 / 0 default is converted); single player only.
[*][b]RequiresHorse[/b] (2.11.6, 2.11.8): stable slots are linked the same way in every player's game; the setting goes back to the game's value when you leave a host-synced lobby.
[*][b]Recruits[/b] (2.11.7): UnitHealthMultiplier and stable links reach recruited units on the game tick, the same in every game.
[*][b]Host config sync[/b] (2.11.9): the host plays exactly the files it sent; a player on a version that plays the same files differently is refused.
[*][b]Quieter and closer to the game[/b] (2.11.10): no log line per Demolisher / Sapper hit; with all structure multipliers at 1.0 building damage is the game's own; killing-pit Damage uses the Script Extender's value; the CFG file is read at game start (restart after editing it).
[/list]

[b]2.11.3: Engineer Speed is no longer replaced while Engineers work[/b]
[list]
[*][b]Fix: the Engineer's own code no longer replaces its Speed[/b] (Nexus report and GitHub #6: the computer's siege Engineers still ran ahead at the game's speed). Before, Speed only set the speed an Engineer was created with; the Engineer's own code then used the game's 1 (2 while carrying, and 2 for one AI role of the computer's Engineers). Now those use your Speed (Speed + 1 while carrying or in that AI role). Speed 1 or -1 leaves the game's code as it is.
[/list]

[b]2.11.2: EngageRange for the Ballista, Arabian Ballista and Mangonel[/b]
[list]
[*][b]EngageRange now sets how far these engines aim and shoot on their own[/b], at most their AttackRange (GitHub #5 follow-up). Fix: an EngageRange on the Arabian Ballista made it shoot from much closer (AttackRange 75 / EngageRange 75 shot at 45 tiles; now 75). New: the Mangonel has EngageRange too (AttackRange 67 / EngageRange 55: first shot at 55). The # Default: shows how far each aims on its own with the game's values: Ballista 85, Arabian Ballista 54, Mangonel 70.
[/list]

[b]2.11.1: GoodYieldMultiplier for the Quarry Grunt and the Miller[/b]
[list]
[*][b]Fix: GoodYieldMultiplier on the Quarry Grunt and the Miller now reaches the Stockpile[/b] (it did nothing before). The quarry's ox now carries 8 x the multiplier per trip (3 = 24 stones; at least 8, the ox only leaves with 8 or more), and the Miller delivers 1 x the multiplier flour per trip (3 = 3 bags). Measured in game: 24 stones and 3 flour per trip at 3 (8 and 1 before).
[/list]

[b]2.11.0: Siege engines fire from AttackRange; building limit; Script Extender 2.14.0 required[/b]
[list]
[*][b]Fix: siege engines now fire from their AttackRange[/b] (Catapult, Trebuchet, Mangonel, Ballista, Arabian Ballista; GitHub #5). Before, the game's own range still decided when they fired. Measured: a Catapult with AttackRange 90 first fired at a building 90 tiles away (75 before the fix). For engines AttackRange is 1 to 127 tiles.
[*][b]New: building limit[/b] (GameplaySettings, ["Building Limit"] BuildingLimit, 1000-32000, game 4000): the total the game shares out among the players, so your own limit in skirmish, trails and multiplayer goes up (2 players: 15999 instead of 1999 with 32000). The map-wide table of 4000 buildings cannot grow.
[*][b]Safeguard: an empty sprite pool no longer stops the game[/b] with very many units on the map: the mod adds 2000 more sprites instead.
[*][b]Script Extender 2.14.0 or newer is now required[/b]: on 2.13.1 the apothecary healing failed in every heal pass. On an older Script Extender the mod now refuses to load and says so in the log.
[/list]

[b]2.10.0: Apothecary healing, lobby limits, Stockpile cost, worker yield, starting troops, army size[/b]
[list]
[*][b]New: apothecary healing[/b] (GameplaySettings, ["Apothecary Healing"], off by default): each apothecary heals its owner's wounded soldiers and Lord nearby, out of combat, like the Unofficial Crusader Patch. Set how much, how far, how often and how long after a fight. [b]BedouinHealMultiplier = 0[/b] now really switches Bedouin healing off.
[*][b]New: unit and building limits (MaxCount) in the lobby[/b]: the Crusader DE Tweaker tab in the lobby's Mod Options has a box for each unit and building; the host's values apply to everyone.
[*][b]Fix: MaxCount allowed one unit too many[/b] when the game spawns units instead of recruiting them.
[*][b]New: the Stockpile can cost resources[/b] (Structures file, [STRUCT_GOODS_YARD]). Measured: a Stockpile set to 20 gold + 5 wood took exactly that.
[*][b]New: GoodYieldMultiplier[/b] (Units file) for the 17 worker types: how many goods a worker carries back per trip. Measured: a woodcutter at 2 delivered 24 wood instead of 12.
[*][b]New: skirmish starting troops[/b] (GameplaySettings, ["Skirmish Starting Troops"]): the soldiers each player gets at the start of a custom skirmish, per start option. Measured in a real skirmish: exactly the configured 3 archers + 2 knights instead of the game's 5 archers + 7 spearmen.
[*][b]New: army size[/b] (GameplaySettings, ["Army Size"] UnitLimit, 1000-10000, game 3000): how many units the whole map can hold, which also raises each player's troop limit in skirmish (2 players: 1910 instead of 1410 with 4000).
[*][b]Fix: decimal values are always written with a dot[/b] in the config files, also on Windows set to a language with a decimal comma (contributed by Serpens66, thank you).
[*][b]Fix: gameplay options now apply in regular trails and the campaign[/b]: the game switches its advanced options off at every new map; the mod switches them back on (measured with ImprovedSpearman).
[/list]

[b]2.9.1: Ranges work; Crossbowman crash fixed[/b]
[list]
[*][b]Fix: a higher AttackRange now makes ranged units start shooting from farther away.[/b] Idle soldiers used to react only within 50 tiles whatever you set; the mod now changes that distance in the game itself. With EngageRange left at -1 it grows with AttackRange, so AttackRange alone is enough. Measured in game: an idle Archer with AttackRange 80 shot and hit an enemy 72 tiles away (game: 48); a Crossbowman with AttackRange 80 + EngageRange 80 went from 48 to 72 tiles.
[*][b]Fix: an EngageRange on the Crossbowman, Bedouin Heavy Camel or Arabian Ballista no longer crashes the game, and now works.[/b]
[*]EngageRange = how far away an idle unit notices an enemy (game: 50 tiles for most archers, 54 for horse archers and heavy camels, 85 for ballistas; the # Default: comment now shows the real value). It does not change how far the unit can shoot: that is AttackRange.
[*]Every applied AttackRange / EngageRange is written to BepInEx\LogOutput.log.
[/list]

[b]2.9.0: Team colors; Speed above 6[/b]
[list]
[*][b]New: change the player colours.[/b] GameplaySettings file, section ["Team Colors"]: one value per lobby colour (Red, Blue, Orange, Yellow, Purple, Grey, LightBlue, Green), as [R, G, B] with 0-255 values (Red = [255, 0, 0]) or a hex string (Red = "#FF0000"); -1 keeps the game's colour. Changes the team colour on units, lords, siege engines and flags, and the player colour in chat, player names and the allies / score panels. The minimap and the lobby's colour shields keep the game colours.
[*][b]Fix: Speed accepts 0 to 30[/b] (smaller = faster, 0 = fastest), so a unit can be made slower than the game's slowest (the Catapult's 6). It used to stop at 6. Reported on GitLab ("Catapult not slow enough").
[*]Speed applies to units created after the change; units already on the map or in a saved game keep theirs. Workers, animals, the lord, engineers and miners use the game's own speeds while working.
[/list]

[b]2.8.0: Attack and engage range for ranged units (requires Script Extender 2.10.1 or newer)[/b]
[list]
[*][b]New in the Units file for ranged units: AttackRange and EngageRange, in tiles.[/b] AttackRange = the farthest the unit picks a target and shoots. EngageRange = how far away an idle unit notices an enemy (see 2.9.1). -1 = game default. Archers, Arabian bows, horse archers, crossbowmen, slingers, fire throwers, Bedouin skirmishers / ambushers / heavy camels, catapults, trebuchets, mangonels, ballistas.
[*]Limits: AttackRange max 32767 tiles, EngageRange max 4000 tiles (clamped with a warning); special projectile modes can partly ignore AttackRange.
[*]Update the Script Extender to 2.10.1 or newer first; the mod refuses to load on an older one and says so in the log.
[/list]

[b]2.7.1:[/b]
[list]
[*]Packaging only: every download now includes a detailed README.txt (install / update / uninstall, requirements, bug reports, the full configuration guide). Same mod code as 2.7.0.
[/list]

[b]2.7.0: Multiplayer host config sync (not yet tested in a real multiplayer match):[/b]
[list]
[*][b]Everyone in a lobby plays with the host's configs.[/b] Players who join receive the host's Units, Structures and GameplaySettings files, the 8 damage matrices and the multiplier values. No more copying the config folder before a match. The host turns it on or off in the lobby's Mod Options window, tab "Crusader DE Tweaker" (on by default).
[*][b]Your own config files are never changed.[/b] The host's copies are kept in BepInEx\config\CrusaderDETweaker\HostSync\, and your own configs apply again when you leave the lobby or the match ends, no restart needed.
[*]Host and players need the same 2.7.x version. The tab shows the sync status; every step is logged with [ConfigSync] in BepInEx\LogOutput.log.
[/list]

[b]2.6.8:[/b]
[list]
[*][b]Fix: unit and structure stats (Speed, Health, costs, shields, housing) and the damage CSVs now stay applied when you play.[/b] The Script Extender resets these game tables to vanilla every time a map is unloaded, which also happens while you move through the menus, and the mod only applied them once at launch. They are now re-applied after every reset and before every game starts. Reported on Nexus ("the Speed of any unit I change doesn't do anything").
[*][b]The fire, Bedouin-heal and wall-cost multipliers stay applied too[/b], and RangedDamageTakenMultiplier is applied exactly once. Every re-apply first puts the game's own values back, so nothing is ever scaled twice.
[/list]

[b]2.6.6:[/b]
[list]
[*][b]Rebuilt for Script Extender 2.8.0 - update SE first, then this mod.[/b] SE 2.0 replaced an internal library this mod depends on, so 2.6.5 and older do not work on SE 2.x, and 2.6.6 does not work on SE 1.x. With an older SE the mod now refuses to load and says so in BepInEx\LogOutput.log instead of failing mid-game.
[*]No gameplay or config change; your config files are untouched.
[/list]

[b]2.6.5:[/b]
[list]
[*][b]Fix: the GameplaySettings file (siege-engine stones, trade prices, stealth, gameplay options, auto-trade) now also applies when you load a saved game.[/b] It was only applied when starting a new game or map, so a session resumed from a save kept vanilla values for all of it. Reported on Nexus (weapon prices and siege-engine stones "stay vanilla").
[*][b]A syntax error in CrusaderDETweaker_GameplaySettings.toml is now reported clearly[/b] in BepInEx\LogOutput.log ("SYNTAX ERROR in ... NOTHING in this file is applied", with the line number). Everything after a # is a comment: "BuyPrice = 52  # default: 155" is right, "BuyPrice = 52 default: 155" (no #) breaks the whole file, and every setting in it stays vanilla.
[*]The log now shows every trade price it applied, with a read-back from the game ("STORED_BOWS: buy 155 -> 52, sell 75 -> 25 (read back 52/25)"), and the siege-engine stone values it wrote.
[/list]

[b]2.6.4:[/b]
[list]
[*][b]Fix: a Demolisher ShieldHealth above 65535 no longer resets to -1 every launch.[/b] The game stores shield health in 16 bits (default 40000, maximum 65535). A larger value failed to convert, and the config migration silently rewrote the line as "-1 = use default" on every game start. Too-large values are now clamped to the maximum and written back as such, with a warning in the log; the same applies to every other integer stat. Values within range were never affected.
[/list]

[b]2.6.3:[/b]
[list]
[*][b]Fix: damage CSVs saved from Excel / Google Sheets no longer lose their header row on launch.[/b] Spreadsheets save the blank line under the comment block as a line of commas; the mod took that as the header, turned the real header (Arrow, Bolt, ...) into a row of -1s and wrote it back, after which every value was skipped ("Could not parse header '' as ProjectileType", Applied=0). Such lines are now ignored, and a file the mod cannot parse is left untouched with a clear error. If yours is already broken: put the attacker names back on the header line and delete the -1 row, or delete the CSV to regenerate it.
[/list]

[b]2.6.2:[/b]
[list]
[*][b]Gold-only recruits: WeaponType = "NONE".[/b] Set a European unit's WeaponType (and ArmorType, if it has one) to "NONE" to remove the equipment requirement and hire it for gold only, like the Arabian mercenaries. Deleting the line never did this - a missing key means "use the game default" and the line comes back on the next launch.
[*][b]RequiresHorse now works for Arabian and Bedouin mercenaries[/b] (Horse Archer, Camel Lancer, Heavy Camel, or any Mercenary Post unit). The game itself only checks horses for the 7 Barracks units, so the mod now enforces it: the hire is refused when you have no free stable horse, a batch order is trimmed to the horses available, and the recruit occupies a stable slot until it dies. The Mercenary Post hover shows no horse icon (that UI is hard-wired to the Barracks).
[*][b]Fix: stable linking scans all of your stables[/b], not just the first, and never links a unit twice.
[*][b]Fix: a misspelled WeaponType / ArmorType no longer silently makes the unit free[/b] - it is logged and the game value is kept.
[*][b]Built for Script Extender 1.44.0[/b] - update SE first, then this mod. Gatehouse settings remain disabled in this build.
[/list]

[b]2.6.1:[/b]
[list]
[*][b]Fixes the crash when starting a game after the 11 Aug game update.[/b] Two causes: the 2.8.0.1 patch broke Script Extender 1.40.0 (this build is made for SE 1.41.0), and applying the [Gatehouse] settings at match start crashed even on the new SE.
[*][b]Requires Script Extender 1.41.0[/b] - update SE first, then this mod.
[*][b]Gatehouse settings are temporarily ignored.[/b] GateHouseCloseDistance / GateHouseReOpenDistance crash the game if written on 2.8.0.1, so the mod skips them (a log warning tells you if your override is affected). Everything else applies normally. They return once the Script Extender ships a fix.
[/list]

[b]2.6.0:[/b]
[list]
[*][b]UnitHealthMultiplier now works on recruited troops.[/b] The health multiplier only reached units spawned into the world, so soldiers recruited at the Barracks or Mercenary Post (and assigned workers, and disbanded peasants) never got it. They do now, applied once the unit finishes transforming - including enemy troops recruited during a match.
[*][b]Horse units recruited mid-match now link to a stable[/b] the same way map-placed cavalry always did.
[*][b]A building cost you set to 0 is kept.[/b] Setting a structure's GoldCost (or any cost) to 0 for a free building used to get wiped on the next launch. It now sticks; only -1 means "leave the game default alone".
[*]Large internal cleanup and rebuild against the latest Script Extender (game v2.8). No change to your configs - your existing values are migrated automatically.
[/list]

[b]2.5.0:[/b]
[list]
[*][b]Unit MaxCount is now enforced for recruited troops.[/b] Caps previously ignored units recruited from the Barracks / Mercenary Post. An over-cap recruit is now refused before any gold is spent, and a "recruit as many as possible" order is trimmed to the room left. MaxCount = 0 means a unit genuinely cannot be recruited.
[*][b]Fix: building MaxCount no longer locks up over time.[/b] The cap was also counting buildings pending deletion, so a capped building type could become unplaceable after a minute of normal play. Fixed.
[*][b]Fix: DiseaseDamageMultiplier now actually changes disease damage[/b] - it was being overwritten right after it was applied.
[*][b]Removed: EnemyHealthModifier[/b] (added in 2.4.0). It wrote the lobby "Enemy Health" value after the session had already been built, so it never affected live AI health. It is removed rather than left as a silent no-op; an orphan EnemyHealthModifier line in an old config is harmless and is cleaned up on the next config regeneration.
[/list]

[b]2.4.1:[/b]
[list]
[*]Fixed harmless [i]Unknown property 'MaxCount'[/i] warnings flooding the BepInEx console on launch (one per unit and structure). Caps always worked; the log noise is gone now.
[*]The download no longer includes config files, so updating by extracting over your install can never overwrite your personalized configs again. Configs are generated on first launch and your existing values are migrated automatically on every update.
[/list]

[b]2.4.0:[/b]
[list]
[*]New gameplay options: [b]GlobalImprovedSiegeBehaviour[/b] and [b]GlobalMoreAggressiveSiegeBehaviour[/b] — force the game's AI siege behaviour toggles on from the config, re-applied on every map load.
[*]New: [b]EnemyHealthModifier[/b] — the game's "Enemy Health" advanced option as a config value: [b]-1[/b] = don't override, [b]0[/b] = Weak (66%), [b]1[/b] = Normal (100%), [b]2[/b] = Strong (125%), [b]3[/b] = Very Strong (150%). The vanilla way to scale enemy (AI) troop health only — per-unit Health stats apply to both sides.
[*]New: [b]AdvancedOptionsEnabled[/b] / [b]AdvancedSkirmishOptionsEnabled[/b] — the game's advanced-options master switches, exposed in the config and auto-enabled whenever you override any advanced option, so sub-options can't be silently ignored.
[/list]

[b]2.3.1:[/b]
[list]
[*]Building count caps ([b]MaxCount[/b]) now block placement [b]before[/b] the building is built — no more paying for a building and watching it vanish a frame later. A disabled building simply can't be placed, and loading a save no longer removes over-cap buildings you already had.
[/list]

[b]2.3.0:[/b]
[list]
[*]Unit & structure stat properties now default to [b]-1[/b] = "use the game's default value". The mod only changes the stats you actually set, instead of re-applying every value on load — much better compatibility with other mods. Each property shows the current game default in its [i]# Default:[/i] comment, refreshed every launch. Existing configs migrate automatically (a value equal to its default becomes -1; genuine overrides are preserved).
[/list]

[b]2.2.1:[/b]
[list]
[*]Fixed: per-unit and per-building count caps (MaxCount) were never enforced — they now work.
[*]MaxCount values changed: [b]-1[/b] = unlimited (new default), [b]0[/b] = disabled, [b]>0[/b] = limit. Your existing configs migrate automatically (old "0 = no limit" becomes -1). Set MaxCount = 0 on any unit/building to disable it.
[/list]

[b]2.2.0:[/b]
[list]
[*]Per-unit and per-building count caps — set [b]MaxCount[/b] in the Units or Structures TOML to limit how many you can have at once.
[*]Camp Peasants Cap — control max peasants waiting at the campfire.
[/list]

[b]Previous features:[/b]
[list]
[*]Killing Pit Damage config.
[*]Config migration — updating the mod no longer requires deleting your config files! Your values are preserved and new properties are added automatically on launch.
[*]Zero-cost cleanup — cost properties with a value of 0 are excluded from TOML configs to reduce clutter. You can still manually add them.
[*]Units that have a horse cost are now tracked by Stables same as knights. Stables horse amount and regen rate can be configured.
[*]Disease, Fire Damage, and Bedouin Heal configs (CSV matrices).
[*]Goods buy/sale trade values and auto-trader setup so that you can have it configured prior to a game.
[*]Gameplay options — allows Strong Walls in single-player, and more.
[/list]

[b]Updating:[/b]
Just install the new version and launch the game — your existing config values are kept automatically.

Config location: [b]BepInEx/config/CrusaderDETweaker/[/b]
