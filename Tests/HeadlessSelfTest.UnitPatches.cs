// Tests/HeadlessSelfTest.UnitPatches.cs
//
// PURPOSE: Self-test stage for the unit patches of 2.12.0 (GitHub PR 7): structure damage per unit, Running /
//          RunStrength, siege projectile damage, and host config sync applying and reverting them in one process. Runs
//          after the engine stage in the full run, or alone with "-cdt-selftest-only unitpatches"
//          (test_headless.ps1 -Only unitpatches).
//
// WHAT IT DOES (editor map; player 1 attacks, player 2 is the target; every value changed here goes through the same
// desired state + UnitPatches.Commit the config files use, under the engine lock, i.e. between two simulation ticks):
//   A. Structure damage. The runner writes Pikeman BuildingDamage / FortificationDamage / WallDamage (PikeBuildingDamage
//      etc. below; game 20 / 4 / 6). An Apothecary, a Round Tower, a small stone gatehouse and a stone wall of player 2;
//      a Pikeman of player 1 next to each gets the player's attack order (Script Extender tribe order on the unit's own
//      tribe). The first building tile damage event (Pre) raised inside that Pikeman's tick is one hit: its damage and
//      what it hit. Then the same with the game's values (control), then the file values back.
//   B. Running. A Swordsman (never runs by itself) walks UpWalkTiles: game (control), always with -1 (its own 1), always
//      4, game with RunStrength 4 (only running the unit starts itself changes: none), and always 4 switched to game
//      half way, the in-process stand-in for loading a save made with "always" into "game" (no save file is written:
//      the save folder is the user's): its next walk must be a walk. A Knight attacks a pinned enemy Pikeman
//      UpChargeTiles away (its charge): game, game with RunStrength 4, never; and walks with always / -1, where its own
//      run value 2 must stay. The run value (+0x916) is sampled every frame.
//   C. Siege projectile damage. Stones (Script Extender CreateProjectile, from a pinned Catapult of player 1) land on
//      pinned Pikemen of player 2: the generated CSV (no hook; the game's instant kill), then cells set here (Mangonel 11,
//      Catapult 7, Trebuchet 9: exactly that damage), one above the instant-kill threshold (kill), and a Ballista bolt
//      with and without the hook (same result). Then every cell unset again: hook removed, the game's bytes back.
//   D. Host config sync in one process: this PC's own files with three changes are packed as a pretend host's package
//      and received through the real client path (ConfigSyncManager.SelfTestJoinAsClient). The tables follow at once,
//      the game's code only at the next map start (UnitPatches.Commit here); leaving the pretend lobby must revert every
//      constant and remove both hooks.
//
// IMPORTANT FOR AI AGENTS:
// - Keep PikeBuildingDamage / PikeFortificationDamage / PikeWallDamage equal to the runner's values (shcde-byzantine-mod
//   tools/selftest/RunnerLib.ps1 Get-TweakerTestEdits).
// - A part that cannot be measured is a SKIP note, never a PASS; a part with no measurement at all is a FAIL.
//
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using CrusaderDETweaker.Config.BepInEx.Systems.Handlers;
using CrusaderDETweaker.Config.Core;
using CrusaderDETweaker.Config.DamageMatrix.SiegeProjectile;
using CrusaderDETweaker.Config.Sync;
using CrusaderDETweaker.Config.Toml;
using CrusaderDETweaker.Config.Toml.Units.Properties;
using R3;
using SHCDESE.API;
using SHCDESE.EventAPI;
using SHCDESE.Interop;
using SHCDESE.Interop.Enums;
using Projectile = SHCDESE.Interop.Enums.ProjectileType;

namespace CrusaderDETweaker.Tests
{
    internal sealed partial class HeadlessSelfTest
    {
        private const int UnitPatchesStage = 80;
        // Written into the Units file by the shared runner (RunnerLib.ps1 Get-TweakerTestEdits), [CHIMP_TYPE_PIKEMAN].
        internal const int PikeBuildingDamage = 100, PikeFortificationDamage = 40, PikeWallDamage = 60;
        private const int UpHitTicks = 900, UpWalkTiles = 20, UpWalkTicks = 1500, UpChargeTiles = 10, UpChargeTicks = 1500, UpStoneTicks = 600;
        private const int RunValue = 0x916, Animation = 0x660;
        private const int HostPikeBuildingDamage = 150, HostCatapultOnPikeman = 13;
        private static readonly (int X, int Y)[] UpBases = { (310, 455), (300, 375), (380, 455), (330, 330), (360, 470) };

        private IEnumerator<bool> _up;
        private IDisposable _upSub;
        private int _upX, _upY;
        private readonly object _upLock = new object();
        private int _upAttacker;
        private string _upError;
        // Building tile damage events (Pre) raised inside the stage Pikeman's own tick: damage and what it hit, in order.
        private readonly List<(int Damage, string Text)> _upHits = new List<(int, string)>();
        private const int UpMaxHits = 6, UpHitWindowTicks = 200;
        // Tile flags: the Script Extender's logic layer (one dword per tile at tile manager + 0x898400; 0x100 = wall), as the
        // unit updates read them (Pikeman 0x145988) and the building tile damage function 0x7EB00 does.
        private const int WallFlag = 0x100;

        private void StartUnitPatches(float now)
        {
            _stage = UnitPatchesStage;
            _deadline = now + 900;
            _next = now;
            _watchTick = global::Director.instance.getSimTickCount(); _watchTime = now; _lastProgressNote = now;
            _up = UnitPatchesRoutine();
        }

        /// <summary>One frame of the stage (under the engine lock); true when it is finished.</summary>
        private bool UnitPatchesTick(float now)
        {
            _next = now;   // per frame: hits, run values and stone impacts are tick-exact
            return !_up.MoveNext();
        }

        private static int SimTick() => global::Director.instance.getSimTickCount();

        private void ExtendDeadline(int seconds) => _deadline = UnityEngine.Time.realtimeSinceStartup + seconds;

        private IEnumerator<bool> UnitPatchesRoutine()
        {
            bool known = NativeCode.IsKnownBuild(out string build);
            Note($"Unit patches stage: CrusaderDE.dll {(known ? "is the build the patches were made for" : "is NOT the known build: " + build)}; refused now: {Refused()}");
            if (!known)
            {
                Check("Unit patches: known game build", false, build);
                yield break;
            }
            if (!ChooseArea()) yield break;
            foreach (bool _ in StructureDamagePart()) yield return false;
            foreach (bool _ in RunningPart()) yield return false;
            foreach (bool _ in SiegePart()) yield return false;
            foreach (bool _ in HostSyncPart()) yield return false;
            Note($"Unit patches stage done; refused now: {Refused()}");
        }

        private static string Refused()
        {
            var r = UnitPatches.Refusals();
            return r.Count == 0 ? "nothing" : string.Join("; ", r);
        }

