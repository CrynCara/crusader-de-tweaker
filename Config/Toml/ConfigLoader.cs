using System;
using System.IO;
using System.Linq;
using CrusaderDETweaker.Config.BepInEx;
using CrusaderDETweaker.Config.BepInEx.Systems.Handlers;
using CrusaderDETweaker.Config.Toml;
using CrusaderDETweaker.Config.Toml.Core;
using CrusaderDETweaker.Config.Toml.Units;
using CrusaderDETweaker.Config.Toml.Structures;
using CrusaderDETweaker.Data;
using R3;
using SHCDESE.EventAPI;
using SHCDESE.EventAPI.Buildings;
using SHCDESE.EventAPI.Units;
using SHCDESE.Interop;
using Tomlyn;
using Tomlyn.Model;
using System.Collections.Generic;

namespace CrusaderDETweaker.Config.Toml
{
    /// <summary>
    /// Loads and applies TOML configuration files using the property handler system.
    /// 
    /// This class is responsible for:
    /// 1. Parsing TOML files into structured data
    /// 2. Matching entity names to game enums (eChimps, eStructs)
    /// 3. Applying property values using registered property handlers
    /// 4. Handling errors gracefully (invalid entities, missing properties, etc.)
    /// 5. Registering the session hooks that (re-)apply the GameplaySettings file: OnStartMap,
    ///    OnLoadMap and OnLoadSave (all Post) plus the local player's market spawn. A save-game
    ///    load is its own SE event and MUST stay subscribed (v2.6.5 fix).
    ///
    /// Units and structures are each applied by a dedicated entry point (ApplyAllUnitConfigs /
    /// ApplyAllStructureConfigs) that shares the EntityProcessor pipeline. Property handlers are
    /// obtained from the appropriate registry (UnitPropertyRegistry or StructurePropertyRegistry).
    /// 
    /// Error handling:
    /// - Invalid entity names are logged and skipped
    /// - Non-modifiable entities are skipped (e.g., special game units)
    /// - Property load errors are logged but don't stop the loading process
    /// - Missing config files are handled gracefully (no error, just no modifications)
    /// </summary>
    internal static class ConfigLoader
    {
        private static Dictionary<eChimps, int> _unitCaps = new Dictionary<eChimps, int>();
        private static Dictionary<eStructs, int> _buildingCaps = new Dictionary<eStructs, int>();

        /// <summary>
        /// Load and apply unit configurations from the Units TOML file.
        /// </summary>
        internal static void ApplyAllUnitConfigs()
        {
            if (!ConfigFileHelper.ConfigFileExists(ConfigPaths.Units)) return;

            TomlTable tomlModel;
            try
            {
                tomlModel = Tomlyn.Toml.ToModel(ConfigFileHelper.ReadConfigFile(ConfigPaths.Units));
            }
            catch (Tomlyn.TomlException ex)
            {
                // One syntax error takes the WHOLE file out: nothing below can run. Say so plainly.
                Core.ErrorLogging.LogUnitsSyntaxError(ConfigPaths.Units, ex);
                return;
            }
            catch (Exception ex)
            {
                Core.ErrorLogging.LogConfigLoadException("unit configs", ex);
                return;
            }

            try
            {

                var (unitProcessed, unitSkipped, unitErrors) = EntityProcessor.ProcessEntities(
                    tomlModel,
                    UnitPropertyRegistry.Instance,
                    Data.UnitCategories.NonModable,
                    "unit",
                    TryParseUnit
                );

                Plugin.Logger.LogInfo($"Applied unit configs: Units={unitProcessed}, Skipped={unitSkipped}, Errors={unitErrors}");

                LoadUnitCaps(tomlModel);
            }
            catch (Exception ex)
            {
                Core.ErrorLogging.LogConfigLoadException("unit configs", ex);
            }
        }

        private static bool _sessionHooksRegistered = false;

        /// <summary>
        /// Re-apply every TEMPLATE-table setting: the Units and Structures TOML files and the seven
        /// damage-matrix CSVs (health, speed, costs, housing, per-matchup damage, fire, healing).
        ///
        /// WHY (v2.6.7): SHCDE-SE restores all of these tables to vanilla on EVERY map unload
        /// (GameUnitManagerAPI.OnUnloadMap / GameBuildingManagerAPI.OnUnloadMap call ClearOverrides() on
        /// every stat array, since SE 1.14.0, on both hook phases), and the game raises map unloads while
        /// you only move through the menus. Applying them once at launch therefore left them vanilla in
        /// play (Nexus report 2026-09-24: "the Speed of any unit I change doesn't do anything").
        /// Idempotent: writes the same values each time; -1 sentinels are skipped as before.
        ///
        /// v2.6.8: this is the ONE code path that writes the template tables, launch included (Plugin.cs
        /// calls it with "launch" once the multipliers are bound). It restores every cell this mod ever wrote
        /// to the game's own value (TemplateBaseline), then applies Units, Structures, the matrices and the
        /// wall-cost / fire / heal multiplier template writes in launch order, so every call equals the first.
        ///
        /// v2.7.0: also the entry point of the multiplayer host config sync. It first lets ConfigSyncManager
        /// drop the host's files if this player is no longer a multiplayer client, and it reads from
        /// ConfigPaths.ActiveConfigDir (the host's HostSync files while synced).
        /// </summary>
        /// <param name="safePoint">
        /// 2.12.0 (PR 7): true only where no game code can be executing (launch and the engine-thread map events below).
        /// Only then do the structure damage / Running / siege projectile patches change the game's code
        /// (Config/Core/UnitPatches.cs); otherwise (host config sync in the lobby) they follow at the next map start.
        /// </param>
        internal static void ReapplyTemplateConfigs(string reason, bool safePoint = false)
        {
            global::CrusaderDETweaker.Config.Sync.ConfigSyncManager.BeforeTemplateReapply(reason);

            string source = ConfigPaths.UseHostSyncFiles ? "the lobby host's files" : "your files";
            Plugin.Logger.LogInfo($"[TemplateConfig] Applying unit / structure / damage-matrix settings from {source} ({reason}).");
            var (restored, failed) = global::CrusaderDETweaker.Config.Core.TemplateBaseline.Reapply(new Action[]
            {
                ApplyAllUnitConfigs,
                ApplyAllStructureConfigs,
                DamageMatrix.DamageMatrixManager.LoadAll,
                BepInExConfigManager.ReapplyTemplateMultipliers
            });
            Plugin.Logger.LogInfo($"[TemplateConfig] Done ({reason}): {restored} cells were reset to game values first{(failed > 0 ? $", {failed} FAILED" : "")}.");
            // The Miller's GoodYieldMultiplier for APIShared (2.11.14): once per re-apply, only when it changed.
            global::CrusaderDETweaker.Config.Core.APISharedMillerOutput.Commit(reason);
            // Structure damage, Running and siege projectile damage (2.12.0, PR 7): game code only at a safe point.
            if (safePoint) global::CrusaderDETweaker.Config.Core.UnitPatches.Commit(reason);
            else global::CrusaderDETweaker.Config.Core.UnitPatches.Defer(reason);
        }

