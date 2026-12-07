// Config/Toml/Units/Properties/StructureDamagePatch.cs
//
// PURPOSE: The damage one hit of a unit does to buildings, fortifications (towers, gatehouses) and walls
//          (GitLab #21). Units file: BuildingDamage, FortificationDamage, WallDamage.
//
// HOW THE GAME DOES IT (CrusaderDE.dll, game 2.8.2): each unit's update function (unit function table RVA 0x321CB0)
//   loads these three numbers as constants ("mov r32, imm32") before it damages a structure. Writing the 4-byte
//   constant changes that unit only.
//
// IMPORTANT FOR AI AGENTS:
// - Not every unit has all three constants: where the game keeps a value in a shared register there is no site and
//   the property is not offered (e.g. no FortificationDamage for archers and spearmen).
// - The Structures file and the structure damage multipliers (Script Extender events) still apply on top.
//
using System.Collections.Generic;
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
            internal bool Verified, Refused;

            internal Site(eChimps unit, Kind kind, uint rva, string opcode, int game)
            {
                Unit = unit; Kind = kind; Rva = rva; Opcode = NativeCode.Hex(opcode); Game = game;
            }

            internal uint ValueRva => Rva + (uint)Opcode.Length;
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

        /// <summary>The value in the game's code right now.</summary>
        internal static int Read(Site site) => NativeCode.ReadInt32(site.ValueRva);

        internal static void Write(Site site, int value)
        {
            if (!Ensure(site)) return;
            NativeCode.Write(site.ValueRva, System.BitConverter.GetBytes(value));
        }

        /// <summary>Checks the instruction and claims it, once, before the first write.</summary>
        private static bool Ensure(Site site)
        {
            if (site.Verified) return true;
            if (site.Refused) return false;

            var expected = new List<byte>(site.Opcode);
            expected.AddRange(System.BitConverter.GetBytes(site.Game));
            string name = $"StructureDamage.{site.Unit}.{site.Kind}";
            if (!NativeCode.Verify(site.Rva, expected.ToArray(), out string problem))
            {
                Plugin.Logger.LogWarning($"[{site.Kind}Damage] {site.Unit}: not applied, {problem}.");
                site.Refused = true;
                return false;
            }
            if (!NativeCode.Claim(name, new[] { (site.ValueRva, 4) }))
            {
                site.Refused = true;
                return false;
            }
            site.Verified = true;
            return true;
        }
    }

    internal abstract class StructureDamageProperty : PropertyHandler<eChimps, int>
    {
        internal const int Max = 1000000;
        private readonly StructureDamagePatch.Kind _kind;

        private protected StructureDamageProperty(string name, StructureDamagePatch.Kind kind) : base(name)
        {
            _kind = kind;
        }

        internal override bool CanApplyTo(eChimps unit) => StructureDamagePatch.Find(unit, _kind) != null;

        internal override bool ValidateValue(int value) => value >= 0 && value <= Max;

        protected override bool TryGetOriginalValue(eChimps unit, out int value)
        {
            var site = StructureDamagePatch.Find(unit, _kind);
            value = site?.Game ?? 0;
            return site != null;
        }

        protected override bool TryGetFromAPI(eChimps unit, out int value)
        {
            var site = StructureDamagePatch.Find(unit, _kind);
            value = site == null ? 0 : StructureDamagePatch.Read(site);
            return site != null;
        }

        protected override void SetToAPI(eChimps unit, int value)
        {
            var site = StructureDamagePatch.Find(unit, _kind);
            if (site != null) StructureDamagePatch.Write(site, value);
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
