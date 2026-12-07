// Config/DamageMatrix/SiegeProjectile/SiegeProjectilePatch.cs
//
// PURPOSE: Damage of Mangonel, Catapult and Trebuchet stones per target unit (CrusaderDETweaker_SiegeProjectileDamage.csv).
//          Ballista bolts stay with the Ballista matrix.
//
// HOW THE GAME DOES IT (CrusaderDE.dll, game 2.8.2, projectile damage function RVA 0x192750):
//   At 0x192E26 the projectile kind is in r15w (4 = Mangonel, 0x14 = Ballista bolt, 2 = Catapult, 3 = Trebuchet), the
//   target's unit type in r8d and the damage is returned in ebx. The numbers are compare chains with constants, so
//   most target types share one value and cannot be set on their own.
//
// WHAT THIS DOES: a stub reads ebx from a table per target type for kinds 4, 2 and 3 and continues where the game's own
//   branch would. Every other kind takes the game's code, so the Ballista constants the Script Extender exposes keep
//   working.
//
// IMPORTANT FOR AI AGENTS:
// - The stub is installed with the first value that differs from the game's and then stays; a table holding the game's
//   values behaves like the game.
//
using System;
using System.Runtime.InteropServices;
using CrusaderDETweaker.Config.Core;
using SHCDESE.Interop;

namespace CrusaderDETweaker.Config.DamageMatrix.SiegeProjectile
{
    internal static class SiegeProjectilePatch
    {
        internal const uint HookRva = 0x192E26;
        private const string HookBytes = "66 41 83 FF 04 0F 85 97 00 00 00";   // cmp r15w, 4; jne 0x192EC8
        private const uint GameMangonelRva = 0x192E31;    // the Mangonel chain, right after the replaced bytes
        private const uint MangonelDoneRva = 0x192EBC;    // end of the Mangonel branch (ebx set)
        private const uint OtherKindsRva = 0x192EC8;      // "cmp r15w, 0x14": Ballista and the rest
        private const uint StoneDoneRva = 0x192F63;       // end of the Ballista / stone branch (ebx set)
        private const int Types = 89;

        private static readonly int[] Tables = new int[3 * Types];
        private static bool _initialised, _refused;
        private static long _table, _counter;

        internal static bool Installed => _table != 0;

        /// <summary>How often the stub ran (self-test), 0 until installed.</summary>
        internal static int Calls => _counter == 0 ? 0 : Marshal.ReadInt32((IntPtr)_counter);

        /// <summary>The game's damage of one projectile against a unit type.</summary>
        internal static int GameValue(SiegeProjectileType projectile, eChimps target)
        {
            if (target == eChimps.CHIMP_TYPE_LORD) return 50;
            if (projectile != SiegeProjectileType.Mangonel) return 30000;
            switch (target)
            {
                case eChimps.CHIMP_TYPE_PORTABLE_SHIELD: return 1500;
                case eChimps.CHIMP_TYPE_BALLISTA:
                case eChimps.CHIMP_TYPE_ARAB_BALLISTA: return 1000;
                case eChimps.CHIMP_TYPE_MANGONEL: return 500;
                case eChimps.CHIMP_TYPE_CATAPULT:
                case eChimps.CHIMP_TYPE_TREBUCHET: return 5000;
                case eChimps.CHIMP_TYPE_BATTERING_RAM:
                case eChimps.CHIMP_TYPE_SIEGE_TOWER: return 10000;
                default: return 30000;
            }
        }

        internal static bool Supports(eChimps target) => (int)target > 0 && (int)target < Types;

        internal static int Get(SiegeProjectileType projectile, eChimps target)
        {
            EnsureTables();
            return Tables[Index(projectile, target)];
        }

        internal static void Set(SiegeProjectileType projectile, eChimps target, int damage)
        {
            if (!Supports(target)) return;
            EnsureTables();
            if (damage != GameValue(projectile, target) && !Install()) return;
            Tables[Index(projectile, target)] = damage;
            if (_table != 0) Marshal.WriteInt32((IntPtr)(_table + 4 * Index(projectile, target)), damage);
        }