        /// <summary>
        /// The first base whose whole layout (x - 2 .. x + 48, y .. y + 53: targets, walk lanes, siege lanes) is inside the
        /// map and free of buildings: the fixed bases first, then a 10-tile grid.
        /// </summary>
        private bool ChooseArea()
        {
            var tiles = GameTileManagerAPI.Instance;
            var candidates = UpBases.ToList();
            for (int y = 250; y <= 470; y += 10)
                for (int x = 250; x <= 470; x += 10)
                    candidates.Add((x, y));
            foreach (var (x, y) in candidates)
            {
                bool free = true;
                for (int dx = -4; dx <= 52 && free; dx += 2)
                    for (int dy = -2; dy <= 56 && free; dy += 2)
                        free = tiles.IsTileInsideMapBounds(x + dx, y + dy) && tiles.GetTileBuildingId(tiles.GetTileId(x + dx, y + dy)) == 0;
                if (!free) continue;
                _upX = x; _upY = y;
                Note($"Unit patches stage area from {x},{y} (map size {tiles.GetCurrentMapSize()})");
                return true;
            }
            Check("Unit patches: a free area inside the map", false, $"no base from 250,250 to 470,470 has 56 x 58 free tiles (map size {tiles.GetCurrentMapSize()})");
            return false;
        }

        // ===================================================
        // A. Structure damage
        // ===================================================

        private sealed class UpTarget
        {
            internal string Name;
            internal StructureDamagePatch.Kind Kind;
            internal eMappers Mapper;
            internal int X, Y, Building, WallTile, AttackX, AttackY;
            internal readonly int[] Hit = { -1, -1 };              // [0] Units file values, [1] the game's values
            internal readonly string[] Seen = { "not run", "not run" };
        }

        private IEnumerable<bool> StructureDamagePart()
        {
            ExtendDeadline(600);
            var kinds = new[] { StructureDamagePatch.Kind.Building, StructureDamagePatch.Kind.Fortification, StructureDamagePatch.Kind.Wall };
            var pike = kinds.Select(k => StructureDamagePatch.Find(eChimps.CHIMP_TYPE_PIKEMAN, k)).ToArray();
            int[] file = { PikeBuildingDamage, PikeFortificationDamage, PikeWallDamage };
            Check("Structure damage: the Units file's Pikeman values are in the game's code",
                pike.Select((s, i) => s.Desired == file[i] && StructureDamagePatch.Live(s) == file[i]).All(b => b),
                string.Join("; ", pike.Select((s, i) => $"{s.Kind}Damage file {file[i]}, configured {s.Desired}, game code {StructureDamagePatch.Live(s)} (game {s.Game})")));

            var targets = PlaceStructureTargets();
            _upSub = BuildingR3EventHooks.OnBuildingTileTakeDamage.Observable
                .Where(a => a.Phase == EventHookPhase.Pre)
                .Subscribe(a => OnUpStructureHit(a.TileId, a.Damage));
            try
            {
                for (int round = 0; round < 2; round++)
                {
                    if (round == 1)
                    {
                        foreach (var s in pike) StructureDamagePatch.SetDesired(s, s.Game);
                        UnitPatches.Commit("self-test: the game's structure damage (control)");
                        Note("Structure damage control: Pikeman constants in the game's code now " + string.Join(" / ", pike.Select(StructureDamagePatch.Live)));
                    }
                    foreach (var t in targets)
                    {
                        if (t.Building <= 0 && t.WallTile <= 0) continue;
                        foreach (bool _ in AttackStructure(t, round)) yield return false;
                    }
                }
            }
            finally
            {
                _upSub?.Dispose(); _upSub = null;
                lock (_upLock) _upAttacker = 0;
                for (int i = 0; i < pike.Length; i++) StructureDamagePatch.SetDesired(pike[i], file[i]);
                UnitPatches.Commit("self-test: the Units file's structure damage back");
            }

            Check("Structure damage: the Units file's values back in the game's code after the control",
                pike.Select((s, i) => StructureDamagePatch.Live(s) == file[i]).All(b => b), string.Join(" / ", pike.Select(StructureDamagePatch.Live)));
            if (_upError != null) Check("Structure damage: hit handler", false, _upError);
            int measured = 0;
            foreach (var t in targets)
            {
                if (t.Building <= 0 && t.WallTile <= 0) { Note($"SKIP structure damage on the {t.Name}: it could not be placed"); continue; }
                if (t.Hit[0] < 0 || t.Hit[1] < 0) { Note($"SKIP structure damage on the {t.Name}: no hit (file values: {t.Seen[0]}; game values: {t.Seen[1]})"); continue; }
                if (t.Hit[0] == 0 && t.Hit[1] == 0)
                {
                    // The game's own hits did no damage either: the constant does not reach this structure this way.
                    Note($"SKIP structure damage on the {t.Name}: every hit was 0, with the file values and with the game's (file values: {t.Seen[0]}; game values: {t.Seen[1]})");
                    continue;
                }
                measured++;
                int want = file[(int)t.Kind], game = pike[(int)t.Kind].Game;
                // The hit carries the constant (exact), or at least scales with it (the hit's own scaling, reported).
                bool exact = t.Hit[0] == want && t.Hit[1] == game;
                Check($"Structure damage: a Pikeman hit on the {t.Name} follows its {t.Kind}Damage",
                    exact || (t.Hit[1] > 0 && (long)t.Hit[0] * game == (long)t.Hit[1] * want),
                    $"{(exact ? "exactly the constant" : "proportional, not equal")}; Units file {want}: {t.Seen[0]}; game {game}: {t.Seen[1]}");
            }
            Check("Structure damage: hits measured", measured > 0, $"{measured} of {targets.Count} targets");
            foreach (var t in targets) if (t.Building > 0) GameBuildingManagerAPI.Instance.DeleteBuildingSafe(t.Building);
        }