        /// <summary>
        /// Register an OnStartMap hook to re-apply session-specific global settings.
        ///
        /// SetNoKnockdownWalls and SetAutoTrade are per-session: the game resets them when
        /// a new session starts, so they must be re-applied after each map load completes.
        /// Calling ApplyAllGlobalConfigs() here is idempotent and safe.
        /// </summary>
        internal static void RegisterSessionHooks()
        {
            if (_sessionHooksRegistered) return;
            _sessionHooksRegistered = true;

            // Template tables (see ReapplyTemplateConfigs): restore them right after SE's unload reset,
            // and again before every session start so the starting units are created with them.
            // SE subscribes its OnUnloadMap reset during its own init, before this plugin's LibraryLoaded,
            // so on the Post phase its reset runs first and ours second (R3 invokes in subscription order).
            MapLoaderR3EventHooks.OnUnloadMap.Observable
                .Where(args => args.Phase == EventHookPhase.Post)
                .Subscribe(_ => ReapplyTemplateConfigs("after SE map-unload reset", safePoint: true));

            // Team colours are managed-only (no native write), so the menus' map unloads can apply them too:
            // the lobby's player names then show them before the first match. Quiet: the session start logs.
            MapLoaderR3EventHooks.OnUnloadMap.Observable
                .Where(args => args.Phase == EventHookPhase.Post)
                .Subscribe(_ => ApplyTeamColorsFromFile("menu"));
            MapLoaderR3EventHooks.OnStartMap.Observable
                .Where(args => args.Phase == EventHookPhase.Pre)
                .Subscribe(_ => ReapplyTemplateConfigs("new game / map start", safePoint: true));
            MapLoaderR3EventHooks.OnLoadSave.Observable
                .Where(args => args.Phase == EventHookPhase.Pre && !args.LoadingEditorMap)
                .Subscribe(_ => ReapplyTemplateConfigs("save load", safePoint: true));

            // 2.12.0 (PR 7 review): a configured structure damage / Running / siege value this PC refuses is an ERROR at
            // every match start, not only a launch warning (the lobby may say "Using the host's configs").
            MapLoaderR3EventHooks.OnStartMap.Observable
                .Where(args => args.Phase == EventHookPhase.Post)
                .Subscribe(_ => global::CrusaderDETweaker.Config.Core.UnitPatches.ReportAtMapStart("map start"));
            MapLoaderR3EventHooks.OnLoadSave.Observable
                .Where(args => args.Phase == EventHookPhase.Post && !args.LoadingEditorMap)
                .Subscribe(_ => global::CrusaderDETweaker.Config.Core.UnitPatches.ReportAtMapStart("save load"));

            MapLoaderR3EventHooks.OnStartMap.Observable
                .Where(args => args.Phase == EventHookPhase.Post)
                .Subscribe(_ =>
                {
                    Plugin.Logger.LogInfo("[GlobalConfig] OnStartMap (Post) fired — re-applying session-specific global settings...");
                    ApplyAllGlobalConfigs();
                });

            // For trail/campaign missions, DLL_LoadMapToPlay fires AFTER OnStartMap and applies
            // map-specific unit/building restrictions that override our settings. Re-apply on Post.
            MapLoaderR3EventHooks.OnLoadMap.Observable
                .Where(args => args.Phase == EventHookPhase.Post)
                .Subscribe(_ =>
                {
                    Plugin.Logger.LogInfo("[GlobalConfig] OnLoadMap (Post) fired — re-applying gameplay options after map rules...");
                    ApplyAllGlobalConfigs();
                });

            // Loading a SAVED game goes through DLL_LoadSaveGame, which SHCDE-SE raises as its own
            // OnLoadSave event (its LuaManager runs a separate "LoadSave" init there, distinct from the
            // "NewGame" init it runs on OnStartMap). Without this subscription a session resumed from a
            // save never got trade prices, siege-engine globals, gameplay options or auto-trade applied
            // (Nexus report 2026-09: "weapon prices / siege stones stay vanilla"). Editor loads skipped.
            MapLoaderR3EventHooks.OnLoadSave.Observable
                .Where(args => args.Phase == EventHookPhase.Post && !args.LoadingEditorMap)
                .Subscribe(args =>
                {
                    Plugin.Logger.LogInfo($"[GlobalConfig] OnLoadSave (Post) fired for '{args.FileName}' — applying session-specific global settings...");
                    ApplyAllGlobalConfigs();
                });

            // Last step of every map / save load (SE raises OnPostLoad after EditorDirector.postLoading, which
            // runs after DLL_LoadMapToPlay / DLL_LoadSaveGame and starts the simulation). No native writer of the
            // options block or the unit pool after the Post events above was found (RE report 2026-10-08), so this
            // is a cheap final re-apply of the two values a missed write would silently break (GitLab #1, GitHub #3).
            MapLoaderR3EventHooks.OnPostLoad.Observable
                .Subscribe(_ => ApplyAfterLoad());

            // The unit pool is session state the game resets at the next map start; put the game's value back now
            // so nothing (a menu, the next save) sees this mod's value outside a session. The building share is a code
            // constant (BuildingLimit.cs): put back the same way, so -1 in the next session is the game's code.
            MapLoaderR3EventHooks.OnUnloadMap.Observable
                .Where(args => args.Phase == EventHookPhase.Post)
                .Subscribe(_ =>
                {
                    global::CrusaderDETweaker.Config.Core.UnitLimit.RestoreGameValue("map unload");
                    global::CrusaderDETweaker.Config.Core.BuildingLimit.RestoreGameValue("map unload");
                });

            // Auto-trade needs the marketplace: apply it again when the local player's market is built (or re-spawned
            // from a save). 2.11.5 (GitLab #11): single player only, and only the ["Auto Trade"] section (before, the
            // whole GameplaySettings file was re-applied here, on one PC of a multiplayer match).
            BuildingR3EventHooks.OnBuildingSpawn.Observable
                .Where(args => args.Phase == EventHookPhase.Post
                            && args.Building == eStructs.STRUCT_TRADEPOST
                            && args.PlayerId == (Plugin.PlayerApi?.GetLocalPlayerId() ?? -1))
                .Subscribe(_ => ApplyAutoTradeFromFile("local Marketplace spawned"));
            MapLoaderR3EventHooks.OnUnloadMap.Observable
                .Where(args => args.Phase == EventHookPhase.Post)
                .Subscribe(_ => global::CrusaderDETweaker.Config.Core.AutoTrade.ResetSessionNote());

            // When a unit with RequiresHorse = true (per config) appears for the local player,
            // link it to an available stable slot so the stable accurately tracks the unit.
            // Two arrival paths (see MakeTroopRecruitHook.cs / UnitTransitionDispatcher.cs):
            //   - spawned units fire OnUnitCreate (Post);
            //   - RECRUITED units never do — they arrive via OnUnitTransition, re-raised by the
            //     dispatcher after the transformation finished so GetGlobalId/owner reads are valid.
            // The hire itself is gated (free stable horse required) in MakeTroopRecruitHook for the
            // units the game does not gate natively; see Config/Core/StableTracking.cs.
            UnitR3EventHooks.OnUnitCreate.Observable
                .Where(args => args.Phase == EventHookPhase.Post)
                .Subscribe(args => Config.Core.StableTracking.TryLinkUnitToStable(args.UnitType, (int)args.ReturnValue));

            Config.Core.UnitTransitionDispatcher.TransitionSettled +=
                (unitId, newType) => Config.Core.StableTracking.TryLinkUnitToStable(newType, unitId);

            UnitCapHandler.Subscribe(_unitCaps);
            BuildingCapHandler.Subscribe(_buildingCaps, _unitCaps);
            // Lobby MaxCount values (GitLab #5) go into the same tables; registered now so they apply even
            // without a Units / Structures file. LoadUnitCaps / LoadBuildingCaps hand over the file caps.
            global::CrusaderDETweaker.Config.Sync.LobbyMaxCounts.Attach(_unitCaps, _buildingCaps);

            // ["Apothecary Healing"]: heal passes on the game tick + combat stamps (settings come from ApplyAllGlobalConfigs).
            Config.Core.ApothecaryHealing.Subscribe();

            // Units file GoodYieldMultiplier (GitHub #1) and GameplaySettings ["Skirmish Starting Troops"] (GitHub #2).
            global::CrusaderDETweaker.Config.Core.GoodYield.Subscribe();
            global::CrusaderDETweaker.Config.Core.SkirmishStartingTroops.Subscribe();

            Plugin.Logger.LogInfo("[GlobalConfig] Registered OnUnloadMap + OnStartMap + OnLoadMap + OnLoadSave + OnPostLoad + OnBuildingSpawn + OnUnitCreate + OnUnitTransition hooks (template settings re-applied after every SE unload reset).");
        }

