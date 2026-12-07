// Config/Toml/Units/Properties/StructureDamagePatch.cs
//
// PURPOSE: The damage one hit of a unit does to buildings, fortifications (towers, gatehouses) and walls
//          (GitLab #21; contributed in GitHub PR 7, reworked in 2.12.0). Units file: BuildingDamage, FortificationDamage,
//          WallDamage.
//
// HOW THE GAME DOES IT (CrusaderDE.dll game build 24816905, NativeCode.KnownBuildSha256): each unit's update function
//   (unit function table RVA 0x321CB0, entry = unit type) loads these three numbers as constants ("mov r32, imm32")
//   before it damages a structure. Writing the 4-byte constant changes that unit only. Every site below was checked on
//   that file: the bytes, and that the site lies in the function the table holds for its unit (.pdata range).
//
// WHAT THIS DOES: the handlers set a DESIRED value per site; UnitPatches.Commit writes the constants that differ from
//   the game's code (launch, engine-thread map events only). Before the first write of a site: the known build, the
//   game's bytes on disk, the opcode in memory and a constant that is the game's or ours, the site inside the update the
//   unit function table runs for that unit NOW (the Script Extender's RegisterAIStateTracker runs a copy, and a constant
//   in the game's function would then do nothing), and APIShared's registry (Exclusive, 4 bytes). Restore = the game's
//   constant (TemplateBaseline, host sync revert).
//
// IMPORTANT FOR AI AGENTS:
// - Not every unit has all three constants: where the game keeps a value in a shared register there is no site and
//   the property is not offered (e.g. no FortificationDamage for archers and spearmen).
// - 1..Max only. 0 is not accepted: the Tweaker's structure damage multipliers raise a 0 hit to 1 when any of them is
//   not 1.0 and leave it at 0 otherwise (StructureDamageMultiplierHandler), so 0 would depend on the CFG. Max 30000:
//   the game adds 10 x the damage of every hit to a 32-bit global (RVA 0x3665F48), which overflows sooner the larger it is.
// - The Structures file and the structure damage multipliers (Script Extender events) still apply on top.
//
using System.Collections.Generic;
using System.Linq;
using CrusaderDETweaker.Config.Core;
using CrusaderDETweaker.Config.Toml.Core;
using SHCDESE.Interop;

namespace CrusaderDETweaker.Config.Toml.Units.Properties
{
    internal static class StructureDamagePatch
    {
        internal enum Kind { Building, Fortification, Wall }

        internal sealed class Site
        {
            internal readonly eChimps Unit;
            internal readonly Kind Kind;
            internal readonly uint Rva;          // of the instruction
            internal readonly byte[] Opcode;     // everything before the 4-byte constant
            internal readonly int Game;
            internal int Desired;                // what the configs ask for (Game = the game's code)
            internal bool Claimed;               // APIShared accepted (or absent)
            internal string ClaimProblem;        // APIShared refused: final for this process

            internal Site(eChimps unit, Kind kind, uint rva, string opcode, int game)
            {
                Unit = unit; Kind = kind; Rva = rva; Opcode = NativeCode.Hex(opcode); Game = game; Desired = game;
            }

            internal uint ValueRva => Rva + (uint)Opcode.Length;

            internal string Name => $"{Unit} {Kind}Damage";
        }