        private unsafe List<UpTarget> PlaceStructureTargets()
        {
            var api = GameBuildingManagerAPI.Instance;
            var tiles = GameTileManagerAPI.Instance;
            var list = new List<UpTarget>
            {
                new UpTarget { Name = "Apothecary", Kind = StructureDamagePatch.Kind.Building, Mapper = eMappers.MAPPER_HEALER, X = _upX, Y = _upY },
                new UpTarget { Name = "Round Tower", Kind = StructureDamagePatch.Kind.Fortification, Mapper = eMappers.MAPPER_TOWER5, X = _upX + 14, Y = _upY },
                new UpTarget { Name = "small stone gatehouse", Kind = StructureDamagePatch.Kind.Fortification, Mapper = eMappers.MAPPER_GATE_STONE1A, X = _upX + 28, Y = _upY },
                new UpTarget { Name = "stone wall", Kind = StructureDamagePatch.Kind.Wall, Mapper = eMappers.MAPPER_WALL, X = _upX + 42, Y = _upY + 2 },
            };
            foreach (var t in list)
            {
                if (t.Kind == StructureDamagePatch.Kind.Wall)
                {
                    api.CreateWall(2, t.X, t.Y, t.X + 6, t.Y, eMappers.MAPPER_WALL);
                    t.WallTile = FindWallTile(t.X, t.X + 6, t.Y);
                    t.AttackX = t.X + 3; t.AttackY = t.Y + 2;
                    Note($"Target {t.Name} of player 2 from {t.X},{t.Y} to {t.X + 6},{t.Y}: wall tile {(t.WallTile > 0 ? t.WallTile.ToString() : "none found")}");
                    continue;
                }
                long result = api.CreatePrefab(2, t.X, t.Y, t.Mapper, BuildingScales.GetScale(t.Mapper), 0, true, true);
                // The building of player 2 on the tiles around the placement point (prefabs may anchor at a corner or the centre).
                for (int dy = -3; dy <= 8 && t.Building == 0; dy++)
                    for (int dx = -3; dx <= 8 && t.Building == 0; dx++)
                    {
                        int id = tiles.GetTileBuildingId(tiles.GetTileId(t.X + dx, t.Y + dy));
                        if (id > 0 && list.All(o => o.Building != id) && api.TryGetBuildingById(id, out GameBuilding* b) && b->r_PlayerIdOwner == 2 &&
                            b->r_AliveState != AliveState.MarkedForDeletion)
                            t.Building = id;
                    }
                t.AttackX = t.X - 6; t.AttackY = t.Y + 1;   // clear of the footprint whatever the anchor; the order walks it over
                Note($"Target {t.Name} of player 2 at {t.X},{t.Y}: CreatePrefab returned {result}, building {(t.Building > 0 ? $"{t.Building}, health {api.GetCurrentHealth(t.Building)}" : "not found")}");
            }
            return list;
        }

        /// <summary>The tiles around the segment from x0 to x1 on row y whose flags mark a wall (as the unit updates test them).</summary>
        private static List<int> WallTiles(int x0, int x1, int y)
        {
            var tiles = GameTileManagerAPI.Instance;
            var list = new List<int>();
            for (int dy = 0; dy <= 1; dy++)
                for (int x = x0; x <= x1; x++)
                {
                    int id = tiles.GetTileId(x, y + dy);
                    if (id > 0 && (TileFlags(id) & WallFlag) != 0) list.Add(id);
                }
            return list;
        }

        private static string WallFlagsText(int x0, int x1, int y)
        {
            var tiles = GameTileManagerAPI.Instance;
            var parts = new List<string>();
            for (int x = x0; x <= x1; x++)
            {
                int id = tiles.GetTileId(x, y);
                parts.Add(id > 0 ? $"{x}:{id}:0x{TileFlags(id):X}" : $"{x}:none");
            }
            return string.Join(" ", parts);
        }

        private static int TileFlags(int tileId)
        {
            Span<int> logic = GameTileManagerAPI.Instance.GetLogicLayer();
            return tileId > 0 && tileId < logic.Length ? logic[tileId] : 0;
        }

        /// <summary>A tile from x0 to x1 on row y that holds a wall of player 2 (0 = none).</summary>
        private static int FindWallTile(int x0, int x1, int y)
        {
            var tiles = GameTileManagerAPI.Instance;
            Span<byte> owners = tiles.GetWallOwnerLayer();
            for (int x = x0 + 2; x <= x1; x++)
            {
                int id = tiles.GetTileId(x, y);
                if (id > 0 && id < owners.Length && owners[id] != 0) return id;
            }
            return 0;
        }

        private sealed class AttackRun
        {
            internal readonly List<(int Damage, string Text)> Hits = new List<(int, string)>();
            internal int FirstHit = -1, Orders, Tribe;
            internal string Order = "none accepted";
            internal readonly List<string> Refused = new List<string>();
        }

        /// <summary>
        /// Gives the Pikeman the order (re-given every 200 ticks until a hit; <paramref name="order"/> returns the accepted
        /// order's description or null) and collects its hits: up to UpMaxHits, two damaging ones, or UpHitWindowTicks after
        /// the first.
        /// </summary>
        private IEnumerable<bool> AttackLoop(int pike, Func<int, AttackRun, string> order, AttackRun run)
        {
            lock (_upLock) { _upHits.Clear(); _upAttacker = pike; }
            int start = SimTick(), lastOrder = int.MinValue / 2;
            while (SimTick() - start < UpHitTicks)
            {
                List<(int Damage, string Text)> hits;
                lock (_upLock) hits = _upHits.ToList();
                if (hits.Count > 0 && run.FirstHit < 0) run.FirstHit = SimTick() - start;
                // A few hits, not just the first: a hit of 0 may come before the one that does the damage. Two damaging hits
                // are enough (a third would bring the Apothecary down before the control round).
                if (hits.Count >= UpMaxHits || hits.Count(h => h.Damage > 0) >= 2 || (run.FirstHit >= 0 && SimTick() - start - run.FirstHit >= UpHitWindowTicks)) break;
                if (run.FirstHit < 0 && SimTick() - lastOrder >= 200)
                {
                    // The player's order, re-given every 200 ticks (a unit may drop an order it cannot path yet).
                    run.Tribe = UnitTribe(pike);
                    string accepted = run.Tribe > 0 ? order(run.Tribe, run) : null;
                    if (accepted != null) { run.Orders++; run.Order = accepted; }
                    lastOrder = SimTick();
                }
                yield return false;
            }
            lock (_upLock) { _upAttacker = 0; run.Hits.AddRange(_upHits); }
        }

