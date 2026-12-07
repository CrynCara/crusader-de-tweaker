// Tests/HeadlessSelfTest.UnitIds.cs
//
// PURPOSE: Self-test stage for the Script Extender errors in the GitLab #10 logs: "[TryGetUnitById] Tried to access unit
//          index that was out of range: [10000/9999]" + "[GetType] Could not find unit by id: 10000" (31 times) and
//          "[0/9999]" + "[GetOwner] Could not find unit by id: 0" (2371 times). Runs after the limits editor stage, or
//          alone with "-cdt-selftest-only unitids" (not passed by the shared runner yet).
//
// WHAT IT DOES (editor map; the Script Extender's log lines are counted by a BepInEx log listener during the stage):
//   A. Context unit id outside a unit's own tick. An Archer (player 1) shoots a pinned enemy Pikeman 10 tiles away. At
//      every hit (OnUnitTakeProjectileDamageEx, raised from the game's projectile tick) the stage notes the context unit
//      id (Script Extender GetCurrentContextUnitId) and the unit table's high-water mark (GameUnitManager +0). After
//      UnitIdsHits hits it sets the mark to 10000, as DLL_LoadSaveGame does (RVA 0x7188B), and at the next hit damages an
//      enemy Apothecary by 1 (Script Extender Building.Damage: the tile damage event StructureDamageMultiplierHandler
//      reads the attacker from), the way a rock or a fire hits a building in the projectile tick. Checks: the context id
//      at the hits equals the mark and is never the shooter; with the mark at 10000 the handler logs no
//      "[GetType] Could not find unit by id: 10000".
//   B. Failed Knight spawns. The unit limit is set to the first free unit slot, so every slot the game may use is taken;
//      three Knights are spawned for the local player (RequiresHorse = true by default, so StableTracking runs for
//      them; the game's spawn returns 0 and OnUnitCreate Post still fires) and the limit is put back. Checks: the spawns
//      return 0 and no "[GetOwner] Could not find unit by id: 0" is logged.
//   The mark is put back afterwards when no unit slot at or above it is in use (else it stays, as after a save load).
//
// IMPORTANT FOR AI AGENTS:
// - The code under test is StructureDamageMultiplierHandler.AttackerType and StableTracking.TryLinkUnitToStable; with
//   2.11.2 the same stage logged one error + warning pair per Building.Damage and per Knight (the GitLab #10 lines).
// - A check that cannot be measured is a "SKIP" note, never a PASS.
//
using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using CrusaderDETweaker.Config.BepInEx.Systems.Handlers;
using CrusaderDETweaker.Config.Core;
using CrusaderDETweaker.Config.Toml.Units.Properties;
using R3;
using SHCDESE.API;
using SHCDESE.EventAPI;
using SHCDESE.EventAPI.Units;
using SHCDESE.Interop;
using SHCDESE.Interop.Enums;

namespace CrusaderDETweaker.Tests
{
    internal sealed partial class HeadlessSelfTest
    {
        private const int UnitIdsStage = 60;
        private const int UnitIdsX = 360, UnitIdsY = 430, UnitIdsHits = 3, UnitIdsPhaseTicks = 900, UnitIdsKnights = 3;
        // DLL_LoadSaveGame -> 0x71670: "mov dword ptr [rip + x], 10000" at 0x7188B (game 2.8.2), x = GameUnitManager +0.
        private const ulong MarkStoreRva = 0x7188B;
        internal const string SeOutOfRange10000 = "out of range: [10000/9999]", SeGetType10000 = "[GetType] Could not find unit by id: 10000",
            SeOutOfRange0 = "out of range: [0/9999]", SeGetOwner0 = "[GetOwner] Could not find unit by id: 0";

        /// <summary>Counts Script Extender log lines containing given texts while it is in BepInEx's listener list.</summary>
        private sealed class SeLogProbe : ILogListener
        {
            private readonly string[] _texts;
            private readonly int[] _counts;

            internal SeLogProbe(params string[] texts) { _texts = texts; _counts = new int[texts.Length]; }

            public void LogEvent(object sender, LogEventArgs eventArgs)
            {
                if (eventArgs?.Source?.SourceName != "SHCDE-SE") return;
                string text = eventArgs.Data?.ToString();
                if (text == null) return;
                for (int i = 0; i < _texts.Length; i++)
                    if (text.Contains(_texts[i])) System.Threading.Interlocked.Increment(ref _counts[i]);
            }

