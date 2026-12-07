// Tests/HeadlessSelfTest.Towers.cs
//
// PURPOSE: Tower-mounted Mangonel and Ballista for the pools stage's animation watch (GitLab #10: "tower Ballistas and
//          Mangonels play the firing sound and their projectiles fly, but show no firing / reloading animation" at about
//          8000 units). Used by Tests/HeadlessSelfTest.Pools.cs; "-cdt-selftest-only towers" (not passed by the shared runner yet)
//          runs the pools stage with few units only (phase E0), to check the placement quickly.
//
// WHAT IT DOES (editor map, player 1, before the pools stage's probe units):
//   - places a Round Tower (MAPPER_TOWER5, scale 6) through the player's build path (Script Extender CreatePrefab, free,
//     placement check bypassed), then the engine (MAPPER_MANGONEL / MAPPER_BALLISTA) on it through the same path, the
//     placement check on (the engine needs the tower under it), trying tiles inside the tower until a building of the
//     engine's type exists; with the check bypassed as a last try;
//   - finds the engine unit the game makes for it (CHIMP_TYPE_MANGONEL / CHIMP_TYPE_BALLISTA of player 1 on the tower),
//     waiting up to TowerResolveTicks game ticks;
//   - crews it like the engine stage does a ground engine: two Engineers made on the engine's tile at its height, given
//     the "operate this engine" order (+0x9F4 = 0x10, +0x9F6 = engine id) until the engine reports its crew (+0xA0C);
//     the engines wait for exactly 2 (Mangonel RVA 0x1548AE "cmp word [unit + 0xA0C], 2");
//   - gives it a pinned enemy Catapult EngineWatchTargetTiles east whose health is kept up.
//   Every step that fails is a SKIP note with what was found; nothing here is counted as the ground engines' result.
//
// IMPORTANT FOR AI AGENTS:
// - How the game makes the engine unit of a tower engine is not traced [unverified]; this file only observes it.
// - Game record offsets as in HeadlessSelfTest.Engines.cs (unit record + 0x65C = Script Extender GameUnit).
//
using System;
using System.Collections.Generic;
using System.Linq;
using SHCDESE.API;
using SHCDESE.Interop;
using SHCDESE.Interop.Enums;

namespace CrusaderDETweaker.Tests
{
    internal sealed partial class HeadlessSelfTest
    {
        private const int TowerResolveTicks = 200, TowerSize = 6;

        private sealed class TowerEngine
        {
            internal string Name;
            internal eChimps Unit;
            internal eMappers Mapper;
            internal eStructs Struct;
            internal int X, Y, Tower, Building, Engine, Target, PlacedTick = -1;
            internal readonly List<int> Crew = new List<int>();
            internal string Detail = "not placed";
        }

        private readonly TowerEngine[] _towerEngines =
        {
            new TowerEngine { Name = "Tower Mangonel", Unit = eChimps.CHIMP_TYPE_MANGONEL, Mapper = eMappers.MAPPER_MANGONEL, Struct = eStructs.STRUCT_MANGONEL, X = MapCentre + 4, Y = MapCentre - 18 },
            new TowerEngine { Name = "Tower Ballista", Unit = eChimps.CHIMP_TYPE_BALLISTA, Mapper = eMappers.MAPPER_BALLISTA, Struct = eStructs.STRUCT_BALLISTA, X = MapCentre + 14, Y = MapCentre - 18 },
        };

        private static unsafe int FindBuilding(eStructs type, int owner, Func<int, int, bool> at)
        {
            var api = GameBuildingManagerAPI.Instance;
            var found = new List<int>();
            api.GetAllBuildings(found, null, type, PlayerRelationship.Any, owner);
            foreach (int id in found)
                if (api.TryGetBuildingById(id, out GameBuilding* b) && b->r_AliveState != AliveState.MarkedForDeletion && b->r_PlayerIdOwner == owner &&
                    at(b->r_TilePositionXBegin, b->r_TilePositionYBegin))
                    return id;
            return 0;
        }

        /// <summary>Places both towers and their engines (under the engine lock, before the probe units).</summary>
        private void PlaceTowerEngines(int tick)
        {
            var api = GameBuildingManagerAPI.Instance;
            foreach (var t in _towerEngines)
            {
                long towerResult = api.CreatePrefab(1, t.X, t.Y, eMappers.MAPPER_TOWER5, BuildingScales.GetScale(eMappers.MAPPER_TOWER5), 0, true, true);
                t.Tower = FindBuilding(eStructs.STRUCT_TOWER5, 1, (x, y) => x == t.X && y == t.Y);
                if (t.Tower <= 0) { t.Detail = $"SKIP no Round Tower at {t.X},{t.Y} (CreatePrefab returned {towerResult})"; Note($"{t.Name}: {t.Detail}"); continue; }
                bool Inside(int x, int y) => x >= t.X && x < t.X + TowerSize && y >= t.Y && y < t.Y + TowerSize;
                var tries = new List<string>();
                foreach (bool bypass in new[] { false, true })
                {
                    foreach (var (dx, dy) in new[] { (2, 2), (3, 3), (1, 1), (0, 0), (2, 3), (3, 2) })
                    {
                        long r = api.CreatePrefab(1, t.X + dx, t.Y + dy, t.Mapper, BuildingScales.GetScale(t.Mapper), 0, true, bypass);
                        t.Building = FindBuilding(t.Struct, 1, Inside);
                        tries.Add($"{t.X + dx},{t.Y + dy}{(bypass ? " bypassed" : "")} -> {r}");
                        if (t.Building > 0) break;
                    }
                    if (t.Building > 0) break;
                }
                t.PlacedTick = tick;
                t.Detail = t.Building > 0 ? $"Round Tower {t.Tower} at {t.X},{t.Y}, {t.Struct} {t.Building}" : $"SKIP no {t.Struct} on Round Tower {t.Tower} at {t.X},{t.Y}";
                Note($"{t.Name}: {t.Detail}; placement tries {string.Join("; ", tries)}");
            }
        }

