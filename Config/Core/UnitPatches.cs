// Config/Core/UnitPatches.cs
//
// PURPOSE: The one place where the three game-code patches of the Units file and the siege matrix (StructureDamagePatch,
//          RunningPatch, SiegeProjectilePatch; GitHub PR 7, reworked in 2.12.0) reach the game's code, and the one place
//          that reports a configured patch this PC refuses.
//
// HOW:
//   - The property handlers and the matrix loader only change each patch's DESIRED state (C# arrays), at any time.
//   - Commit() makes the game's code match it: constants, stub tables, installing or removing the two hooks. It runs
//     only where no game code can be executing: at launch, on the engine-thread map events that re-apply the template
//     tables (after SE's map-unload reset, before a map start or a save load), and in the self-test under
//     EngineInterface.threadLock. A re-apply from anywhere else (host config sync in the lobby) leaves the change
//     pending until the next of those, which every match start is.
//   - Refusals(): every configured (non-game) value that cannot be applied on this PC (another game build, another
//     mod's code at a site, the Script Extender's copy of a unit's update, an APIShared refusal). Logged as an ERROR at
//     every map start and shown in the lobby tab's status line, because the PC then plays with the game's values while
//     the lobby (host config sync) may say it uses the host's.
//
// IMPORTANT FOR AI AGENTS:
// - Never call a patch's Commit from anywhere else; never write game code from a property handler.
// - Reads (byte checks, the build hash, the unit function table) are safe at any time; Refusals() only reads.
//
using System;
using System.Collections.Generic;
using CrusaderDETweaker.Config.DamageMatrix.SiegeProjectile;
using CrusaderDETweaker.Config.Toml.Units.Properties;

namespace CrusaderDETweaker.Config.Core
{
    internal static class UnitPatches
    {
        private static bool _pendingNoted;

        /// <summary>
        /// Makes the game's code match the desired state. Call only at launch, on an engine-thread map event, or with
        /// EngineInterface.threadLock held (self-test).
        /// </summary>
        internal static void Commit(string reason)
        {
            _pendingNoted = false;
            try { StructureDamagePatch.Commit(reason); }
            catch (Exception ex) { Plugin.Logger.LogError($"[StructureDamage] Commit failed ({reason}): {ex}"); }
            try { RunningPatch.Commit(reason); }
            catch (Exception ex) { Plugin.Logger.LogError($"[Running] Commit failed ({reason}): {ex}"); }
            try { SiegeProjectilePatch.Commit(reason); }
            catch (Exception ex) { Plugin.Logger.LogError($"[SiegeProjectileDamage] Commit failed ({reason}): {ex}"); }
        }

        /// <summary>A re-apply outside a safe point: say once that the game-code part waits for the next map start.</summary>
        internal static void Defer(string reason)
        {
            if (InSync() || _pendingNoted) return;
            _pendingNoted = true;
            Plugin.Logger.LogInfo($"[UnitPatches] {reason}: the structure damage / Running / siege projectile changes reach the game's code at the next map start or save load (never while a map may be running).");
        }

        /// <summary>True when the game's code already matches the desired state of all three patches.</summary>
        internal static bool InSync() => StructureDamagePatch.InSync() && RunningPatch.InSync() && SiegeProjectilePatch.InSync();

        /// <summary>One line per configured value this PC cannot apply (empty when everything configured can be applied).</summary>
        internal static List<string> Refusals()
        {
            var list = new List<string>();
            try { StructureDamagePatch.CollectRefusals(list); } catch (Exception ex) { list.Add("structure damage: check failed: " + ex.Message); }
            try { RunningPatch.CollectRefusals(list); } catch (Exception ex) { list.Add("Running: check failed: " + ex.Message); }
            try { SiegeProjectilePatch.CollectRefusals(list); } catch (Exception ex) { list.Add("siege projectile damage: check failed: " + ex.Message); }
            return list;
        }

        /// <summary>Short text for the lobby tab's status line, or null when nothing configured is refused.</summary>
        internal static string LobbyWarning()
        {
            List<string> refused = Refusals();
            if (refused.Count == 0) return null;
            return $"This PC cannot apply {string.Join("; ", refused)}. It plays the game's values for them, so this match differs from the other players'. See LogOutput.log.";
        }

        /// <summary>Map start / save load (Post): an ERROR for every configured value this PC plays without.</summary>
        internal static void ReportAtMapStart(string hook)
        {
            List<string> refused = Refusals();
            if (refused.Count > 0)
                Plugin.Logger.LogError($"[UnitPatches] {hook}: configured but NOT applied on this PC: {string.Join("; ", refused)}. This game uses the game's values for them; in multiplayer it differs from players who have them.");
            if (!InSync())
                Plugin.Logger.LogWarning($"[UnitPatches] {hook}: the game's code does not match the configured structure damage / Running / siege values yet (no re-apply ran before this start).");
        }
    }
}
