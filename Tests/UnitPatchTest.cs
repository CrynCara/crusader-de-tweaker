// Tests/UnitPatchTest.cs
//
// PURPOSE: Unit tests for the pure logic of the unit-stat patches: structure damage sites, the running table word,
//          the siege projectile game values, the stub assembler and the new synced matrix.
//
// NOTE: pure logic - no game memory is read or written. Runs on every launch via CoreTestRunner.
//
using System;
using System.Linq;
using CrusaderDETweaker.Config.Core;
using CrusaderDETweaker.Config.DamageMatrix.SiegeProjectile;
using CrusaderDETweaker.Config.Sync;
using CrusaderDETweaker.Config.Toml.Units.Properties;
using SHCDESE.Interop;

namespace CrusaderDETweaker.Tests
{
    internal static class UnitPatchTest
    {
        private static int _passed, _failed;

        public static (bool passed, int testCount) RunTests()
        {
            Plugin.Logger.LogInfo("--- Unit Patch Test Suite ---");
            _passed = 0;
            _failed = 0;

            var sites = StructureDamagePatch.Sites;
            Check("Sites_Unique", sites.Select(s => (s.Unit, s.Kind)).Distinct().Count() == sites.Length, "duplicate unit/kind");
            Check("Sites_NoOverlap", sites.Select(s => s.ValueRva).Distinct().Count() == sites.Length, "two sites share a constant");
            Check("Sites_Find", StructureDamagePatch.Find(eChimps.CHIMP_TYPE_ARCHER, StructureDamagePatch.Kind.Fortification) == null &&
                                StructureDamagePatch.Find(eChimps.CHIMP_TYPE_MACEMAN, StructureDamagePatch.Kind.Wall) != null, "lookup");

            Check("Sites_Range", sites.All(s => s.Game >= StructureDamageProperty.Min && s.Game <= StructureDamageProperty.Max), "game value outside 1..30000");

            // Table word: mode bits | own | animation | highest running value << 8 | run value.
            const int own = RunningPatch.Own;
            Check("Running_GameOwnIsZero", RunningPatch.Encode(27, RunningPatch.Game, own, 1) == 0, "game + own must leave the unit alone");
            Check("Running_Always", RunningPatch.Encode(27, RunningPatch.Always, 3, 1) == 0x10403, "swordsman has no run animation");
            Check("Running_Animation", RunningPatch.Encode(26, RunningPatch.Always, 2, 1) == 0x90402, "maceman has one");
            Check("Running_NeverOwn", RunningPatch.Encode(26, RunningPatch.Never, own, 1) == 0xE0401, "never");
            Check("Running_StrengthOnly", RunningPatch.Encode(27, RunningPatch.Game, 2, 1) == 0x402, "strength without mode");
            Check("Running_KnightOwn", RunningPatch.Encode(28, RunningPatch.Always, own, 2) == 0xD0402, "the knight's own 2 is kept");
            Check("Running_Ceiling", (RunningPatch.Encode(28, RunningPatch.Game, 4, 7) >> 8 & 0xFF) == 7, "an own value above 4 still counts as running");

            Check("Siege_Lord", SiegeProjectilePatch.GameValue(SiegeProjectileType.Trebuchet, eChimps.CHIMP_TYPE_LORD) == 50, "lord");
            Check("Siege_Mangonel", SiegeProjectilePatch.GameValue(SiegeProjectileType.Mangonel, eChimps.CHIMP_TYPE_PORTABLE_SHIELD) == 1500 &&
                                    SiegeProjectilePatch.GameValue(SiegeProjectileType.Mangonel, eChimps.CHIMP_TYPE_KNIGHT) == 30000, "mangonel");
            bool defaultsUnset = true;
            foreach (SiegeProjectileType p in Enum.GetValues(typeof(SiegeProjectileType)))
                for (int t = 1; t < SiegeProjectilePatch.Types; t++)
                    defaultsUnset &= SiegeProjectilePatch.Cell(p, (eChimps)t, SiegeProjectilePatch.GameValue(p, (eChimps)t)) == SiegeProjectilePatch.Unset;
            Check("Siege_DefaultCsvUnset", defaultsUnset, "a generated (game-value) CSV must install nothing");
            Check("Siege_Cell", SiegeProjectilePatch.Cell(SiegeProjectileType.Mangonel, eChimps.CHIMP_TYPE_KNIGHT, 100) == 100 &&
                                SiegeProjectilePatch.Cell(SiegeProjectileType.Mangonel, eChimps.CHIMP_TYPE_KNIGHT, -1) == SiegeProjectilePatch.Unset &&
                                SiegeProjectilePatch.Cell(SiegeProjectileType.Catapult, eChimps.CHIMP_TYPE_KNIGHT, 0) == 0, "cell values");

            byte[] code = new StubAssembler().Bytes("90").Jump("E9", "end").Bytes("90").Label("end").Rel("E9", 0x1000).Build(0x100);
            Check("Stub_LabelJump", BitConverter.ToInt32(code, 2) == 1, "forward jump");
            Check("Stub_Absolute", BitConverter.ToInt32(code, 8) == 0x1000 - (0x100 + 12), "rel32 to an address");
            byte[] tail = new StubAssembler().Rel("83 3D", 0x2000, "01").Build(0x1000);
            Check("Stub_RipTail", BitConverter.ToInt32(tail, 2) == 0x2000 - (0x1000 + 7), "RIP-relative operand followed by an imm8");

            // The stubs end with the replaced instructions and jump back (decoded offsets, see the BuildStub comments).
            byte[] run = RunningPatch.BuildStub(0x200000, 0x300000).Build(0x100000);
            Check("Running_StubTail", EndsWith(run, NativeCode.Hex(RunningPatch.HookBytes + " E9"), 4) &&
                                      BitConverter.ToInt32(run, run.Length - 4) == 0x300000 - (0x100000 + run.Length), "replaced inc + jmp back");
            byte[] siege = SiegeProjectilePatch.BuildStub(0x200000, 0x300000, 0x400000).Build(0x100000);
            Check("Siege_StubTail", EndsWith(siege, NativeCode.Hex("41 3B DA 0F 8E"), 9) &&
                                    BitConverter.ToInt32(siege, siege.Length - 9) == 0x300000 - (0x100000 + siege.Length - 5) &&
                                    BitConverter.ToInt32(siege, siege.Length - 4) == 0x400000 - (0x100000 + siege.Length), "replaced cmp + jle, jmp back");

            Check("Sync_SiegeMatrix", ConfigSyncCodec.IsKnown(SyncFileId.SiegeProjectileDamage) &&
                                      ConfigSyncCodec.RelativePathFor(SyncFileId.SiegeProjectileDamage).EndsWith("SiegeProjectileDamage.csv"), "host sync");

            int total = _passed + _failed;
            Plugin.Logger.LogInfo($"  Unit Patch: {_passed}/{total} tests passed");
            return (_failed == 0, total);
        }

        /// <summary>True when <paramref name="code"/> holds <paramref name="expected"/> ending <paramref name="skip"/> bytes before its end.</summary>
        private static bool EndsWith(byte[] code, byte[] expected, int skip)
        {
            int start = code.Length - skip - expected.Length;
            if (start < 0) return false;
            for (int i = 0; i < expected.Length; i++)
                if (code[start + i] != expected[i]) return false;
            return true;
        }

        private static void Check(string name, bool ok, string detail)
        {
            if (ok) { _passed++; return; }
            _failed++;
            Plugin.Logger.LogError($"  FAIL {name}: {detail}");
        }
    }
}