            internal int Count(string text) => System.Threading.Volatile.Read(ref _counts[Array.IndexOf(_texts, text)]);

            internal string Summary() => string.Join(", ", _texts.Select((t, i) => $"\"{t}\" x{Count(t)}"));

            public void Dispose() { }
        }

        private sealed class UnitIdsHit
        {
            internal int Context, Mark, Shooter, Index;
        }

        private int _uStep, _uArcher, _uTarget, _uBuilding, _uMarkBefore, _uPhaseTick, _uDamageContext = -1, _uDamageMark = -1;
        private SeLogProbe _uProbe;
        private IDisposable _uSub;
        private volatile bool _uArmed;
        private volatile bool _uDamaged;
        private string _uDamageError;
        private readonly List<UnitIdsHit> _uHits = new List<UnitIdsHit>();

        private void StartUnitIds(float now)
        {
            _stage = UnitIdsStage; _deadline = now + 600;
            _uStep = 0;
            _watchTick = global::Director.instance.getSimTickCount(); _watchTime = now; _lastProgressNote = now;
        }

        private static unsafe uint* MarkPointer()
        {
            ulong va = Plugin.GlobalsApi?.GameUnitManagerVA ?? 0;
            return va != 0 ? (uint*)va : null;
        }

        /// <summary>One frame of the stage; true when it is finished.</summary>
        private unsafe bool UnitIdsTick(float now)
        {
            int tick = global::Director.instance.getSimTickCount();
            uint* mark = MarkPointer();
            switch (_uStep)
            {
                case 0:
                    if (mark == null) { Note("SKIP unit id stage: the Script Extender found no GameUnitManager"); return true; }
                    _uProbe = new SeLogProbe(SeOutOfRange10000, SeGetType10000, SeOutOfRange0, SeGetOwner0);
                    BepInEx.Logging.Logger.Listeners.Add(_uProbe);
                    _uMarkBefore = (int)*mark;
                    ulong module = (ulong)(long)GetModuleHandleW("CrusaderDE.dll");
                    // "C7 05 disp32 imm32": the displacement counts from the end of the instruction, after the immediate.
                    ulong store = module != 0 ? RipTarget(module, MarkStoreRva, new byte[] { 0xC7, 0x05 }) : 0;
                    bool storeOk = store != 0 && store + 4 == (ulong)mark && *(int*)(module + MarkStoreRva + 6) == GameUnitManager.NativeUnitSlotCount;
                    Note($"Unit table high-water mark (GameUnitManager +0) {_uMarkBefore}; DLL_LoadSaveGame's store at RVA {MarkStoreRva:X} " +
                         (storeOk ? $"writes {GameUnitManager.NativeUnitSlotCount} there (checked in memory)" : "not found (different game build): the mark is still set to 10000 below"));

                    _uArcher = Spawn(eChimps.CHIMP_TYPE_ARCHER, UnitIdsX, UnitIdsY, 1);
                    _uTarget = Spawn(eChimps.CHIMP_TYPE_PIKEMAN, UnitIdsX + 10, UnitIdsY, 2);
                    Pin(_uTarget);
                    var buildings = GameBuildingManagerAPI.Instance;
                    buildings.CreatePrefab(2, UnitIdsX + 4, UnitIdsY + 12, eMappers.MAPPER_HEALER, BuildingScales.GetScale(eMappers.MAPPER_HEALER), 0, true, true);
                    var found = new List<int>();
                    buildings.GetAllBuildings(found, null, eStructs.STRUCT_HEALER, PlayerRelationship.Any, 1);
                    foreach (int id in found)
                        if (buildings.TryGetBuildingById(id, out GameBuilding* b) && b->r_AliveState != AliveState.MarkedForDeletion && b->r_PlayerIdOwner == 2 &&
                            b->r_TilePositionXBegin == UnitIdsX + 4 && b->r_TilePositionYBegin == UnitIdsY + 12)
                            _uBuilding = id;
                    Note($"Unit id stage: Archer {_uArcher} (player 1) at {Pos(_uArcher)}, pinned Pikeman {_uTarget} (player 2) at {Pos(_uTarget)}, " +
                         $"Apothecary {(_uBuilding > 0 ? _uBuilding.ToString() : "not placed")} (player 2)");
                    _uSub = UnitR3EventHooks.OnUnitTakeProjectileDamageEx.Observable
                        .Where(a => a.Phase == EventHookPhase.Pre)
                        .Subscribe(a => OnUnitIdsHit(a.AttackingUnitId));
                    _uPhaseTick = tick;
                    _uStep = 1;
                    return false;

                case 1:   // hits with the mark the game keeps on this map
                    if (HitsWith(_uMarkBefore) < UnitIdsHits && tick - _uPhaseTick < UnitIdsPhaseTicks) return false;
                    *mark = (uint)GameUnitManager.NativeUnitSlotCount;
                    _uArmed = _uBuilding > 0;
                    Note($"Unit table high-water mark set to {*mark} (as after loading a save) at tick {tick}" + (_uArmed ? "; the next hit damages the Apothecary by 1" : ""));
                    _uPhaseTick = tick;
                    _uStep = 2;
                    return false;

                case 2:   // hits with 10000
                    if ((HitsWith(GameUnitManager.NativeUnitSlotCount) < UnitIdsHits || (_uArmed && !_uDamaged)) && tick - _uPhaseTick < UnitIdsPhaseTicks) return false;
                    _uSub?.Dispose(); _uSub = null;
                    _uArmed = false;
                    FinishUnitIdsContext(mark, tick);
                    CheckFailedKnightSpawns();
                    BepInEx.Logging.Logger.Listeners.Remove(_uProbe);
                    Note("Script Extender lines during the unit id stage: " + _uProbe.Summary());
                    return true;
            }
            return true;
        }