        /// <summary>
        /// OnPostLoad: re-applies only the gameplay options (with their master switches), the unit limit and the
        /// building limit. The simulation thread is already running here; each is a single 32-bit write.
        /// </summary>
        private static void ApplyAfterLoad()
        {
            try
            {
                if (!ConfigFileHelper.ConfigFileExists(ConfigPaths.Globals)) return;
                var tomlModel = Tomlyn.Toml.ToModel(ConfigFileHelper.ReadConfigFile(ConfigPaths.Globals));
                LoadPlayerOptions(tomlModel, "after load");
                global::CrusaderDETweaker.Config.Core.UnitLimit.ApplyFromConfig(tomlModel, "after load");
                global::CrusaderDETweaker.Config.Core.BuildingLimit.ApplyFromConfig(tomlModel, "after load");
            }
            catch (Exception ex)
            {
                // A syntax error is reported by the session-start apply that ran just before.
                Plugin.Logger.LogDebug($"[GlobalConfig] After-load re-apply skipped: {ex.Message}");
            }
        }

        /// <summary>
        /// Load global settings from the [GameGlobals] and [PlayerOptions] sections.
        /// </summary>
        internal static void ApplyAllGlobalConfigs()
        {
            if (!ConfigFileHelper.ConfigFileExists(ConfigPaths.Globals))
            {
                Config.Core.ApothecaryHealing.Configure(null, "no GameplaySettings file");
                return;
            }

            bool dbg = BepInExConfigManager.DebugLogging?.Value ?? false;

            TomlTable tomlModel;
            try
            {
                var tomlString = ConfigFileHelper.ReadConfigFile(ConfigPaths.Globals);
                tomlModel = Tomlyn.Toml.ToModel(tomlString);
            }
            catch (Exception ex)
            {
                // One syntax error takes the WHOLE file out: nothing below can run. Say so plainly.
                Core.ErrorLogging.LogGlobalsSyntaxError(ConfigPaths.Globals, ex);
                Config.Core.ApothecaryHealing.Configure(null, "GameplaySettings file has a syntax error");
                return;
            }

            try
            {
                if (dbg) Plugin.Logger.LogInfo("[GlobalConfig] Applying: LoadGameGlobals...");
                LoadGameGlobals(tomlModel, dbg);
                if (dbg) Plugin.Logger.LogInfo("[GlobalConfig] Applying: LoadPeasantSpawning...");
                LoadPeasantSpawning(tomlModel);
                if (dbg) Plugin.Logger.LogInfo("[GlobalConfig] Applying: LoadPlayerOptions...");
                LoadPlayerOptions(tomlModel, "session start", dbg);
                if (dbg) Plugin.Logger.LogInfo("[GlobalConfig] Applying: UnitLimit...");
                global::CrusaderDETweaker.Config.Core.UnitLimit.ApplyFromConfig(tomlModel, "session start");
                if (dbg) Plugin.Logger.LogInfo("[GlobalConfig] Applying: BuildingLimit...");
                global::CrusaderDETweaker.Config.Core.BuildingLimit.ApplyFromConfig(tomlModel, "session start");
                if (dbg) Plugin.Logger.LogInfo("[GlobalConfig] Applying: LoadTradePrices...");
                LoadTradePrices(tomlModel);
                if (dbg) Plugin.Logger.LogInfo("[GlobalConfig] Applying: LoadAutoTrade...");
                LoadAutoTrade(tomlModel);
                if (dbg) Plugin.Logger.LogInfo("[GlobalConfig] Applying: TeamColors...");
                global::CrusaderDETweaker.Config.Core.TeamColors.ApplyToGame(TeamColorsSection(tomlModel), "session start", quiet: false);
                if (dbg) Plugin.Logger.LogInfo("[GlobalConfig] Applying: ApothecaryHealing...");
                ApplyApothecaryHealing(tomlModel, "session start");
                if (dbg) Plugin.Logger.LogInfo("[GlobalConfig] All sections applied.");
            }
            catch (Exception ex)
            {
                Core.ErrorLogging.LogConfigLoadException("global configs", ex);
            }
        }