        private IEnumerable<bool> AttackStructure(UpTarget t, int round)
        {
            var units = GameUnitManagerAPI.Instance;
            var buildings = GameBuildingManagerAPI.Instance;
            var tribes = GameTribeManagerAPI.Instance;
            int pike = Spawn(eChimps.CHIMP_TYPE_PIKEMAN, t.AttackX, t.AttackY, 1);
            int healthBefore = t.Building > 0 ? buildings.GetCurrentHealth(t.Building) : -1;
            var run = new AttackRun();
            if (t.Kind == StructureDamagePatch.Kind.Wall)
            {
                // Every wall-flagged tile of the segment, each with the wall order, the wall order as a new order, and the
                // forced attack on its position, until the game takes one.
                foreach (bool _ in AttackLoop(pike, (tribe, r) =>
                {
                    foreach (int tile in WallTiles(t.X, t.X + 6, t.Y))
                    {
                        var pos = GameTileManagerAPI.Instance.GetTileVectorFromId(tile);
                        if (tribes.AttackWall(tribe, tile)) return $"AttackWall tile {tile}";
                        if (tribes.IssueTargettedCommand(tribe, TribeAICommand.AttackWallTileId, tile, 0, 1)) return $"AttackWallTileId tile {tile} (a6 1)";
                        if (tribes.AttackTile(tribe, pos.X, pos.Y)) return $"AttackTile {pos.X},{pos.Y} (wall tile {tile})";
                        if (!r.Refused.Contains(tile.ToString())) r.Refused.Add(tile.ToString());
                    }
                    return null;
                }, run)) yield return false;
            }
            else
            {
                foreach (bool _ in AttackLoop(pike, (tribe, r) => tribes.AttackBuilding(tribe, t.Building) ? $"AttackBuilding {t.Building}" : null, run)) yield return false;
                if (run.Hits.Count > 0 && run.Hits.All(h => h.Damage == 0))
                {
                    // Every hit did 0 (a gatehouse's gate tile): attack a tile of the same building without the gate bits
                    // (0x0F000000, which the tile damage function 0x7EB00 skips at 0x7EE19) by its position.
                    var other = BuildingTiles(t).Where(tile => (TileFlags(tile) & 0x0F000000) == 0).ToList();
                    Note($"{t.Name}: every hit did 0 (hit tile flags {string.Join(", ", run.Hits.Select(h => h.Text).Distinct().Take(1))}; " +
                         $"tiles of the building without gate bits: {other.Count}); trying a forced attack on one of them");
                    foreach (int tile in other.Take(3))
                    {
                        var pos = GameTileManagerAPI.Instance.GetTileVectorFromId(tile);
                        var second = new AttackRun();
                        foreach (bool _ in AttackLoop(pike, (tribe, r) => tribes.AttackTile(tribe, pos.X, pos.Y) ? $"AttackTile {pos.X},{pos.Y} (tile {tile}, flags 0x{TileFlags(tile):X})" : null, second)) yield return false;
                        run.Refused.Add($"{second.Order}: {second.Hits.Count} hit(s) {string.Join(" ", second.Hits.Select(h => h.Damage))}");
                        if (second.Hits.Any(h => h.Damage > 0)) { run.Hits.Clear(); run.Hits.AddRange(second.Hits); run.Order = second.Order; run.FirstHit = second.FirstHit; break; }
                    }
                }
            }
            var hits = run.Hits;
            int healthAfter = t.Building > 0 ? buildings.GetCurrentHealth(t.Building) : -1;
            // The damage of the first hit that did any (all 0: 0).
            t.Hit[round] = hits.Count == 0 ? -1 : hits.Select(h => h.Damage).FirstOrDefault(d => d > 0);
            string health = t.Building > 0 ? $"; building health {healthBefore} -> {healthAfter}" : "";
            string tries = run.Refused.Count == 0 ? "" : $"; also tried / refused: {string.Join(" | ", run.Refused)}";
            t.Seen[round] = hits.Count > 0
                ? $"{hits.Count} hit(s) from {run.FirstHit} ticks after {run.Order}: {string.Join("; ", hits.Select(h => h.Text))}{health}{tries}"
                : $"no hit within {UpHitTicks} ticks (tribe {run.Tribe}, orders accepted {run.Orders}, last {run.Order}" +
                  (t.Kind == StructureDamagePatch.Kind.Wall ? $", wall tile flags {WallFlagsText(t.X, t.X + 6, t.Y)}" : "") +
                  $", Pikeman at {Pos(pike)}){health}{tries}";
            units.DeleteUnitSafe(pike);
            Note($"Structure damage, {(round == 0 ? "Units file values" : "game values")}, {t.Name}: {t.Seen[round]}");
        }

        /// <summary>The tiles around the placement point that belong to the target building.</summary>
        private static List<int> BuildingTiles(UpTarget t)
        {
            var tiles = GameTileManagerAPI.Instance;
            var list = new List<int>();
            for (int dy = -3; dy <= 8; dy++)
                for (int dx = -3; dx <= 8; dx++)
                {
                    int id = tiles.GetTileId(t.X + dx, t.Y + dy);
                    if (id > 0 && tiles.GetTileBuildingId(id) == t.Building) list.Add(id);
                }
            return list;
        }

        /// <summary>Building tile damage (Pre), on the simulation thread: the first hit made in the stage Pikeman's own tick.</summary>
        private void OnUpStructureHit(int tileId, int damage)
        {
            try
            {
                int attacker;
                lock (_upLock) attacker = _upAttacker;
                if (attacker <= 0 || GameUnitManagerAPI.Instance.GetCurrentContextUnitId() != attacker) return;
                ushort building = GameTileManagerAPI.Instance.GetTileBuildingId(tileId);
                var info = StructureTypeDetector.Detect(tileId, building);
                string kind = info == null ? "unknown structure" : info.Value.IsWall ? "wall" : info.Value.IsTower ? "tower" :
                    info.Value.IsGatehouse ? "gatehouse" : info.Value.IsCivilStructure ? "civil building" : info.Value.StructureType.ToString();
                lock (_upLock)
                {
                    if (_upHits.Count >= UpMaxHits) return;
                    _upHits.Add((damage, $"hit {damage} on a {kind} (tile {tileId} flags 0x{TileFlags(tileId):X}, building {building}, tick {SimTick()})"));
                }
            }
            catch (Exception ex) { lock (_upLock) _upError = ex.GetType().Name + ": " + ex.Message; }
        }

        /// <summary>The unit's own tribe (the player's orders go to it); a new one-unit tribe when it has none.</summary>
        private static unsafe int UnitTribe(int unit)
        {
            if (!GameUnitManagerAPI.Instance.TryGetUnitById(unit, out GameUnit* u)) return 0;
            var api = GameTribeManagerAPI.Instance;
            int tribe = u->r_TribeId;
            if (api.IsValidId(tribe) && api.IsValid(tribe)) return tribe;
            int owner = GameUnitManagerAPI.Instance.GetOwner(unit);
            tribe = (int)api.Create(owner);
            return api.IsValidId(tribe) && api.AssignUnit(tribe, unit) ? tribe : 0;
        }

        // ===================================================
        // B. Running
        // ===================================================

        private sealed class RunPhase
        {
            internal string Name, Mode = RunningPatch.Game;
            internal eChimps Unit;
            internal int Strength = RunningPatch.Own;
            internal bool Charge, SwitchHalfway;
            internal bool Installed;
            internal int Ticks = -1, Animations;
            internal string Detail = "not run";
            internal readonly SortedDictionary<int, int> Seen = new SortedDictionary<int, int>();
            internal readonly SortedDictionary<int, int> AfterSwitch = new SortedDictionary<int, int>();
            internal readonly SortedDictionary<int, int> NextWalk = new SortedDictionary<int, int>();
            internal readonly SortedDictionary<int, int> AnimationsSeen = new SortedDictionary<int, int>();   // +0x660 value x samples
        }