        private int HitsWith(int mark)
        {
            lock (_uHits) return _uHits.Count(h => h.Mark == mark);   // the stage's Archer is the only shooter on the map
        }

        /// <summary>Runs on the game's simulation thread, inside its projectile tick.</summary>
        private unsafe void OnUnitIdsHit(int shooter)
        {
            try
            {
                uint* mark = MarkPointer();
                var hit = new UnitIdsHit
                {
                    Context = GameUnitManagerAPI.Instance.GetCurrentContextUnitId(),
                    Mark = mark != null ? (int)*mark : -1,
                    Shooter = shooter
                };
                lock (_uHits) { hit.Index = _uHits.Count + 1; _uHits.Add(hit); }
                if (_uArmed && !_uDamaged && hit.Mark == GameUnitManager.NativeUnitSlotCount)
                {
                    _uDamaged = true;
                    _uDamageContext = GameUnitManagerAPI.Instance.GetCurrentContextUnitId();
                    _uDamageMark = hit.Mark;
                    GameBuildingManagerAPI.Instance.Damage(_uBuilding, 1, 1);
                }
            }
            catch (Exception ex) { _uDamageError = ex.GetType().Name + ": " + ex.Message; }
        }

        private unsafe void FinishUnitIdsContext(uint* mark, int tick)
        {
            List<UnitIdsHit> hits;
            lock (_uHits) hits = _uHits.ToList();
            var before = hits.Where(h => h.Mark == _uMarkBefore).ToList();
            var raised = hits.Where(h => h.Mark == GameUnitManager.NativeUnitSlotCount).ToList();
            string Describe(List<UnitIdsHit> list) => list.Count == 0 ? "no hits" :
                string.Join(", ", list.Take(6).Select(h => $"hit {h.Index}: context {h.Context}, mark {h.Mark}")) + (list.Count > 6 ? $" (+{list.Count - 6})" : "");
            if (before.Count == 0 || raised.Count == 0)
                Note($"SKIP context id at projectile hits: the Archer {_uArcher} hit {before.Count} / {raised.Count} times (mark {_uMarkBefore} / 10000) within {UnitIdsPhaseTicks} ticks each");
            else
                Check("Context unit id in the projectile tick = the unit table's high-water mark, not the shooter",
                    hits.All(h => h.Context == h.Mark && h.Context != h.Shooter),
                    $"mark {_uMarkBefore}: {Describe(before)}; mark 10000: {Describe(raised)}; shooters reported [{string.Join(", ", hits.Select(h => h.Shooter).Distinct())}] (Archer {_uArcher})");

            if (_uDamageError != null) Check("Building damage in the projectile tick", false, _uDamageError);
            else if (!_uDamaged) Note($"SKIP structure damage with context id 10000: {(_uBuilding > 0 ? "no projectile hit with the mark at 10000" : "no Apothecary placed")}");
            else
            {
                int types = _uProbe.Count(SeGetType10000), errors = _uProbe.Count(SeOutOfRange10000);
                Check("Structure damage with context id 10000 (after a save load): no Script Extender lookup of unit 10000",
                    _uDamageContext == GameUnitManager.NativeUnitSlotCount && types == 0 && errors == 0 &&
                    StructureDamageMultiplierHandler.AttackerType(_uDamageContext) == eChimps.CHIMP_TYPE_NULL,
                    $"context id at the damage {_uDamageContext} (mark {_uDamageMark}); \"{SeGetType10000}\" x{types}, \"{SeOutOfRange10000}\" x{errors}; " +
                    $"AttackerType({_uDamageContext}) = {StructureDamageMultiplierHandler.AttackerType(_uDamageContext)}");
            }

            var units = GameUnitManagerAPI.Instance;
            foreach (int id in new[] { _uArcher, _uTarget }) if (id > 0) units.DeleteUnitSafe(id);
            if (_uBuilding > 0) GameBuildingManagerAPI.Instance.DeleteBuildingSafe(_uBuilding);
            // Put the mark back unless a slot at or above it is in use (then the game's own loops need the higher mark).
            int highest = 0;
            for (int id = GameUnitManager.LastLiveUnitId; id > 0 && highest == 0; id--)
                if (units.TryGetUnitById(id, out GameUnit* u) && u->r_AliveState != AliveState.None) highest = id;
            if (highest < _uMarkBefore) *mark = (uint)_uMarkBefore;
            Note($"Unit table high-water mark {*mark} after the stage (was {_uMarkBefore}; highest slot in use {highest}) at tick {tick}");
        }