        private static void ApplyApothecaryHealing(TomlTable tomlModel, string reason)
        {
            var section = tomlModel.TryGetValue(global::CrusaderDETweaker.Config.Core.ApothecaryHealing.Section, out var obj) ? obj as TomlTable : null;
            var settings = global::CrusaderDETweaker.Config.Core.ApothecaryHealing.Parse(section, msg => Plugin.Logger.LogWarning(msg));
            global::CrusaderDETweaker.Config.Core.ApothecaryHealing.Configure(settings, reason);
        }

        /// <summary>
        /// Apply only the ["Apothecary Healing"] section (windowless self-test: the editor map raises no
        /// session-start hook). Session state, not a template table: no TemplateBaseline involved.
        /// </summary>
        internal static void ApplyApothecaryHealingFromFile(string reason)
        {
            if (!ConfigFileHelper.ConfigFileExists(ConfigPaths.Globals)) return;
            ApplyApothecaryHealing(Tomlyn.Toml.ToModel(ConfigFileHelper.ReadConfigFile(ConfigPaths.Globals)), reason);
        }

        private static TomlTable TeamColorsSection(TomlTable tomlModel) =>
            tomlModel.TryGetValue(global::CrusaderDETweaker.Config.Core.TeamColors.Section, out var obj) ? obj as TomlTable : null;

        /// <summary>
        /// Apply only the ["Team Colors"] section, outside a session (menus). Parse errors are left to the
        /// session-start path, which reports them; here they keep the current colours.
        /// </summary>
        internal static void ApplyTeamColorsFromFile(string reason)
        {
            try
            {
                if (!ConfigFileHelper.ConfigFileExists(ConfigPaths.Globals)) return;
                var tomlModel = Tomlyn.Toml.ToModel(ConfigFileHelper.ReadConfigFile(ConfigPaths.Globals));
                global::CrusaderDETweaker.Config.Core.TeamColors.ApplyToGame(TeamColorsSection(tomlModel), reason, quiet: true);
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogDebug($"[TeamColors] Not applied ({reason}): {ex.Message}");
            }
        }