        private IEnumerable<bool> RunningPart()
        {
            ExtendDeadline(900);
            const eChimps sword = eChimps.CHIMP_TYPE_SWORDSMAN, knight = eChimps.CHIMP_TYPE_KNIGHT;
            var phases = new[]
            {
                new RunPhase { Name = "Swordsman, game (control)", Unit = sword },
                new RunPhase { Name = "Swordsman, always, RunStrength -1", Unit = sword, Mode = RunningPatch.Always },
                new RunPhase { Name = "Swordsman, always, RunStrength 4", Unit = sword, Mode = RunningPatch.Always, Strength = 4 },
                new RunPhase { Name = "Swordsman, game, RunStrength 4", Unit = sword, Strength = 4 },
                new RunPhase { Name = "Swordsman, always 4, switched to game half way", Unit = sword, Mode = RunningPatch.Always, Strength = 4, SwitchHalfway = true },
                new RunPhase { Name = "Knight charge, game (control)", Unit = knight, Charge = true },
                new RunPhase { Name = "Knight charge, game, RunStrength 4", Unit = knight, Strength = 4, Charge = true },
                new RunPhase { Name = "Knight charge, never", Unit = knight, Mode = RunningPatch.Never, Charge = true },
                new RunPhase { Name = "Knight charge, always, RunStrength -1", Unit = knight, Mode = RunningPatch.Always, Charge = true },
                new RunPhase { Name = "Knight walk, always, RunStrength -1", Unit = knight, Mode = RunningPatch.Always },
            };
            Check("Running: nothing configured, no hook", !RunningPatch.Installed && NativeCode.Holds(RunningPatch.HookRva, NativeCode.Hex(RunningPatch.HookBytes)),
                $"hook installed {RunningPatch.Installed}");
            try
            {
                for (int i = 0; i < phases.Length; i++)
                    foreach (bool _ in RunWalk(phases[i], _upY + 14 + 3 * i)) yield return false;
            }
            finally
            {
                RunningPatch.Set(sword, RunningPatch.Game, RunningPatch.Own);
                RunningPatch.Set(knight, RunningPatch.Game, RunningPatch.Own);
                UnitPatches.Commit("self-test: Running back to the Units file");
            }

            RunPhase game = phases[0], own = phases[1], four = phases[2], gameFour = phases[3], switched = phases[4];
            RunPhase kGame = phases[5], kFour = phases[6], kNever = phases[7], kAlways = phases[8], kOwn = phases[9];
            bool walked = phases.Take(5).All(p => p.Ticks > 0);
            Check("Running: the Swordsman walks were measured", walked, string.Join("; ", phases.Take(5).Select(p => p.Name + ": " + p.Detail)));
            if (walked)
            {
                Check("Running game: the hook stays out and the Swordsman walks", !game.Installed && OnlyWalking(game.Seen), game.Detail);
                Check("Running always / -1: the Swordsman runs with its own value 1, faster", own.Installed && own.Seen.ContainsKey(1) && own.Ticks < game.Ticks, $"{own.Detail}; game {game.Ticks} ticks");
                Check("Running always / 4: run value 4, faster than 1", four.Seen.ContainsKey(4) && four.Ticks < own.Ticks, $"{four.Detail}; always / -1 {own.Ticks} ticks");
                Check("Running game / 4: a unit that never runs by itself keeps walking", OnlyWalking(gameFour.Seen) && Math.Abs(gameFour.Ticks - game.Ticks) <= game.Ticks / 20 + 2,
                    $"{gameFour.Detail}; game {game.Ticks} ticks");
                Check("Running always -> game (a save made with always, loaded with game): the hook is removed and the next walk is a walk",
                    !switched.Installed && switched.NextWalk.Count > 0 && OnlyWalking(switched.NextWalk), switched.Detail);
            }
            if (kGame.Ticks < 0) Note($"SKIP Knight charge checks: the control knight made no hit ({kGame.Detail})");
            else
            {
                bool ranItself = kGame.Seen.Keys.Any(v => v > 0);
                Note($"Knight charge (control): {(ranItself ? "the knight ran by itself" : "the knight did not run by itself")}; {kGame.Detail}");
                if (ranItself)
                    Check("Running game / 4: the knight's own charge runs with value 4", kFour.Seen.ContainsKey(4) && kFour.Ticks > 0 && kFour.Ticks <= kGame.Ticks,
                        $"{kFour.Detail}; control {kGame.Ticks} ticks");
                Check("Running never: the charge is not faster than the game's", kNever.Ticks < 0 || kNever.Ticks >= kGame.Ticks, $"{kNever.Detail}; control {kGame.Ticks} ticks");
            }
            // +0x660 (measured, run-20261207-224025): 1 while a knight walks up to attack, 0x81 while it runs, 0 on a plain
            // move order (whatever the run value). The stub switches 1 <-> 0x81 only, so the run frames are checked on the
            // approach to an attack and the plain move checks the run value alone.
            int Anim(RunPhase p, int v) => p.AnimationsSeen.TryGetValue(v, out int n) ? n : 0;
            Check("Running always / -1: the Knight's approach to an attack runs with its own value 2 and the run frames (0x81, no walking 1)",
                kAlways.Ticks > 0 && kAlways.Seen.ContainsKey(2) && !kAlways.Seen.ContainsKey(1) && Anim(kAlways, 0x81) > 0 && Anim(kAlways, 1) <= 2,
                $"{kAlways.Detail}; control {kGame.Detail}");
            Check("Running always / -1: a Knight on a move order runs with its own value 2, not 1",
                kOwn.Ticks > 0 && kOwn.Seen.ContainsKey(2) && !kOwn.Seen.ContainsKey(1), kOwn.Detail);
            Check("Running: nothing configured again, the game's movement tick is back",
                !RunningPatch.Installed && NativeCode.Holds(RunningPatch.HookRva, NativeCode.Hex(RunningPatch.HookBytes)), $"hook installed {RunningPatch.Installed}");
        }

        private static bool OnlyWalking(SortedDictionary<int, int> seen) => seen.Keys.All(v => v <= 0);

