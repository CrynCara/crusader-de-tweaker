// Tests/HeadlessSelfTest.Placement.cs
//
// PURPOSE: GitLab #31 / #33 diagnostics (2.11.17, test-only). Every keep placement the game validates during the self-test is
//          logged with the validator's verdict and reason code, so a refused keep shows which of the game's rules refused it:
//          the economy fixture's Keep after the editor stages (#31), and player 1's keep missing at a skirmish started straight
//          after the editor stages (#33). If a skirmish start creates its keeps without the validator, no such line appears.
//
// HOW THE GAME DECIDES (CrusaderDE.dll of game 2.8.2 on disk, disassembled offline 2026-12-04):
//   c_game_player_build_structure (RVA 0x6D580, what the Script Extender's CreatePrefab calls) skips validation when the tile
//   manager's +0x204E6F8 is set (cleared at 0x6D625); otherwise it calls the placement validator (RVA 0x77E60, call at 0x6D603)
//   and refuses when the blocked flag +0x204E6FC is not 0 (0x6D608). The validator clears the blocked flag at entry (0x77E7C
//   xor edi, edi; 0x77E90 store), so no earlier refusal carries over, and sets it at each of its refusal sites. Most sites also
//   store a reason code at +0x204E704 (seen: 3, 4, 5, 6, 7, 0x11, 0x12, 0x15, 0x18, 0x3E8); some store none, and the validator
//   never clears it, so the test writes -1 there before an attempt it wants explained (-1 afterwards = a site without a code).
//   The Script Extender raises OnPlacementValidation Post after the validator and its own overrides, so the flag read there is
//   the verdict build_structure acts on.
//
// IMPORTANT FOR AI AGENTS: test-only; the mod itself never reads or writes these tile manager fields.
//
using System;
using R3;
using SHCDESE.EventAPI;
using SHCDESE.EventAPI.Buildings;
using SHCDESE.GameGlobals;

namespace CrusaderDETweaker.Tests
{
    internal sealed partial class HeadlessSelfTest
    {
        private const ulong BlockedFlagOffset = 0x204E6FC, BlockReasonOffset = 0x204E704;
        private const int MaxKeepValidationNotes = 60;
        private IDisposable _keepValidationWatch;
        private int _keepValidationNotes;

        /// <summary>Logs every validated keep placement from now on (constructor; Script Extender event, game thread).</summary>
        private void WatchKeepPlacements()
        {
            if (_keepValidationWatch != null) return;
            _keepValidationWatch = BuildingR3EventHooks.OnPlacementValidation.Observable
                .Where(a => a.Phase == EventHookPhase.Post)
                .Subscribe(OnPlacementValidated);
        }

        private void OnPlacementValidated(BuildingPlacementValidationEventArgs a)
        {
            try
            {
                if (_keepValidationNotes >= MaxKeepValidationNotes || a.Mappers.ToString().IndexOf("KEEP", StringComparison.Ordinal) < 0) return;
                _keepValidationNotes++;
                int tick = global::Director.instance != null ? global::Director.instance.getSimTickCount() : -1;
                Note($"Keep placement validated (GitLab #31 / #33): player {a.PlayerId}, {a.Mappers} at {a.TileX},{a.TileY}, tick {tick}: {PlacementVerdict()}");
            }
            catch (Exception ex) { Note("keep placement watch: " + ex.Message); }
        }

        /// <summary>The validator's verdict as the build function reads it: blocked flag and reason code.</summary>
        private static unsafe string PlacementVerdict()
        {
            ulong tm = GameGlobalsManager.Instance.GameTileManagerVA;
            if (tm == 0) return "tile manager address unknown";
            return $"blocked {*(int*)(tm + BlockedFlagOffset)}, reason code {*(int*)(tm + BlockReasonOffset)} (-1 = the test's sentinel: a refusal site without a code, or not refused)";
        }

        /// <summary>Writes the sentinel -1 into the validator's reason field before an attempt the test wants explained.</summary>
        private static unsafe void ClearPlacementReason()
        {
            ulong tm = GameGlobalsManager.Instance.GameTileManagerVA;
            if (tm != 0) *(int*)(tm + BlockReasonOffset) = -1;
        }
    }
}