        private static void LoadGameGlobals(TomlTable tomlModel, bool dbg)
        {
            // Per-write trace: with [Logging.Disk] InstantFlushing the last logged name identifies
            // the exact global write a session-start freeze/crash dies in (2.8.0.1 triage).
            void Trace(string name) { if (dbg) Plugin.Logger.LogInfo($"[GlobalConfig]   -> {name}"); }
            string Fmt(object v) => v is long l ? l.ToString() : "-";

            if (tomlModel.TryGetValue("Siege Engines", out var siegeObj) && siegeObj is TomlTable siegeTable)
            {
                if (siegeTable.TryGetValue("SiegeEngineRestockStoneAmount", out var craValue) && craValue is long cra)
                {
                    Trace("CatapultRestockStoneAmount");
                    Plugin.GlobalsApi?.CatapultRestockStoneAmount?.SetValue((ushort)ClampInteger("Siege Engines", "SiegeEngineRestockStoneAmount", cra, ushort.MinValue, ushort.MaxValue));
                }

                if (siegeTable.TryGetValue("SiegeEngineRestockStoneCost", out var crcValue) && crcValue is long crc)
                {
                    Trace("CatapultRestockStoneCost");
                    Plugin.GlobalsApi?.CatapultRestockStoneCost?.SetValue((ushort)ClampInteger("Siege Engines", "SiegeEngineRestockStoneCost", crc, ushort.MinValue, ushort.MaxValue));
                }

                if (siegeTable.TryGetValue("SiegeEngineInitialStoneAmount", out var cisValue) && cisValue is long cis)
                {
                    Trace("CatapultInitialStoneAmount");
                    Plugin.GlobalsApi?.CatapultInitialStoneAmount?.SetValue((byte)ClampInteger("Siege Engines", "SiegeEngineInitialStoneAmount", cis, byte.MinValue, byte.MaxValue));
                }

                // One line of evidence per session start: the stone values that were written. This is
                // NOT a read-back (ManagedAssemblyImmediate.GetValue returns its own cache after SetValue).
                siegeTable.TryGetValue("SiegeEngineRestockStoneAmount", out var craLogged);
                siegeTable.TryGetValue("SiegeEngineRestockStoneCost", out var crcLogged);
                siegeTable.TryGetValue("SiegeEngineInitialStoneAmount", out var cisLogged);
                Plugin.Logger.LogInfo($"[Siege Engines] Applied: RestockStoneAmount={Fmt(craLogged)}, RestockStoneCost={Fmt(crcLogged)}, InitialStoneAmount={Fmt(cisLogged)} (game defaults 20 / 10 / 20)");
            }

            if (tomlModel.TryGetValue("Stealth", out var stealthObj) && stealthObj is TomlTable stealthTable)
            {
                if (stealthTable.TryGetValue("StealthDetectionRange", out var adrValue) && adrValue is long adr)
                {
                    Trace("AssassinDetectionRange");
                    Plugin.GlobalsApi?.AssassinDetectionRange?.SetValue((ushort)ClampInteger("Stealth", "StealthDetectionRange", adr, ushort.MinValue, ushort.MaxValue));
                }

                if (stealthTable.TryGetValue("StealthTransparencyThreshold", out var attValue) && attValue is long att)
                {
                    Trace("AssassinTransparencyThreshold");
                    Plugin.GlobalsApi?.AssassinTransparencyThreshold?.SetValue((ushort)ClampInteger("Stealth", "StealthTransparencyThreshold", att, ushort.MinValue, ushort.MaxValue));
                }
            }

            if (tomlModel.TryGetValue("Stables", out var stablesObj) && stablesObj is TomlTable stablesTable)
            {
                if (stablesTable.TryGetValue("StablesHorseRegenTickTarget", out var srtValue) && srtValue is long srt)
                {
                    Trace("StablesHorseRegenTickTarget");
                    Plugin.GlobalsApi?.StablesHorseRegenTickTarget?.SetValue((short)ClampInteger("Stables", "StablesHorseRegenTickTarget", srt, short.MinValue, short.MaxValue));
                }

                if (stablesTable.TryGetValue("StablesHorsesCap", out var shcValue) && shcValue is long shc)
                {
                    Trace("StablesHorsesCap");
                    Plugin.GlobalsApi?.StablesHorsesCap?.SetValue((sbyte)ClampInteger("Stables", "StablesHorsesCap", shc, sbyte.MinValue, sbyte.MaxValue));
                }
            }

            if (tomlModel.TryGetValue("Gatehouse", out var gateObj) && gateObj is TomlTable gateTable)
            {
                // DISABLED since game patch 2.8.0.1: writing either gatehouse global crashes
                // the game at session start (proven by the per-write trace, 2026-08-15: the
                // process dies inside GateHouseCloseDistance.SetValue). Both are SE
                // ManagedAssemblyImmediate patches into c_game_gatehouse_handler - two
                // instructions 9 bytes apart that 2.8.0.1 recompiled; SE re-encodes the whole
                // instruction on write, so this cannot be made safe from this side. Reads are
                // safe and are used below to warn users whose override is being ignored.
                // Re-enable when SHCDE-SE ships a fix.
                if (gateTable.TryGetValue("GateHouseCloseDistance", out var ghcValue) && ghcValue is long ghc)
                {
                    Trace("GateHouseCloseDistance (SKIPPED - crashes on game 2.8.0.1)");
                    var current = Plugin.GlobalsApi?.GateHouseCloseDistance?.GetValue();
                    if (current.HasValue && current.Value != ghc)
                        Plugin.Logger.LogWarning($"[GlobalConfig] GateHouseCloseDistance override ({ghc}) IGNORED - writing it crashes the game since patch 2.8.0.1. Game value stays {current.Value} until the Script Extender ships a fix.");
                }

                if (gateTable.TryGetValue("GateHouseReOpenDistance", out var ghrValue) && ghrValue is long ghr)
                {
                    Trace("GateHouseReOpenDistance (SKIPPED - crashes on game 2.8.0.1)");
                    var current = Plugin.GlobalsApi?.GateHouseReOpenDistance?.GetValue();
                    if (current.HasValue && current.Value != ghr)
                        Plugin.Logger.LogWarning($"[GlobalConfig] GateHouseReOpenDistance override ({ghr}) IGNORED - writing it crashes the game since patch 2.8.0.1. Game value stays {current.Value} until the Script Extender ships a fix.");
                }
            }

            if (tomlModel.TryGetValue("Pathfinding", out var pfObj) && pfObj is TomlTable pfTable)
            {
                if (pfTable.TryGetValue("PathfindingMaxTilesConstraint", out var pfValue) && pfValue is long pfConstraint)
                {
                    Trace("PathfindingMaxTilesConstraint");
                    Plugin.GlobalsApi?.PathfindingMaxTilesConstraint?.SetValue((ushort)ClampInteger("Pathfinding", "PathfindingMaxTilesConstraint", pfConstraint, ushort.MinValue, ushort.MaxValue));
                }
            }

            if (tomlModel.TryGetValue("Food Consumption", out var fcObj) && fcObj is TomlTable fcTable)
            {
                if (fcTable.TryGetValue("FoodConsumptionTickThreshold", out var fctValue) && fctValue is long fct)
                {
                    Trace("FoodConsumptionTickThreshold");
                    Plugin.GlobalsApi?.FoodConsumptionTickThreshold?.SetValue((int)ClampInteger("Food Consumption", "FoodConsumptionTickThreshold", fct, int.MinValue, int.MaxValue));
                }

                if (fcTable.TryGetValue("FoodConsumptionRate", out var fcrValue) && fcrValue is long fcr)
                {
                    Trace("FoodConsumptionRate (PlayerApi)");
                    Plugin.PlayerApi?.FoodConsumptionRate?.SetValue((int)ClampInteger("Food Consumption", "FoodConsumptionRate", fcr, int.MinValue, int.MaxValue));
                }
            }

            if (tomlModel.TryGetValue("Disease", out var diseaseObj) && diseaseObj is TomlTable diseaseTable)
            {
                // The [Multipliers] DiseaseDamageMultiplier (BepInEx cfg) scales on top of the TOML
                // base, applied HERE (every map load) rather than once at init. This loader is the
                // last writer of the disease-tier globals on each map start, so applying the
                // multiplier at init was overwritten and had no effect; doing it here is also safe
                // (map-load hook, not the LibraryLoaded init path). Floor of 1 prevents 0 damage.
                float diseaseMult = BepInExConfigManager.FireAndHeal?.DiseaseDamageMultiplier?.Value ?? 1.0f;

                if (diseaseTable.TryGetValue("DiseaseDamage1", out var dd1Value) && dd1Value is long dd1)
                {
                    Trace("DiseaseDamage1");
                    Plugin.GlobalsApi?.DiseaseDamage1?.SetValue(ScalePositiveInt32("Disease", "DiseaseDamage1", dd1, diseaseMult));
                }

                if (diseaseTable.TryGetValue("DiseaseDamage2", out var dd2Value) && dd2Value is long dd2)
                {
                    Trace("DiseaseDamage2");
                    Plugin.GlobalsApi?.DiseaseDamage2?.SetValue(ScalePositiveInt32("Disease", "DiseaseDamage2", dd2, diseaseMult));
                }

                if (diseaseTable.TryGetValue("DiseaseDamage3", out var dd3Value) && dd3Value is long dd3)
                {
                    Trace("DiseaseDamage3");
                    Plugin.GlobalsApi?.DiseaseDamage3?.SetValue(ScalePositiveInt32("Disease", "DiseaseDamage3", dd3, diseaseMult));
                }
            }

            if (dbg) Plugin.Logger.LogInfo("[GlobalConfig]   LoadGameGlobals complete.");
        }