        /// <summary>Finds each tower's engine unit and gives it its crew and target; true when nothing is left to wait for.</summary>
        private unsafe bool ResolveTowerEngines(int tick)
        {
            var units = GameUnitManagerAPI.Instance;
            bool waiting = false;
            foreach (var t in _towerEngines)
            {
                if (t.Engine > 0 || t.Building <= 0 || t.PlacedTick < 0) continue;
                for (int id = 1; id < GameUnitManager.NativeUnitSlotCount && t.Engine == 0; id++)
                {
                    if (!units.TryGetUnitById(id, out GameUnit* u) || u->r_AliveState == AliveState.None || u->r_UnitChimp != t.Unit || u->r_ControllableForPlayerId != 1) continue;
                    var p = units.GetCurrentLocalTilePosition(id);
                    if (p.X >= t.X - 1 && p.X <= t.X + TowerSize && p.Y >= t.Y - 1 && p.Y <= t.Y + TowerSize) t.Engine = id;
                }
                if (t.Engine == 0)
                {
                    if (tick - t.PlacedTick < TowerResolveTicks) { waiting = true; continue; }
                    t.Detail = $"SKIP no {t.Unit} unit of player 1 on Round Tower {t.Tower} within {TowerResolveTicks} ticks of placing {t.Struct} {t.Building}";
                    Note($"{t.Name}: {t.Detail}");
                    t.Building = 0;
                    continue;
                }
                var at = units.GetCurrentLocalTilePosition(t.Engine);
                int height = units.TryGetUnitById(t.Engine, out GameUnit* e) ? e->r_HeightElevation : 8;
                Pin(t.Engine);
                for (int i = 0; i < 2; i++)
                {
                    int c = (int)units.CreateUnitLocal(1, 1, at.X, at.Y, height, eChimps.CHIMP_TYPE_ENGINEER);
                    if (c > 0) t.Crew.Add(c);
                }
                t.Target = (int)units.CreateUnitLocal(2, 2, at.X + EngineWatchTargetTiles, at.Y, 8, eChimps.CHIMP_TYPE_CATAPULT);
                if (t.Target > 0)
                {
                    Pin(t.Target);
                    units.SetMaxHealth(t.Target, EngineTargetHealth);
                    units.SetCurrentHealth(t.Target, EngineTargetHealth);
                }
                t.Detail += $"; engine unit {t.Engine} at {at.X},{at.Y} height {height} (found {tick - t.PlacedTick} ticks after placing), " +
                            $"Engineers {string.Join(" / ", t.Crew)} at its tile and height, enemy Catapult {t.Target} {EngineWatchTargetTiles} tiles east";
                Note($"{t.Name}: {t.Detail}; Engineers' heights {string.Join(" / ", t.Crew.Select(TowerHeight))}");
            }
            return !waiting;
        }

        private static unsafe string TowerHeight(int unitId) =>
            GameUnitManagerAPI.Instance.TryGetUnitById(unitId, out GameUnit* u) ? u->r_HeightElevation.ToString() : "-";

        /// <summary>A watch for each tower engine that has a unit (the units stay for all phases; the crew is kept).</summary>
        private void AddTowerWatches(EnginePhase p)
        {
            foreach (var t in _towerEngines)
            {
                if (t.Engine <= 0) continue;
                var w = new Watch { Unit = t.Engine, Target = t.Target };
                w.Crew.AddRange(t.Crew);
                p.Watches[t.Name] = w;
            }
        }

        /// <summary>Removes the tower engines' units and buildings (pools stage end).</summary>
        private void RemoveTowerEngines()
        {
            var units = GameUnitManagerAPI.Instance;
            var buildings = GameBuildingManagerAPI.Instance;
            foreach (var t in _towerEngines)
            {
                foreach (int id in t.Crew.Concat(new[] { t.Engine, t.Target })) if (id > 0) units.DeleteUnitSafe(id);
                foreach (int id in new[] { t.Building, t.Tower }) if (id > 0) buildings.DeleteBuildingSafe(id);
            }
        }
    }
}
