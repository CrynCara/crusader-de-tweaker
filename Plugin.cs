// Plugin.cs
//
// PURPOSE: Main BepInEx plugin entry point - orchestrates all initialization.
//
// INITIALIZATION FLOW:
// 1. Awake() - Called by BepInEx when plugin loads, registers library load event
// 2. CrusaderLibrary_LibraryLoaded() - Called when SHCDE-SE library loads (game APIs available)
//    - Acquires UnitApi and BuildingApi instances
//    - Calls ConfigManager.Initialize() to load TOML/CSV configs
//    - Calls BepInExConfigManager.Initialize() to set up real-time multipliers
//    - Creates marker file for launch script
//
// IMPORTANT FOR AI AGENTS:
// - Plugin GUID "CrusaderDETweaker" MUST match folder name in BepInEx/plugins/
// - DO NOT change GUID without updating build paths and documentation
// - UnitApi and BuildingApi are static for easy access throughout codebase
// - Initialization happens asynchronously (waits for SHCDE-SE library to load)
//
using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using SHCDESE.API;
using SHCDESE.GameGlobals;
using CrusaderDETweaker.Config.BepInEx;

namespace CrusaderDETweaker
{
    /// <summary>
    /// Main plugin entry point for Crusader DE Tweaker.
    /// 
    /// This BepInEx plugin provides configuration systems for modifying unit and structure properties
    /// in Stronghold Crusader: Definitive Edition. It integrates with SHCDE-SE (Script Extender) to
    /// access game internals and apply modifications.
    /// 
    /// Initialization Flow:
    /// 1. Awake() - Registers library load event handler
    /// 2. CrusaderLibrary_LibraryLoaded() - Initializes APIs and config systems
    /// 3. ConfigManager.Initialize() - Loads TOML/CSV configurations
    /// 4. BepInExConfigManager.Initialize() - Sets up real-time multiplier hooks
    /// </summary>
    // Hard dependency with a floor: SHCDE-SE 2.14.0. It added GameUnit.r_IsKilledByProjectile and widened
    // GameUnit.r_ControllableForPlayerId from byte to UInt16 (Interop/GameUnit.cs, v2.13.1 vs v2.14.0); ApothecaryHealing
    // and UnitCapHandler (MaxCount) use both, and on SE 2.13.1 every heal pass threw MissingFieldException (GitHub #5
    // reporter's log, 2026-10-12). A metadata diff of every SE member this DLL references against the 2.13.1 and 2.14.0
    // release DLLs (Mono.Cecil) found no other difference. BepInEx refuses to load us against an older SE and logs
    // "Could not load [Crusader DE Tweaker ...] because it has missing dependencies: 000shcdese (v2.14.0 or newer)".
    [BepInDependency(SHCDESE.BepInEx.Bootstrap.Plugin.PLUGIN_GUID, "2.14.0")]
    // Soft dependency (2.11.12, GitLab #17): when Serpens66's APIShared is installed it loads first, so the recruit gate
    // can register with its shared GameAction events (APISharedGameActionAdapter). Without it the mod works as before.
    [BepInDependency("APIShared_Serp", BepInDependency.DependencyFlags.SoftDependency)]
    /// <summary>
    /// CRITICAL: Plugin GUID must match the folder name in BepInEx/plugins/
    /// 
    /// BepInEx loads plugins from folders matching their GUID. This GUID determines:
    /// - Plugin folder: BepInEx/plugins/CrusaderDETweaker/
    /// - Config folder: BepInEx/config/CrusaderDETweaker/ (GlobalMultipliers .cfg, TOML, DamageMatrices\)
    /// - Deployed DLL: plugins/CrusaderDETweaker/CrusaderDETweaker.dll (scripts/deploy.ps1)
    /// 
    /// DO NOT CHANGE THIS GUID without updating:
    /// 1. PluginInfo.PLUGIN_GUID and info.json "GUID"
    /// 2. scripts/_release_common.ps1 ($PluginGuid, payload whitelist) and deploy.ps1
    /// 3. All documentation references to the plugin folder name
    /// 
    /// The GUID "CrusaderDETweaker" is the CORRECT and INTENDED value.
    /// Previous incorrect GUID "ensrick.crusaderdetweaker" was a mistake.
    /// </summary>
    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    public class Plugin : BaseUnityPlugin
    {
        /// <summary>
        /// Logger instance for plugin-wide logging.
        ///
        /// Log levels (configured in BepInEx.cfg under [Logging]):
        /// - LogInfo: General information (enabled by default)
        /// - LogWarning: Warnings about potential issues (enabled by default)
        /// - LogError: Errors that prevent functionality (enabled by default)
        /// - LogDebug: Detailed debugging information (disabled by default)
        ///
        /// To enable debug logging:
        /// 1. Edit BepInEx\config\BepInEx.cfg
        /// 2. Find [Logging] section
        /// 3. Change LogLevels to include Debug: "Fatal, Error, Warning, Message, Info, Debug"
        ///
        /// All code in this project uses Plugin.Logger for centralized logging.
        /// </summary>
        internal new static ManualLogSource Logger;

        /// <summary>
        /// Cached reference to the game's unit manager API.
        /// Provides access to unit properties and modification methods.
        /// </summary>
        internal static GameUnitManagerAPI UnitApi { get; private set; }
        
        /// <summary>
        /// Cached reference to the game's building manager API.
        /// Provides access to structure properties and modification methods.
        /// </summary>
        internal static GameBuildingManagerAPI BuildingApi { get; private set; }

        /// <summary>
        /// Cached reference to the game's global properties manager.
        /// Provides access to game-wide constants and assembly patches.
        /// </summary>
        internal static GameGlobalsManager GlobalsApi { get; private set; }

        /// <summary>
        /// Cached reference to the game's player manager API.
        /// Provides access to player properties.
        /// </summary>
        internal static GamePlayerManagerAPI PlayerApi { get; private set; }




        private bool _isInitialized;

        // 2.11.7 (GitLab #13): nothing runs here any more. The transition dispatcher drains on the game tick
        // (SE OnTick) and the host config sync check runs from Config.Core.FrameDriver, because this component's
        // Update may never run in SHCDE (FWP-C-06). The one log line answers that question in LogOutput.log.
        private bool _updateLogged;

        private void Update()
        {
            if (_updateLogged) return;
            _updateLogged = true;
            Logger.LogInfo("[Frame] Plugin.Update is running (probe only; the frame driver does the work).");
        }

        private void Awake()
        {
            Logger = base.Logger;

            Logger.LogInfo("CrusaderDETweaker loading");

            // Multiplayer host config sync: SE requires lobby-settings registration during Awake.
            // The package itself is built later (ConfigSyncManager.Initialize), once the files exist.
            CrusaderDETweaker.Config.Sync.ConfigSyncManager.Register(this);

            // Once-a-frame work (host config sync checks) on its own GameObject; see Config/Core/FrameDriver.cs.
            try
            {
                CrusaderDETweaker.Config.Core.FrameDriver.Create();
            }
            catch (Exception ex)
            {
                Logger.LogError($"Frame driver could not be created (host config sync role checks will not run): {ex.Message}");
            }

            SHCDESE.API.LowLevel.CrusaderLibrary.Instance.LibraryLoaded += _ => CrusaderLibrary_LibraryLoaded();
        }

        /// <summary>
        /// Called when the SHCDE-SE library has finished loading.
        /// This is when the game APIs become available for use.
        /// 
        /// Initialization sequence:
        /// 1. Acquire game API instances
        /// 2. Initialize all configuration systems (TOML and CSV)
        /// 3. Initialize BepInEx config systems (real-time multipliers)
        /// </summary>
        private void CrusaderLibrary_LibraryLoaded()
        {
            // Prevent double initialization
            if (_isInitialized) return;

            try
            {
                // Acquire game API instances - these provide access to unit/structure properties
                UnitApi = GameUnitManagerAPI.Instance;
                BuildingApi = GameBuildingManagerAPI.Instance;
                GlobalsApi = GameGlobalsManager.Instance;
                PlayerApi = GamePlayerManagerAPI.Instance;

                if (UnitApi == null || BuildingApi == null)
                {
                    Logger.LogError("Failed to get Unit or Building API - mod cannot function.");
                    return;
                }

                // One-frame deferral bridge for OnUnitTransition (recruits/workers/disband).
                // Must be up before config systems subscribe their TransitionSettled consumers.
                CrusaderDETweaker.Config.Core.UnitTransitionDispatcher.Initialize();

                // Sprite pool growth (safeguard found with GitLab #10): patches a managed method's entry only; the body runs in-game.
                CrusaderDETweaker.Config.Core.SpritePool.Install();

                // Initialize all config systems (TOML and CSV) using unified interface
                ConfigManager.Initialize(runValidation: true);

                // Initialize BepInEx config systems (real-time multipliers)
                // Use a custom ConfigFile in the plugin subfolder instead of the default BepInEx location
                var bepInExCfgPath = Path.Combine(Paths.ConfigPath, "CrusaderDETweaker", "CrusaderDETweaker_GlobalMultipliers.cfg");
                BepInExConfigManager.Initialize(new ConfigFile(bepInExCfgPath, true));

                // Template tables (Units / Structures TOML, the 7 CSV matrices, wall-cost / fire / heal
                // multipliers): applied through the ONE template write path, the same one that runs after
                // every SE map-unload reset, before every session start and for the host config sync.
                // After the multipliers are bound, so launch order = TOML -> CSV -> multipliers as before.
                CrusaderDETweaker.Config.Toml.ConfigLoader.ReapplyTemplateConfigs("launch", safePoint: true);

                // Multiplayer host config sync: pack this machine's files (sent only if we host a lobby)
                // and register its session hooks. After both config managers, so it packs final values.
                CrusaderDETweaker.Config.Sync.ConfigSyncManager.Initialize();

                // QA self-check: run the core-logic unit suites on load and log PASS/FAIL to
                // LogOutput.log. Mock handlers only — no game-API calls, safe during init. This
                // surfaces a regression immediately in the log if core logic ever breaks.
                CrusaderDETweaker.Tests.CoreTestRunner.RunAllTests();

                // In-game integration test, only when the shared self-test runner starts the game with -cdt-selftest (scripts/test_headless.ps1 delegates to it)
                // (-batchmode -cdt-selftest <result>); a normal launch returns immediately.
                CrusaderDETweaker.Tests.HeadlessSelfTest.StartIfRequested();

                Logger.LogInfo("Crusader DE Tweaker initialized successfully.");
                _isInitialized = true;

                // Write marker file for launch script to detect when initialization is complete
                // Marker file location: %APPDATA%\BepInEx\config\CrusaderDETweaker\plugin_initialized.ready
                // This file signals to the launch script (launch_game.ps1) that plugin initialization is complete
                // The script polls for this file and closes the game gracefully after detecting it
                try
                {
                    // DEV NOTE: Marker file path matches launch_game.ps1 marker file path
                    // Path: %APPDATA%\BepInEx\config\CrusaderDETweaker\plugin_initialized.ready
                    string markerFilePath = System.IO.Path.Combine(
                        System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
                        "BepInEx", "config", "CrusaderDETweaker", "plugin_initialized.ready"
                    );
                    
                    string markerDir = System.IO.Path.GetDirectoryName(markerFilePath);
                    if (!System.IO.Directory.Exists(markerDir))
                    {
                        System.IO.Directory.CreateDirectory(markerDir);
                    }
                    
                    string markerContent = DateTime.Now.ToString("o") + Environment.NewLine + "Plugin initialization complete.";
                    System.IO.File.WriteAllText(markerFilePath, markerContent);
                    
                    Logger.LogDebug($"Initialization marker file created: {markerFilePath}");
                }
                catch (System.Exception ex)
                {
                    Logger.LogError($"Failed to write initialization marker file: {ex.Message}");
                    Logger.LogDebug($"Marker file exception: {ex.GetType().FullName} - {ex.StackTrace}");
                    // Non-fatal, continue anyway
                }
            }
            catch (System.Exception ex)
            {
                Logger.LogError($"OUTER CATCH: CrusaderDETweaker failed to initialize: {ex.Message}");
                Logger.LogError($"OUTER CATCH: Exception type: {ex.GetType().FullName}");
                Logger.LogError($"OUTER CATCH: Stack trace: {ex.StackTrace}");
                if (ex.InnerException != null)
                {
                    Logger.LogError($"OUTER CATCH: Inner exception: {ex.InnerException.Message}");
                }
                _isInitialized = false;
            }
            
            Logger.LogInfo("CrusaderLibrary_LibraryLoaded method completed");
        }
    }
}
