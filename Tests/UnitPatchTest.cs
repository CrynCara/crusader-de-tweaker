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

            Check("Running_GameIsZero", RunningPatch.Encode(27, RunningPatch.Game, 1) == 0, "untouched unit must be 0");
            Check("Running_Always", RunningPatch.Encode(27, RunningPatch.Always, 3) == 0x103, "swordsman has no run animation");
            Check("Running_Animation", RunningPatch.Encode(26, RunningPatch.Always, 2) == 0x10102, "maceman has one");
            Check("Running_Never", RunningPatch.Encode(26, RunningPatch.Never, 1) == 0x10201, "never");
            Check("Running_StrengthOnly", RunningPatch.Encode(27, RunningPatch.Game, 2) == 2, "strength without mode");

            Check("Siege_Lord", SiegeProjectilePatch.GameValue(SiegeProjectileType.Trebuchet, eChimps.CHIMP_TYPE_LORD) == 50, "lord");
            Check("Siege_Mangonel", SiegeProjectilePatch.GameValue(SiegeProjectileType.Mangonel, eChimps.CHIMP_TYPE_PORTABLE_SHIELD) == 1500 &&
                                    SiegeProjectilePatch.GameValue(SiegeProjectileType.Mangonel, eChimps.CHIMP_TYPE_KNIGHT) == 30000, "mangonel");

            byte[] code = new StubAssembler().Bytes("90").Jump("E9", "end").Bytes("90").Label("end").Rel("E9", 0x1000).Build(0x100);
            Check("Stub_LabelJump", BitConverter.ToInt32(code, 2) == 1, "forward jump");
            Check("Stub_Absolute", BitConverter.ToInt32(code, 8) == 0x1000 - (0x100 + 12), "rel32 to an address");
            RunningPatch.BuildStub(0x2000, 0x2100, 0x3000).Build(0x1000);
            SiegeProjectilePatch.BuildStub(0x2000, 0x2100, 0x100000).Build(0x1000);   // throws on a missing label

            Check("Sync_SiegeMatrix", ConfigSyncCodec.IsKnown(SyncFileId.SiegeProjectileDamage) &&
                                      ConfigSyncCodec.RelativePathFor(SyncFileId.SiegeProjectileDamage).EndsWith("SiegeProjectileDamage.csv"), "host sync");

            int total = _passed + _failed;
            Plugin.Logger.LogInfo($"  Unit Patch: {_passed}/{total} tests passed");
            return (_failed == 0, total);
        }

        private static void Check(string name, bool ok, string detail)
        {
            if (ok) { _passed++; return; }
            _failed++;
            Plugin.Logger.LogError($"  FAIL {name}: {detail}");
        }
    }
}