        internal static readonly Site[] Sites =
        {
            new Site(eChimps.CHIMP_TYPE_TUNNELER, Kind.Building, 0x12F4FA, "BA", 20),
            new Site(eChimps.CHIMP_TYPE_TUNNELER, Kind.Fortification, 0x12F4FF, "41 BA", 4),
            new Site(eChimps.CHIMP_TYPE_TUNNELER, Kind.Wall, 0x12F4CE, "BA", 6),
            new Site(eChimps.CHIMP_TYPE_ARCHER, Kind.Building, 0x14019A, "41 BE", 4),
            new Site(eChimps.CHIMP_TYPE_ARCHER, Kind.Wall, 0x140170, "41 BE", 2),
            new Site(eChimps.CHIMP_TYPE_XBOWMAN, Kind.Building, 0x142530, "BD", 4),
            new Site(eChimps.CHIMP_TYPE_XBOWMAN, Kind.Fortification, 0x142518, "BD", 2),
            new Site(eChimps.CHIMP_TYPE_XBOWMAN, Kind.Wall, 0x1424ED, "BD", 2),
            new Site(eChimps.CHIMP_TYPE_SPEARMAN, Kind.Building, 0x144073, "41 BF", 8),
            new Site(eChimps.CHIMP_TYPE_SPEARMAN, Kind.Wall, 0x144038, "41 BF", 4),
            new Site(eChimps.CHIMP_TYPE_PIKEMAN, Kind.Building, 0x1459C3, "41 BA", 20),
            new Site(eChimps.CHIMP_TYPE_PIKEMAN, Kind.Fortification, 0x1459C9, "41 B8", 4),
            new Site(eChimps.CHIMP_TYPE_PIKEMAN, Kind.Wall, 0x145998, "41 BA", 6),
            new Site(eChimps.CHIMP_TYPE_MACEMAN, Kind.Building, 0x14747C, "41 BA", 35),
            new Site(eChimps.CHIMP_TYPE_MACEMAN, Kind.Fortification, 0x14748B, "B9", 4),
            new Site(eChimps.CHIMP_TYPE_MACEMAN, Kind.Wall, 0x147451, "41 BA", 6),
            new Site(eChimps.CHIMP_TYPE_SWORDSMAN, Kind.Building, 0x1489F1, "BA", 70),
            new Site(eChimps.CHIMP_TYPE_SWORDSMAN, Kind.Fortification, 0x1489FF, "B9", 6),
            new Site(eChimps.CHIMP_TYPE_SWORDSMAN, Kind.Wall, 0x1489C7, "BA", 10),
            new Site(eChimps.CHIMP_TYPE_KNIGHT, Kind.Building, 0x149A49, "BA", 70),
            new Site(eChimps.CHIMP_TYPE_KNIGHT, Kind.Fortification, 0x149A4E, "41 BA", 6),
            new Site(eChimps.CHIMP_TYPE_KNIGHT, Kind.Wall, 0x149A1F, "BA", 10),
            new Site(eChimps.CHIMP_TYPE_MONK, Kind.Building, 0x1517C8, "BA", 20),
            new Site(eChimps.CHIMP_TYPE_MONK, Kind.Wall, 0x15179E, "BA", 4),
            new Site(eChimps.CHIMP_TYPE_LORD, Kind.Building, 0x15C042, "41 BA", 70),
            new Site(eChimps.CHIMP_TYPE_LORD, Kind.Fortification, 0x15C028, "41 BA", 6),
            new Site(eChimps.CHIMP_TYPE_LORD, Kind.Wall, 0x15BFF2, "41 BA", 10),
            new Site(eChimps.CHIMP_TYPE_ARAB_BOW, Kind.Building, 0x1686A0, "41 BE", 4),
            new Site(eChimps.CHIMP_TYPE_ARAB_BOW, Kind.Wall, 0x168675, "41 BE", 2),
            new Site(eChimps.CHIMP_TYPE_ARAB_SLINGER, Kind.Building, 0x16B9F4, "BD", 4),
            new Site(eChimps.CHIMP_TYPE_ARAB_SLINGER, Kind.Wall, 0x16B9CA, "BD", 2),
            new Site(eChimps.CHIMP_TYPE_ARAB_ASSASIN, Kind.Building, 0x16D4F6, "41 BA", 70),
            new Site(eChimps.CHIMP_TYPE_ARAB_ASSASIN, Kind.Fortification, 0x16D4F1, "BA", 6),
            new Site(eChimps.CHIMP_TYPE_ARAB_ASSASIN, Kind.Wall, 0x16D4C7, "41 BA", 10),
            new Site(eChimps.CHIMP_TYPE_ARAB_HORSEMAN, Kind.Building, 0x16EC6D, "BE", 4),
            new Site(eChimps.CHIMP_TYPE_ARAB_HORSEMAN, Kind.Wall, 0x16EC43, "BE", 2),
            new Site(eChimps.CHIMP_TYPE_ARAB_SWORDSMAN, Kind.Building, 0x16FBAB, "41 BA", 170),
            new Site(eChimps.CHIMP_TYPE_ARAB_SWORDSMAN, Kind.Fortification, 0x16FBBA, "B9", 15),
            new Site(eChimps.CHIMP_TYPE_ARAB_SWORDSMAN, Kind.Wall, 0x16FB80, "41 BA", 25),
            new Site(eChimps.CHIMP_TYPE_ARAB_GRENADIER, Kind.Building, 0x170CF5, "BD", 4),
            new Site(eChimps.CHIMP_TYPE_ARAB_GRENADIER, Kind.Wall, 0x170CCB, "BD", 2),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_CAMEL_LANCER, Kind.Building, 0x173842, "BA", 8),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_CAMEL_LANCER, Kind.Fortification, 0x173850, "B9", 3),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_CAMEL_LANCER, Kind.Wall, 0x173818, "BA", 4),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_EUNUCH, Kind.Building, 0x175E13, "41 BA", 35),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_EUNUCH, Kind.Fortification, 0x175E0E, "BA", 3),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_EUNUCH, Kind.Wall, 0x175DE3, "41 BA", 5),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_SKIRMISHER, Kind.Building, 0x178FFC, "41 BE", 8),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_SKIRMISHER, Kind.Fortification, 0x179013, "B8", 3),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_SKIRMISHER, Kind.Wall, 0x178FD1, "41 BE", 4),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_HEAVY_CAMEL, Kind.Building, 0x17AD39, "41 BA", 35),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_HEAVY_CAMEL, Kind.Fortification, 0x17AD34, "BE", 4),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_HEAVY_CAMEL, Kind.Wall, 0x17AD09, "41 BA", 6),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_SAPPER, Kind.Building, 0x17BFB0, "41 BA", 140),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_SAPPER, Kind.Fortification, 0x17BFBF, "B9", 12),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_SAPPER, Kind.Wall, 0x17BF88, "41 BA", 30),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_DEMOLISHER, Kind.Building, 0x17DD1B, "41 BA", 120),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_DEMOLISHER, Kind.Fortification, 0x17DD2A, "B9", 10),
            new Site(eChimps.CHIMP_TYPE_BEDOUIN_DEMOLISHER, Kind.Wall, 0x17DCE6, "41 BA", 20),
        };

        internal static Site Find(eChimps unit, Kind kind)
        {
            foreach (Site s in Sites)
                if (s.Unit == unit && s.Kind == kind) return s;
            return null;
        }

        /// <summary>The constant in the game's code right now (the game's value when the build is not the known one).</summary>
        internal static int Live(Site site) => NativeCode.IsKnownBuild(out _) ? NativeCode.ReadInt32(site.ValueRva) : site.Game;

        /// <summary>Sets what the configs ask for; reaches the game's code at the next UnitPatches.Commit.</summary>
        internal static void SetDesired(Site site, int value) => site.Desired = value;

        /// <summary>
        /// True when the site may be written now: known build, the game's instruction on disk, the opcode in memory with
        /// the game's or our constant, inside the update the unit function table runs for the unit, and APIShared's claim
        /// (asked once, only when <paramref name="claim"/>).
        /// </summary>
        internal static bool CanWrite(Site site, bool claim, out string problem)
        {
            var expected = new List<byte>(site.Opcode);
            expected.AddRange(System.BitConverter.GetBytes(site.Game));
            if (!NativeCode.FileHolds(site.Rva, expected.ToArray(), out problem)) return false;
            if (!NativeCode.Holds(site.Rva, site.Opcode))
            {
                problem = $"the game code at RVA 0x{site.Rva:X} was changed by another mod";
                return false;
            }
            int live = NativeCode.ReadInt32(site.ValueRva);
            if (live != site.Game && !site.Claimed)
            {
                problem = $"another mod changed the constant at RVA 0x{site.ValueRva:X} ({live}, game {site.Game})";
                return false;
            }
            if (!NativeCode.InUnitFunction(site.Unit, site.Rva, site.Opcode.Length + 4, out problem)) return false;
            if (site.ClaimProblem != null) { problem = site.ClaimProblem; return false; }
            if (!site.Claimed && claim)
            {
                if (!NativeCode.Claim($"StructureDamage.{site.Unit}.{site.Kind}",
                        new[] { new NativeCode.Span(site.ValueRva, System.BitConverter.GetBytes(site.Game), false) }, out problem))
                {
                    site.ClaimProblem = problem;
                    return false;
                }
                site.Claimed = true;
            }
            return true;
        }

        /// <summary>UnitPatches.Commit only: write every constant that differs from the desired value.</summary>
        internal static void Commit(string reason)
        {
            if (Untouched()) return;   // nothing configured and nothing ever written: the DLL is not even read
            if (!NativeCode.IsKnownBuild(out string buildProblem))
            {
                WarnOnce(null, $"[StructureDamage] Not applied: {buildProblem}.");
                return;
            }
            var changed = new List<string>();
            foreach (Site site in Sites)
            {
                int live = Live(site);
                if (live == site.Desired) continue;
                if (!CanWrite(site, true, out string problem))
                {
                    if (site.Desired != site.Game) WarnOnce(site, $"[{site.Kind}Damage] {site.Unit}: {site.Desired} not applied, {problem}.");
                    continue;
                }
                NativeCode.WriteCode(site.ValueRva, System.BitConverter.GetBytes(site.Desired));
                changed.Add($"{site.Name} {live} -> {site.Desired}");
            }
            if (changed.Count > 0)
                Plugin.Logger.LogInfo($"[StructureDamage] {reason}: game code changed: {string.Join(", ", changed)}.");
        }

        private static readonly HashSet<string> Warned = new HashSet<string>();

        private static void WarnOnce(Site site, string text)
        {
            if (Warned.Add(text)) Plugin.Logger.LogWarning(text);
        }

        /// <summary>Nothing configured and no site ever claimed (so never written).</summary>
        private static bool Untouched() => Sites.All(s => s.Desired == s.Game && !s.Claimed);

        /// <summary>True when every site that can be written holds its desired value.</summary>
        internal static bool InSync()
        {
            if (Untouched() || !NativeCode.IsKnownBuild(out _)) return true;
            foreach (Site site in Sites)
                if (Live(site) != site.Desired && CanWrite(site, false, out _)) return false;
            return true;
        }

        /// <summary>One line per configured (non-game) value this PC cannot apply.</summary>
        internal static void CollectRefusals(List<string> refusals)
        {
            if (Untouched()) return;
            int configured = Sites.Count(s => s.Desired != s.Game);
            if (configured == 0) return;
            if (!NativeCode.IsKnownBuild(out string buildProblem))
            {
                refusals.Add($"structure damage ({configured} values): {buildProblem}");
                return;
            }
            foreach (Site site in Sites)
            {
                if (site.Desired == site.Game) continue;
                if (Live(site) == site.Desired) continue;
                if (!CanWrite(site, false, out string problem))
                    refusals.Add($"{site.Name} {site.Desired} ({problem})");
            }
        }
    }

    internal abstract class StructureDamageProperty : PropertyHandler<eChimps, int>
    {
        internal const int Min = 1, Max = 30000;
        private readonly StructureDamagePatch.Kind _kind;

        private protected StructureDamageProperty(string name, StructureDamagePatch.Kind kind) : base(name)
        {
            _kind = kind;
        }

        internal override bool CanApplyTo(eChimps unit) => StructureDamagePatch.Find(unit, _kind) != null;

        internal override bool ValidateValue(int value) => value >= Min && value <= Max;

        protected override bool TryGetOriginalValue(eChimps unit, out int value)
        {
            var site = StructureDamagePatch.Find(unit, _kind);
            value = site?.Game ?? 0;
            return site != null;
        }

        /// <summary>The desired value (the game code follows at the next safe point; TemplateBaseline restores the game's).</summary>
        protected override bool TryGetFromAPI(eChimps unit, out int value)
        {
            var site = StructureDamagePatch.Find(unit, _kind);
            value = site?.Desired ?? 0;
            return site != null;
        }

        protected override void SetToAPI(eChimps unit, int value)
        {
            var site = StructureDamagePatch.Find(unit, _kind);
            if (site != null) StructureDamagePatch.SetDesired(site, value);
        }
    }

    internal sealed class BuildingDamageProperty : StructureDamageProperty
    {
        public BuildingDamageProperty() : base("BuildingDamage", StructureDamagePatch.Kind.Building) { }
    }

    internal sealed class FortificationDamageProperty : StructureDamageProperty
    {
        public FortificationDamageProperty() : base("FortificationDamage", StructureDamagePatch.Kind.Fortification) { }
    }

    internal sealed class WallDamageProperty : StructureDamageProperty
    {
        public WallDamageProperty() : base("WallDamage", StructureDamagePatch.Kind.Wall) { }
    }
}