        private IEnumerable<bool> RunWalk(RunPhase p, int y)
        {
            var units = GameUnitManagerAPI.Instance;
            foreach (eChimps t in new[] { eChimps.CHIMP_TYPE_SWORDSMAN, eChimps.CHIMP_TYPE_KNIGHT })
                RunningPatch.Set(t, t == p.Unit ? p.Mode : RunningPatch.Game, t == p.Unit ? p.Strength : RunningPatch.Own);
            UnitPatches.Commit("self-test: " + p.Name);
            p.Installed = RunningPatch.Installed;

            int unit = Spawn(p.Unit, _upX, y, 1), target = 0, targetHp = 0;
            var from = units.GetCurrentLocalTilePosition(unit);
            int tx = from.X + UpWalkTiles, ty = from.Y, orders = 0, lastOrder = int.MinValue / 2;
            if (p.Charge)
            {
                target = Spawn(eChimps.CHIMP_TYPE_PIKEMAN, from.X + UpChargeTiles, from.Y, 2);
                Pin(target);
                targetHp = units.GetCurrentHealth(target);
            }
            else units.MoveToTile(unit, tx, ty);
            int start = SimTick();
            int limit = p.Charge ? UpChargeTicks : UpWalkTicks;
            bool switched = false;
            int startX = from.X;
            while (SimTick() - start < limit)
            {
                // The charge is the knight's own engagement of a nearby enemy (as the Knight stage of HeadlessSelfTest.cs);
                // an attack order only if it has not hit after 600 ticks.
                if (p.Charge && SimTick() - start >= 600 && SimTick() - lastOrder >= 200)
                {
                    int tribe = UnitTribe(unit);
                    if (tribe > 0 && GameTribeManagerAPI.Instance.AttackUnit(tribe, target)) orders++;
                    lastOrder = SimTick();
                }
                int v = GU16(unit, RunValue);
                var into = switched ? p.AfterSwitch : p.Seen;
                into.TryGetValue(v, out int n); into[v] = n + 1;
                int anim = GU32(unit, Animation);
                if (anim == 0x81) p.Animations++;
                p.AnimationsSeen.TryGetValue(anim, out int an); p.AnimationsSeen[anim] = an + 1;
                bool done = p.Charge ? units.GetCurrentHealth(target) < targetHp : At(unit, tx, ty);
                if (done) { p.Ticks = SimTick() - start; break; }
                if (p.SwitchHalfway && !switched && units.GetCurrentLocalTilePosition(unit).X - startX >= UpWalkTiles / 2)
                {
                    RunningPatch.Set(p.Unit, RunningPatch.Game, RunningPatch.Own);
                    UnitPatches.Commit("self-test: switched to game half way");
                    switched = true;
                    p.Installed = RunningPatch.Installed;
                }
                yield return false;
            }
            p.Detail = (p.Ticks > 0 ? $"{(p.Charge ? "first hit" : "arrived")} after {p.Ticks} ticks" : $"no {(p.Charge ? "hit" : "arrival")} within {limit} ticks (at {Pos(unit)})") +
                       $"; run values seen (value x samples): {SeenText(p.Seen)}; running animation samples {p.Animations} (+0x660 seen: {string.Join(", ", p.AnimationsSeen.Select(kv => $"0x{kv.Key:X} x{kv.Value}"))}); hook installed {p.Installed}" +
                       (p.Charge ? $"; attack orders accepted {orders}" : "") +
                       (p.SwitchHalfway ? $"; after the switch: {SeenText(p.AfterSwitch)}" : "");

            if (p.SwitchHalfway && p.Ticks > 0)
            {
                // The next order after the switch: the game's own move code sets the run value (0 = walking).
                units.MoveToTile(unit, from.X, ty);
                int back = SimTick(), backTicks = -1;
                while (SimTick() - back < UpWalkTicks)
                {
                    int v = GU16(unit, RunValue);
                    p.NextWalk.TryGetValue(v, out int n); p.NextWalk[v] = n + 1;
                    if (At(unit, from.X, ty)) { backTicks = SimTick() - back; break; }
                    yield return false;
                }
                p.Detail += $"; next walk {(backTicks > 0 ? backTicks + " ticks" : "not finished")}, run values seen {SeenText(p.NextWalk)}";
            }
            units.DeleteUnitSafe(unit);
            if (target > 0) units.DeleteUnitSafe(target);
            Note($"Running phase '{p.Name}': {p.Detail}");
        }

        private static string SeenText(SortedDictionary<int, int> seen) => seen.Count == 0 ? "none" : string.Join(", ", seen.Select(kv => $"{kv.Key} x{kv.Value}"));

        // ===================================================
        // C. Siege projectile damage
        // ===================================================

        private sealed class StoneShot
        {
            internal string Name;
            internal int Before = -1, After = -1;
            internal bool Killed, Hit;
            internal string Detail = "not run";
        }

        private IEnumerable<bool> SiegePart()
        {
            ExtendDeadline(450);
            const eChimps pikeman = eChimps.CHIMP_TYPE_PIKEMAN;
            byte[] hookBytes = NativeCode.Hex(SiegeProjectilePatch.HookBytes);
            Check("Siege projectile damage: the generated CSV installs nothing (default-CSV control)",
                !SiegeProjectilePatch.Installed && NativeCode.Holds(SiegeProjectilePatch.HookRva, hookBytes) &&
                Enum.GetValues(typeof(SiegeProjectileType)).Cast<SiegeProjectileType>().All(p => SiegeProjectilePatch.Get(p, pikeman) == SiegeProjectilePatch.Unset),
                $"hook installed {SiegeProjectilePatch.Installed}");

            int source = Spawn(eChimps.CHIMP_TYPE_CATAPULT, _upX + 30, _upY + 44, 1);
            Pin(source);
            var shots = new List<StoneShot>();
            int lane = 0;
            IEnumerable<bool> Fire(string name, Projectile type, StoneShot s)
            {
                s.Name = name;
                shots.Add(s);
                return ShootAt(source, type, _upX + 40, _upY + 44 + 3 * (lane++ % 10) - 12, s);
            }

            var gameStone = new StoneShot(); var gameBolt = new StoneShot();
            try
            {
                // Stones fly to a world position and land on one tile (bolts follow their target). Measured: aimed at the
                // target's tile corner (world = tile x 8), a stone flying in +x or +y ended one tile short on that axis
                // (run-20261207-225035, run-20261207-225812: every -y lane hit, every +y lane missed). Aimed at the tile
                // centre (corner + 4) it lands on the tile from either side. The control stone tries the centre first.
                foreach (var aim in new[] { (4, 4), (4, 0), (0, 0) })
                {
                    _upAim = aim;
                    gameStone = new StoneShot();
                    shots.RemoveAll(s => s.Name == "game Catapult stone");
                    foreach (bool _ in Fire("game Catapult stone", Projectile.CatapultRocks, gameStone)) yield return false;
                    gameStone.Detail += $" (aim +{aim.Item1},+{aim.Item2})";
                    if (gameStone.Hit) break;
                }
                Note($"Siege stones aimed at the target's tile corner +{_upAim.Item1},+{_upAim.Item2} (world units)");
                foreach (bool _ in Fire("game Ballista bolt", Projectile.BallistaBolt, gameBolt)) yield return false;

                SiegeProjectilePatch.Set(SiegeProjectileType.Mangonel, pikeman, 11);
                SiegeProjectilePatch.Set(SiegeProjectileType.Catapult, pikeman, 7);
                SiegeProjectilePatch.Set(SiegeProjectileType.Trebuchet, pikeman, 9);
                UnitPatches.Commit("self-test: siege projectile cells set");
                Check("Siege projectile damage: cells set, hook installed", SiegeProjectilePatch.Installed, Refused());

                var mangonel = new StoneShot(); var catapult = new StoneShot(); var trebuchet = new StoneShot(); var bolt = new StoneShot(); var above = new StoneShot();
                foreach (bool _ in Fire("Mangonel stone, cell 11", Projectile.MangongelRocks, mangonel)) yield return false;
                foreach (bool _ in Fire("Catapult stone, cell 7", Projectile.CatapultRocks, catapult)) yield return false;
                foreach (bool _ in Fire("Trebuchet stone, cell 9", Projectile.TrebutchetRocks, trebuchet)) yield return false;
                foreach (bool _ in Fire("Ballista bolt with the hook installed", Projectile.BallistaBolt, bolt)) yield return false;
                SiegeProjectilePatch.Set(SiegeProjectileType.Catapult, pikeman, 25000);
                UnitPatches.Commit("self-test: a cell above the instant-kill threshold");
                foreach (bool _ in Fire("Catapult stone, cell 25000", Projectile.CatapultRocks, above)) yield return false;

                if (!gameStone.Hit) Note($"SKIP siege projectile damage: the control stone did not hit ({gameStone.Detail})");
                else
                {
                    Check("Siege projectile damage, control: the game's stone kills a Pikeman at once", gameStone.Killed, gameStone.Detail);
                    foreach (var (s, want) in new[] { (mangonel, 11), (catapult, 7), (trebuchet, 9) })
                        Check($"Siege projectile damage: {s.Name} does exactly that", s.Hit && !s.Killed && s.Before - s.After == want, s.Detail);
                    Check("Siege projectile damage: a cell above the instant-kill threshold kills", above.Killed, above.Detail);
                }
                if (!gameBolt.Hit) Note($"SKIP Ballista coexistence: the control bolt did not hit ({gameBolt.Detail})");
                else Check("Siege projectile damage leaves Ballista bolts alone (same result with and without the hook)",
                    bolt.Hit && bolt.Killed == gameBolt.Killed && bolt.Before - bolt.After == gameBolt.Before - gameBolt.After,
                    $"without: {gameBolt.Detail}; with: {bolt.Detail}");
                Check("Siege projectile damage: shots measured", shots.Any(s => s.Hit), string.Join("; ", shots.Select(s => s.Name + ": " + s.Detail)));
            }
            finally
            {
                foreach (SiegeProjectileType p in Enum.GetValues(typeof(SiegeProjectileType))) SiegeProjectilePatch.Set(p, pikeman, SiegeProjectilePatch.Unset);
                UnitPatches.Commit("self-test: siege projectile cells unset");
                GameUnitManagerAPI.Instance.DeleteUnitSafe(source);
            }
            Check("Siege projectile damage: no cell set, the game's code is back", !SiegeProjectilePatch.Installed && NativeCode.Holds(SiegeProjectilePatch.HookRva, hookBytes),
                $"hook installed {SiegeProjectilePatch.Installed}");
        }