        private void CheckFailedKnightSpawns()
        {
            var units = GameUnitManagerAPI.Instance;
            int local = Plugin.PlayerApi?.GetLocalPlayerId() ?? -1;
            bool horse = RequiresHorseProperty.HorseRequiringUnits.Contains(eChimps.CHIMP_TYPE_KNIGHT);
            if (local <= 0 || !horse)
            {
                Note($"SKIP failed Knight spawns: local player {local}, Knight RequiresHorse {horse} (the stable linking would not run)");
                return;
            }
            int pool = 0;
            unsafe
            {
                for (int id = 1; id < GameUnitManager.NativeUnitSlotCount && pool == 0; id++)
                    if (units.TryGetUnitById(id, out GameUnit* u) && u->r_AliveState == AliveState.None) pool = id;
            }
            if (pool < 2)
            {
                int filler = Spawn(eChimps.CHIMP_TYPE_PIKEMAN, UnitIdsX, UnitIdsY + 20, 2);
                Note($"Slot 1 was free (a unit limit of 1 still lets the game use it): Pikeman {filler} placed there");
                pool = 0;
                unsafe
                {
                    for (int id = 1; id < GameUnitManager.NativeUnitSlotCount && pool == 0; id++)
                        if (units.TryGetUnitById(id, out GameUnit* u) && u->r_AliveState == AliveState.None) pool = id;
                }
            }
            if (pool < 2) { Note("SKIP failed Knight spawns: no free unit slot found"); return; }
            UnitLimit.TryRead(out int limitBefore);
            int ownerBefore = _uProbe.Count(SeGetOwner0), zeroBefore = _uProbe.Count(SeOutOfRange0);
            UnitLimit.TryWrite(pool);
            var ids = new List<int>();
            for (int i = 0; i < UnitIdsKnights; i++) ids.Add((int)units.CreateUnitLocal(local, local, UnitIdsX + 2 * i, UnitIdsY + 6, 8, eChimps.CHIMP_TYPE_KNIGHT));
            UnitLimit.TryWrite(limitBefore);
            int owner = _uProbe.Count(SeGetOwner0) - ownerBefore, zero = _uProbe.Count(SeOutOfRange0) - zeroBefore;
            Check("Failed Knight spawns (no free unit slot): no Script Extender GetOwner(0)",
                ids.All(id => id == 0) && owner == 0,
                $"unit limit {pool} (slots 1-{pool - 1} in use), {UnitIdsKnights} Knights for player {local} returned [{string.Join(", ", ids)}]; " +
                $"\"{SeGetOwner0}\" x{owner}, \"{SeOutOfRange0}\" x{zero} (other plugins may log the bare error); unit limit back to {limitBefore}");
            foreach (int id in ids.Where(id => id > 0)) units.DeleteUnitSafe(id);
        }
    }
}