        private static void LoadPeasantSpawning(TomlTable tomlModel)
        {
            if (!tomlModel.TryGetValue("Peasant Spawning", out var psObj) || !(psObj is TomlTable psTable))
                return;

            if (psTable.TryGetValue("PeasantRespawnTickTargetValue", out var targetVal) && targetVal is long target)
                Plugin.GlobalsApi?.PeasantRespawnTickTargetValue?.SetValue((ushort)ClampInteger("Peasant Spawning", "PeasantRespawnTickTargetValue", target, ushort.MinValue, ushort.MaxValue));

            if (psTable.TryGetValue("PeasantRespawnTickResetValue", out var resetVal) && resetVal is long reset)
                Plugin.GlobalsApi?.PeasantRespawnTickResetValue?.SetValue((ushort)ClampInteger("Peasant Spawning", "PeasantRespawnTickResetValue", reset, ushort.MinValue, ushort.MaxValue));

            if (psTable.TryGetValue("CampPeasantsCap", out var capVal) && capVal is long cap)
                Plugin.GlobalsApi?.CampPeasantsCap?.SetValue((ushort)ClampInteger("Peasant Spawning", "CampPeasantsCap", cap, ushort.MinValue, ushort.MaxValue));
        }

        private static void LoadPlayerOptions(TomlTable tomlModel, string reason, bool dbg = false)
        {
            if (!tomlModel.TryGetValue("Gameplay Options", out var settingsObj) || !(settingsObj is TomlTable settingsTable))
                return;

            bool ParseBool(string key, out bool val)
            {
                if (settingsTable.TryGetValue(key, out var raw) && raw is bool parsedBool)
                {
                    val = parsedBool;
                    return true;
                }
                val = false;
                return false;
            }

            // All gameplay options only override when true.
            // false = "don't override" (leave game default as-is), not "explicitly disable".
            // Each call is individually guarded — some options rely on map-load-time structures.
            // Getter is optional: if provided, the result is read back to confirm the setting took effect.
            //
            // Advanced sub-options (ChoreManagerOptions-backed) count only while the game mode's master
            // flag is on: every reader checks mode == 0x63 (skirmish, trails) ? AdvancedSkirmishOptions :
            // AdvancedOptions (campaign, editor), e.g. ImprovedSpearmen at RVA 0x143BF3-0x143D4B, game 2.8.2.
            // The map start resets both masters and all sub-options (0x211A0), and only the skirmish lobby /
            // coop trail sets the masters again, so they are raised below whenever a sub-option is in use
            // (without this, options were dead in regular trails and the campaign: GitLab #1).
            var advancedUsed = new List<string>();
            void Advanced(string key, Action action, Func<bool?> getter) { if (TryApply(key, action, getter)) advancedUsed.Add(key); }
            Advanced("BetterHealers",             () => Plugin.PlayerApi?.SetBetterHealers(true),            () => Plugin.PlayerApi?.IsBetterHealers());
            Advanced("FasterPeasants",            () => Plugin.PlayerApi?.SetFasterPeasants(true),           () => Plugin.PlayerApi?.IsFasterPeasants());
            Advanced("ImprovedArabSwordsman",     () => Plugin.PlayerApi?.SetImprovedArabSwordsman(true),    () => Plugin.PlayerApi?.IsImprovedArabSwordsman());
            Advanced("ImprovedFletchers",         () => Plugin.PlayerApi?.SetImprovedFletchers(true),        () => Plugin.PlayerApi?.IsImprovedFletchers());
            Advanced("ImprovedLadderman",         () => Plugin.PlayerApi?.SetImprovedLadderman(true),        () => Plugin.PlayerApi?.IsImprovedLadderman());
            Advanced("ImprovedSpearman",          () => Plugin.PlayerApi?.SetImprovedSpearman(true),         () => Plugin.PlayerApi?.IsImprovedSpearman());
            Advanced("NerfEunuchs",               () => Plugin.PlayerApi?.SetNerfEunuchs(true),              () => Plugin.PlayerApi?.IsNerfEunuchs());
            Advanced("RebalancedHorseArchers",    () => Plugin.PlayerApi?.SetRebalancedHorseArchers(true),   () => Plugin.PlayerApi?.IsRebalancedHorseArchers());
            Advanced("UncappedPeasants",          () => Plugin.PlayerApi?.SetUncappedPeasants(true),         () => Plugin.PlayerApi?.IsUncappedPeasants());
            // Native-global-pointer options (not ChoreManagerOptions-backed): no master flag involved
            TryApply("NoKnockdownWalls",                   () => Plugin.PlayerApi?.SetNoKnockdownWalls(true),                   () => Plugin.PlayerApi?.IsNoKnockdownWalls());
            TryApply("GlobalImprovedSiegeBehaviour",       () => Plugin.PlayerApi?.SetGlobalImprovedSiegeBehaviour(true),       () => Plugin.PlayerApi?.IsGlobalImprovedSiegeBehaviour());
            TryApply("GlobalMoreAggressiveSiegeBehaviour", () => Plugin.PlayerApi?.SetGlobalMoreAggressiveSiegeBehaviour(true), () => Plugin.PlayerApi?.IsGlobalMoreAggressiveSiegeBehaviour());
            // Map-rules options: no single getter for "all", so no read-back — failure is logged via exception
            TryApply("AllBuildingsAvailable",     () => Plugin.PlayerApi?.SetAllBuildingAvailability(true),  null);
            TryApply("AllUnitsAllowed",           () => Plugin.PlayerApi?.SetAllUnitsAllowed(true),          null);
            TryApply("AllTradeGoodsAllowed",      () => Plugin.PlayerApi?.SetAllTradeGoodsAllowed(true),     null);
            TryApply("AllProductionGoodsAllowed", () => Plugin.PlayerApi?.SetAllProductionGoodAllowed(true), null);
            // Master switches for the game's advanced options: explicit config values apply like any
            // other option, and both are auto-enabled when any advanced sub-option above was overridden.
            TryApply("AdvancedOptionsEnabled",         () => Plugin.PlayerApi?.SetAdvancedOptionsEnabled(true),         () => Plugin.PlayerApi?.IsAdvancedOptionsEnabled());
            TryApply("AdvancedSkirmishOptionsEnabled", () => Plugin.PlayerApi?.SetAdvancedSkirmishOptionsEnabled(true), () => Plugin.PlayerApi?.IsAdvancedSkirmishOptionsEnabled());
            if (advancedUsed.Count > 0)
            {
                try
                {
                    bool wereOn = Plugin.PlayerApi?.IsAdvancedOptionsEnabled() == true && Plugin.PlayerApi?.IsAdvancedSkirmishOptionsEnabled() == true;
                    Plugin.PlayerApi?.SetAdvancedOptionsEnabled(true);
                    Plugin.PlayerApi?.SetAdvancedSkirmishOptionsEnabled(true);
                    bool? campaign = Plugin.PlayerApi?.IsAdvancedOptionsEnabled(), skirmish = Plugin.PlayerApi?.IsAdvancedSkirmishOptionsEnabled();
                    string line = $"[GameplayOptions] {string.Join(", ", advancedUsed)} ({reason}): master switches AdvancedOptions (campaign, editor) = {campaign?.ToString() ?? "n/a"}, AdvancedSkirmishOptions (skirmish, trails) = {skirmish?.ToString() ?? "n/a"}";
                    if (campaign != true || skirmish != true) Plugin.Logger.LogWarning(line + ": not raised, the options may have no effect.");
                    else if (!wereOn) Plugin.Logger.LogInfo(line + " (raised: the game had turned them off).");
                    else if (dbg) Plugin.Logger.LogInfo(line + " (already on).");
                }
                catch (Exception ex)
                {
                    Plugin.Logger.LogWarning($"[GameplayOptions] Failed to raise advanced-options master flags: {ex.Message}");
                }
            }

            bool TryApply(string key, Action action, Func<bool?> getter)
            {
                if (!ParseBool(key, out var val) || !val) return false;
                try
                {
                    action();

                    if (getter != null)
                    {
                        bool? actual = getter();
                        if (actual == true)
                        {
                            if (dbg) Plugin.Logger.LogInfo($"[GameplayOptions] {key} = true (confirmed)");
                        }
                        else
                        {
                            Plugin.Logger.LogWarning($"[GameplayOptions] {key} was set but read back as {actual?.ToString() ?? "null"} — may not have taken effect");
                        }
                    }
                    else
                    {
                        if (dbg) Plugin.Logger.LogInfo($"[GameplayOptions] {key} = true (applied, no read-back available)");
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Logger.LogWarning($"[GameplayOptions] {key} failed: {ex.Message}");
                }
                return true;
            }
        }

        private static void LoadAutoTrade(TomlTable tomlModel) =>
            global::CrusaderDETweaker.Config.Core.AutoTrade.Apply(tomlModel, "session start");

        /// <summary>Local Marketplace spawn: only the ["Auto Trade"] section (AutoTrade.Apply writes nothing in multiplayer).</summary>
        private static void ApplyAutoTradeFromFile(string reason)
        {
            try
            {
                if (!ConfigFileHelper.ConfigFileExists(ConfigPaths.Globals)) return;
                var tomlModel = Tomlyn.Toml.ToModel(ConfigFileHelper.ReadConfigFile(ConfigPaths.Globals));
                global::CrusaderDETweaker.Config.Core.AutoTrade.Apply(tomlModel, reason);
            }
            catch (Exception ex)
            {
                // A syntax error is reported by the session-start apply.
                Plugin.Logger.LogDebug($"[Auto Trade] Skipped ({reason}): {ex.Message}");
            }
        }

        private static void LoadTradePrices(TomlTable tomlModel)
        {
            if (!tomlModel.TryGetValue("Trade Prices", out var tpObj) || !(tpObj is TomlTable tpTable))
                return;

            int applied = 0;

            foreach (var kvp in tpTable)
            {
                if (!(kvp.Value is TomlTable goodTable))
                    continue;

                if (!Enum.TryParse<eGoods>(kvp.Key, out var good))
                {
                    Plugin.Logger.LogWarning($"[Trade Prices] Unknown good: '{kvp.Key}'");
                    continue;
                }

                // Get current prices — preserves whichever price is not configured.
                var currentPriceOpt = Plugin.PlayerApi?.GetTradeBasePrice(good);
                if (!currentPriceOpt.HasValue) continue;

                var currentPrice = currentPriceOpt.Value;
                bool changed = false;

                if (goodTable.TryGetValue("BuyPrice", out var buyVal) && buyVal is long buyLong && buyLong > 0)
                {
                    int buyPrice = (int)ClampInteger("Trade Prices", $"{kvp.Key}.BuyPrice", buyLong, 1, int.MaxValue);
                    if (buyPrice != currentPrice.BuyPrice)
                    {
                        currentPrice.BuyPrice = buyPrice;
                        changed = true;
                    }
                }

                if (goodTable.TryGetValue("SellPrice", out var sellVal) && sellVal is long sellLong && sellLong > 0)
                {
                    int sellPrice = (int)ClampInteger("Trade Prices", $"{kvp.Key}.SellPrice", sellLong, 1, int.MaxValue);
                    if (sellPrice != currentPrice.SellPrice)
                    {
                        currentPrice.SellPrice = sellPrice;
                        changed = true;
                    }
                }

                if (changed)
                {
                    var before = currentPriceOpt.Value;
                    Plugin.PlayerApi?.SetTradeBasePrice(good, currentPrice);
                    applied++;

                    // Genuine read-back: GetTradeBasePrice dereferences the game's price table, so a
                    // mismatch here means the write did not land. Log evidence for bug reports.
                    var after = Plugin.PlayerApi?.GetTradeBasePrice(good);
                    string readBack = after.HasValue ? $"{after.Value.BuyPrice}/{after.Value.SellPrice}" : "n/a";
                    bool landed = after.HasValue
                        && after.Value.BuyPrice == currentPrice.BuyPrice
                        && after.Value.SellPrice == currentPrice.SellPrice;
                    if (landed)
                        Plugin.Logger.LogInfo($"[Trade Prices] {kvp.Key}: buy {before.BuyPrice} -> {currentPrice.BuyPrice}, sell {before.SellPrice} -> {currentPrice.SellPrice} (read back {readBack})");
                    else
                        Plugin.Logger.LogWarning($"[Trade Prices] {kvp.Key}: wrote buy {currentPrice.BuyPrice} / sell {currentPrice.SellPrice} but read back {readBack} - the write did not take effect");
                }
            }

            if (applied > 0)
                Plugin.Logger.LogInfo($"[Trade Prices] Applied {applied} trade price overrides");
        }

        private static void LoadUnitCaps(TomlTable unitModel)
        {
            _unitCaps.Clear();
            foreach (var kvp in unitModel)
            {
                if (!(kvp.Value is TomlTable section)) continue;
                if (!section.TryGetValue("MaxCount", out var mcVal) || !(mcVal is long mc)) continue;
                // Any negative value means unlimited. Check before narrowing so long.MinValue cannot wrap.
                if (mc < 0) continue;
                if (mc > int.MaxValue)
                {
                    Plugin.Logger.LogWarning($"[UnitCaps] {kvp.Key}.MaxCount={mc} exceeds int.MaxValue; clamping to {int.MaxValue}.");
                    mc = int.MaxValue;
                }
                int cap = (int)mc;
                if (!Enum.TryParse<eChimps>(kvp.Key, out var unit)) continue;
                _unitCaps[unit] = cap;
            }
            if (_unitCaps.Count > 0)
                Plugin.Logger.LogInfo($"[UnitCaps] Loaded {_unitCaps.Count} unit cap(s) from TOML.");
            global::CrusaderDETweaker.Config.Sync.LobbyMaxCounts.UnitFileCapsLoaded(_unitCaps);   // + lobby MaxCount values (GitLab #5)
        }

        private static void LoadBuildingCaps(TomlTable structModel)
        {
            _buildingCaps.Clear();
            foreach (var kvp in structModel)
            {
                if (!(kvp.Value is TomlTable section)) continue;
                if (!section.TryGetValue("MaxCount", out var mcVal) || !(mcVal is long mc)) continue;
                // Any negative value means unlimited. Check before narrowing so long.MinValue cannot wrap.
                if (mc < 0) continue;
                if (mc > int.MaxValue)
                {
                    Plugin.Logger.LogWarning($"[BuildingCaps] {kvp.Key}.MaxCount={mc} exceeds int.MaxValue; clamping to {int.MaxValue}.");
                    mc = int.MaxValue;
                }
                int cap = (int)mc;
                if (!Enum.TryParse<eStructs>(kvp.Key, out var structure)) continue;
                if (Data.StructureCategories.IsCostOnly(structure)) continue;   // the Stockpile takes costs only
                _buildingCaps[structure] = cap;
            }
            if (_buildingCaps.Count > 0)
                Plugin.Logger.LogInfo($"[BuildingCaps] Loaded {_buildingCaps.Count} building cap(s) from TOML.");
            global::CrusaderDETweaker.Config.Sync.LobbyMaxCounts.BuildingFileCapsLoaded(_buildingCaps);   // + lobby MaxCount values (GitLab #5)
        }

        private static long ClampInteger(string section, string key, long value, long minimum, long maximum)
        {
            long clamped = Math.Max(minimum, Math.Min(maximum, value));
            if (clamped != value)
            {
                Plugin.Logger.LogWarning($"[{section}] {key}={value} is outside [{minimum}, {maximum}]; clamping to {clamped}.");
            }

            return clamped;
        }

        private static int ScalePositiveInt32(string section, string key, long value, float multiplier)
        {
            double scaled = value * (double)multiplier;
            if (double.IsNaN(scaled))
            {
                Plugin.Logger.LogWarning($"[{section}] {key} produced NaN after applying multiplier {multiplier}; using 1.");
                return 1;
            }

            if (scaled > int.MaxValue)
            {
                Plugin.Logger.LogWarning($"[{section}] {key}={value} exceeds int.MaxValue after applying multiplier {multiplier}; clamping to {int.MaxValue}.");
                return int.MaxValue;
            }

            return scaled < 1 ? 1 : (int)scaled;
        }

        /// <summary>
        /// Load and apply structure configurations from TOML file.
        /// </summary>
        internal static void ApplyAllStructureConfigs()
        {
            if (!ConfigFileHelper.ConfigFileExists(ConfigPaths.Structures)) return;

            TomlTable tomlModel;
            try
            {
                tomlModel = Tomlyn.Toml.ToModel(ConfigFileHelper.ReadConfigFile(ConfigPaths.Structures));
            }
            catch (Tomlyn.TomlException ex)
            {
                // One syntax error takes the WHOLE file out: nothing below can run. Say so plainly.
                Core.ErrorLogging.LogStructuresSyntaxError(ConfigPaths.Structures, ex);
                return;
            }
            catch (Exception ex)
            {
                Core.ErrorLogging.LogConfigLoadException("structure configs", ex);
                return;
            }

            try
            {

                var (processedCount, skippedCount, errorCount) = EntityProcessor.ProcessEntities(
                    tomlModel,
                    StructurePropertyRegistry.Instance,
                    Data.StructureCategories.TomlNonModable,
                    "structure",
                    TryParseStructure
                );

                Plugin.Logger.LogInfo($"Applied structure configs: Processed={processedCount}, Skipped={skippedCount}, Errors={errorCount}");

                LoadBuildingCaps(tomlModel);
            }
            catch (Exception ex)
            {
                Core.ErrorLogging.LogConfigLoadException("structure configs", ex);
            }
        }

        /// <summary>
        /// Helper method to parse unit enum from string key.
        /// </summary>
        private static eChimps? TryParseUnit(string key)
        {
            if (Enum.TryParse<eChimps>(key, out var unit))
                return unit;
            return (eChimps?)null;
        }

        /// <summary>
        /// Helper method to parse structure enum from string key.
        /// </summary>
        private static eStructs? TryParseStructure(string key)
        {
            if (Enum.TryParse<eStructs>(key, out var structure))
                return structure;
            return (eStructs?)null;
        }
    }
}