        private (int, int) _upAim;

        private IEnumerable<bool> ShootAt(int source, Projectile type, int x, int y, StoneShot s)
        {
            var units = GameUnitManagerAPI.Instance;
            int target = Spawn(eChimps.CHIMP_TYPE_PIKEMAN, x, y, 2);
            Pin(target);
            s.Before = units.GetCurrentHealth(target);
            var from = units.GetCurrentWorldTilePosition(source);
            var to = units.GetCurrentWorldTilePosition(target);
            bool stone = type != Projectile.BallistaBolt;
            int ax = stone ? (to.X & ~7) + _upAim.Item1 : to.X, ay = stone ? (to.Y & ~7) + _upAim.Item2 : to.Y;
            long id = GameProjectileManagerAPI.Instance.CreateProjectile(source, 1, from.X, from.Y, Elevation(source), ax, ay, Elevation(target), type, target);
            int start = SimTick(), hitAt = -1, flying = 0;
            string firstState = ProjectileState((int)id), lastState = firstState;
            while (SimTick() - start < UpStoneTicks)
            {
                string state = ProjectileState((int)id);
                if (state != null) { flying = SimTick() - start; lastState = state; }
                if (!Alive(target) || units.GetCurrentHealth(target) < s.Before)
                {
                    if (hitAt < 0) hitAt = SimTick();
                    if (SimTick() - hitAt >= 5) break;   // let a kill finish
                }
                yield return false;
            }
            bool alive = Alive(target);
            s.After = alive ? units.GetCurrentHealth(target) : 0;
            s.Killed = !alive || s.After <= 0;
            s.Hit = s.Killed || s.After < s.Before;
            s.Detail = $"{type} (projectile {id}) from {from.X},{from.Y} to {to.X},{to.Y}: Pikeman health {s.Before} -> {(s.Killed ? "killed" : s.After.ToString())}" +
                       (hitAt > 0 ? $" {hitAt - start} ticks after the shot" : $", no change within {UpStoneTicks} ticks") +
                       $"; projectile at the shot: {firstState ?? "gone"}; last seen after {flying} ticks: {lastState ?? "gone"}; elevations {Elevation(source)} / {(alive ? Elevation(target) : -1)}";
            if (alive) units.DeleteUnitSafe(target);
            Note($"Siege shot '{s.Name}': {s.Detail}");
        }

        /// <summary>The projectile while it is in the air (null when its slot is free or holds another type).</summary>
        private static unsafe string ProjectileState(int id)
        {
            if (id <= 0 || !GameProjectileManagerAPI.Instance.TryGetProjectileById(id, out GameProjectile* g) || g->r_AliveState == AliveState.None) return null;
            return $"{g->r_ProjectileType} {g->r_AliveState} tile {g->r_CurrentTileX},{g->r_CurrentTileY} target {g->r_TargetWorldTileX},{g->r_TargetWorldTileY} " +
                   $"elev {g->r_SourceElevation}->{g->r_TargetElevation} dh {g->r_HeightElevationDelta} unit {g->r_TargetUnidId}";
        }

        private static unsafe int Elevation(int unit) =>
            GameUnitManagerAPI.Instance.TryGetUnitById(unit, out GameUnit* u) ? u->r_HeightElevation : 0;

        /// <summary>Alive, including a unit spawned this tick (AliveState.NeedsInit until its first tick, see UnitCapHandler).</summary>
        private static unsafe bool Alive(int unit) =>
            GameUnitManagerAPI.Instance.TryGetUnitById(unit, out GameUnit* u) && (u->r_AliveState == AliveState.IsAlive || u->r_AliveState == AliveState.NeedsInit);

        // ===================================================
        // D. Host config sync, one process
        // ===================================================