        private static int Index(SiegeProjectileType projectile, eChimps target) => (int)projectile * Types + (int)target;

        private static void EnsureTables()
        {
            if (_initialised) return;
            foreach (SiegeProjectileType projectile in Enum.GetValues(typeof(SiegeProjectileType)))
                for (int type = 0; type < Types; type++)
                    Tables[(int)projectile * Types + type] = GameValue(projectile, (eChimps)type);
            _initialised = true;
        }

        private static bool Install()
        {
            if (_table != 0) return true;
            if (_refused) return false;
            byte[] original = NativeCode.Hex(HookBytes);
            string problem;
            if (!NativeCode.Verify(HookRva, original, out problem) ||
                !NativeCode.Verify(OtherKindsRva, NativeCode.Hex("66 41 83 FF 14"), out problem) ||
                !NativeCode.Verify(StoneDoneRva, NativeCode.Hex("83 05"), out problem))
            {
                Plugin.Logger.LogWarning($"[SiegeProjectileDamage] Not applied: {problem}.");
                _refused = true;
                return false;
            }
            if (!NativeCode.Claim("SiegeProjectileDamage", new[] { (HookRva, original.Length) }))
            {
                _refused = true;
                return false;
            }

            long table = NativeCode.Allocate(4 * Tables.Length);
            long counter = NativeCode.Allocate(4);
            Marshal.Copy(Tables, 0, (IntPtr)table, Tables.Length);
            StubAssembler stub = BuildStub(table, counter, NativeCode.Address(0));
            long origin = NativeCode.Allocate(stub.Length);
            byte[] code = stub.Build(origin);
            Marshal.Copy(code, 0, (IntPtr)origin, code.Length);
            NativeCode.Redirect(HookRva, original.Length, origin);
            _table = table;
            _counter = counter;
            Plugin.Logger.LogInfo($"[SiegeProjectileDamage] Projectile damage hooked at RVA 0x{HookRva:X}.");
            return true;
        }

        /// <summary>The tables lie one after another in SiegeProjectileType order.</summary>
        internal static StubAssembler BuildStub(long table, long counter, long module)
        {
            const string jnz = "0F 85", ja = "0F 87", jmp = "E9";
            long mangonel = table + 4 * Types * (int)SiegeProjectileType.Mangonel;
            long catapult = table + 4 * Types * (int)SiegeProjectileType.Catapult;
            long trebuchet = table + 4 * Types * (int)SiegeProjectileType.Trebuchet;
            return new StubAssembler()
                .Rel("FF 05", counter)                       // inc dword [counter]
                .Bytes("41 83 F8 58").Jump(ja, "game")       // cmp r8d, 88
                .Bytes("51 50 44 89 C0")                     // push rcx; push rax; mov eax, r8d
                .Bytes("66 41 83 FF 04").Jump(jnz, "trebuchet")
                .Rel("48 8D 0D", mangonel).Bytes("8B 1C 81 58 59")   // ebx = table[type]; pop rax; pop rcx
                .Rel("E9", module + MangonelDoneRva)
                .Label("trebuchet")
                .Bytes("66 41 83 FF 03").Jump(jnz, "catapult")
                .Rel("48 8D 0D", trebuchet).Jump(jmp, "stone")
                .Label("catapult")
                .Bytes("66 41 83 FF 02").Jump(jnz, "restore")
                .Rel("48 8D 0D", catapult)
                .Label("stone")
                .Bytes("8B 1C 81 58 59")
                .Rel("E9", module + StoneDoneRva)
                .Label("restore")
                .Bytes("58 59")
                .Label("game")
                .Bytes("66 41 83 FF 04")                     // the replaced compare
                .Rel("0F 85", module + OtherKindsRva)
                .Rel("E9", module + GameMangonelRva);
        }
    }
}