        private IEnumerable<bool> HostSyncPart()
        {
            ExtendDeadline(120);
            var pikeB = StructureDamagePatch.Find(eChimps.CHIMP_TYPE_PIKEMAN, StructureDamagePatch.Kind.Building);
            int own = pikeB.Desired;
            var ownSites = StructureDamagePatch.Sites.Select(s => s.Desired).ToArray();
            var entries = ConfigSyncManager.SelfTestOwnEntries();
            if (!entries.TryGetValue(SyncFileId.Units, out byte[] unitsFile) || !entries.TryGetValue(SyncFileId.SiegeProjectileDamage, out byte[] siegeFile))
            {
                Check("Host config sync: this PC's Units file and siege CSV to send", false, $"files packed: {string.Join(", ", entries.Keys)}");
                yield break;
            }
            string units = Encoding.UTF8.GetString(unitsFile);
            units = SetTomlKey(units, "[CHIMP_TYPE_PIKEMAN]", "BuildingDamage", HostPikeBuildingDamage.ToString());
            units = SetTomlKey(units, "[CHIMP_TYPE_SWORDSMAN]", "Running", "\"always\"");
            entries[SyncFileId.Units] = Encoding.UTF8.GetBytes(units);
            entries[SyncFileId.SiegeProjectileDamage] = Encoding.UTF8.GetBytes(SetCsvCell(Encoding.UTF8.GetString(siegeFile), "CHIMP_TYPE_PIKEMAN", "Catapult", HostCatapultOnPikeman));
            byte[] package = ConfigSyncCodec.Pack(ConfigSyncCodec.WireVersion(PluginInfo.PLUGIN_VERSION, PluginInfo.SIMULATION_VERSION), entries, out byte[] hash, out _);
            bool hostDirExisted = Directory.Exists(ConfigPaths.HostSyncDir);
            Note($"Host config sync: pretend host package {package.Length} bytes, hash {ConfigSyncCodec.ShortHash(hash)} (this PC's files with Pikeman BuildingDamage {HostPikeBuildingDamage}, " +
                 $"Swordsman Running \"always\", Catapult on Pikeman {HostCatapultOnPikeman})");

            bool applied = false;
            try
            {
                applied = ConfigSyncManager.SelfTestJoinAsClient(package);
                Check("Host config sync: the host's files apply to the tables, the game's code waits for the next map start",
                    applied && pikeB.Desired == HostPikeBuildingDamage && StructureDamagePatch.Live(pikeB) == own && !RunningPatch.Installed && !SiegeProjectilePatch.Installed && !UnitPatches.InSync(),
                    $"applied {applied}; Pikeman BuildingDamage configured {pikeB.Desired}, game code {StructureDamagePatch.Live(pikeB)}; Running hook {RunningPatch.Installed}; siege hook {SiegeProjectilePatch.Installed}; in sync {UnitPatches.InSync()}");
                yield return false;
                UnitPatches.Commit("self-test: next map start with the host's configs");
                Check("Host config sync: at the map start the host's values are in the game's code",
                    StructureDamagePatch.Live(pikeB) == HostPikeBuildingDamage && RunningPatch.Installed && RunningPatch.Mode(eChimps.CHIMP_TYPE_SWORDSMAN) == RunningPatch.Always &&
                    SiegeProjectilePatch.Installed && SiegeProjectilePatch.Get(SiegeProjectileType.Catapult, eChimps.CHIMP_TYPE_PIKEMAN) == HostCatapultOnPikeman && UnitPatches.InSync(),
                    $"Pikeman BuildingDamage {StructureDamagePatch.Live(pikeB)}; Swordsman Running {RunningPatch.Mode(eChimps.CHIMP_TYPE_SWORDSMAN)} (hook {RunningPatch.Installed}); " +
                    $"Catapult on Pikeman {SiegeProjectilePatch.Get(SiegeProjectileType.Catapult, eChimps.CHIMP_TYPE_PIKEMAN)} (hook {SiegeProjectilePatch.Installed})");
                string status = ConfigSyncManager.SelfTestStatus;
                Note("Lobby tab status as the pretend client: " + (status ?? "no lobby tab in this session"));
            }
            finally
            {
                ConfigSyncManager.SelfTestLeave();
                UnitPatches.Commit("self-test: next map start with this PC's own configs");
                if (!hostDirExisted && Directory.Exists(ConfigPaths.HostSyncDir))
                {
                    try { Directory.Delete(ConfigPaths.HostSyncDir, true); }
                    catch (Exception ex) { Note("Could not remove the self-test's host files: " + ex.Message); }
                }
            }
            var differ = StructureDamagePatch.Sites.Where((s, i) => s.Desired != ownSites[i] || StructureDamagePatch.Live(s) != s.Desired).Select(s => s.Name).ToList();
            Check("Host config sync: leaving reverts exactly (every constant, both hooks removed, the game's bytes back)",
                applied && differ.Count == 0 && pikeB.Desired == own && !ConfigPaths.UseHostSyncFiles &&
                !RunningPatch.Installed && NativeCode.Holds(RunningPatch.HookRva, NativeCode.Hex(RunningPatch.HookBytes)) &&
                !SiegeProjectilePatch.Installed && NativeCode.Holds(SiegeProjectilePatch.HookRva, NativeCode.Hex(SiegeProjectilePatch.HookBytes)) && UnitPatches.InSync(),
                $"constants differing from this PC's: {(differ.Count == 0 ? "none" : string.Join(", ", differ))}; Pikeman BuildingDamage {StructureDamagePatch.Live(pikeB)} (own {own}); " +
                $"host files in use {ConfigPaths.UseHostSyncFiles}; Running hook {RunningPatch.Installed}; siege hook {SiegeProjectilePatch.Installed}; in sync {UnitPatches.InSync()}");
        }

        /// <summary>The runner's Set-CdtTomlKey (RunnerLib.ps1): replace or add "key = value" in a section.</summary>
        private static string SetTomlKey(string text, string header, string key, string value)
        {
            var section = Regex.Match(text, "(?ms)^" + Regex.Escape(header) + "[ \\t]*\\r?\\n(?<body>.*?)(?=^\\[|\\z)");
            if (!section.Success) throw new InvalidOperationException("section " + header + " not found");
            var body = section.Groups["body"];
            var line = Regex.Match(body.Value, "(?m)^" + Regex.Escape(key) + "[ \\t]*=.*?(?=\\r?$)");
            if (line.Success)
            {
                int start = body.Index + line.Index;
                return text.Substring(0, start) + key + " = " + value + text.Substring(start + line.Length);
            }
            return text.Substring(0, body.Index) + key + " = " + value + "\r\n" + text.Substring(body.Index);
        }

        /// <summary>One cell of a generated matrix CSV (rows = defenders, header row = attackers).</summary>
        private static string SetCsvCell(string csv, string row, string column, int value)
        {
            string[] lines = csv.Split('\n');
            int col = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                string trimmed = lines[i].Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#")) continue;
                string[] cells = lines[i].TrimEnd('\r').Split(',');
                if (col < 0) { col = Array.FindIndex(cells, c => c.Trim() == column); continue; }
                if (col <= 0 || cells.Length <= col || cells[0].Trim() != row) continue;
                cells[col] = " " + value;
                lines[i] = string.Join(",", cells) + (lines[i].EndsWith("\r") ? "\r" : "");
                return string.Join("\n", lines);
            }
            throw new InvalidOperationException($"cell {row} / {column} not found in the siege projectile CSV");
        }
    }
}
