// Config/DamageMatrix/SiegeProjectile/SiegeProjectilePatch.cs
//
// PURPOSE: Damage of Mangonel, Catapult and Trebuchet stones per target unit (CrusaderDETweaker_SiegeProjectileDamage.csv;
//          contributed in GitHub PR 7, reworked in 2.12.0). Ballista bolts stay with the Ballista matrix.
//
// HOW THE GAME DOES IT (CrusaderDE.dll game build 24816905, NativeCode.KnownBuildSha256; projectile damage function
//   RVA 0x192750): for a siege projectile (0x192BB9 -> 0x192DF9) r15w holds the projectile kind (4 = Mangonel,
//   0x14 = Ballista bolt, 2 = Catapult, 3 = Trebuchet; movzx at 0x192B9F), r8 the target's unit type (movsx at
//   0x192BAD) and r10d the instant-kill threshold (0x192DF9 "mov r10d, 20000", the Script Extender's
//   BallistaDamageToBatteringRamAndSiegeTower). Compare chains set the damage in ebx: Mangonel 0x192E26..0x192EC3,
//   Ballista 0x192EC8..0x192F6A, every other kind 0x192F6C..0x192F7B (30000, the Lord excepted). All of them meet at
//   0x192F7E "cmp ebx, r10d; jle 0x192D06": a hit above the threshold is an instant kill (0x192F87 on).
//
// WHAT THIS DOES: one stub at that meeting point (9 bytes at 0x192F7E -> jmp). The game's chain has already run
//   completely (its counters and its value in ebx); for kinds 4, 2 and 3 and a target type 0..88 the stub reads the
//   table cell and, when it is 0 or more, puts it in ebx. A cell of -1 (unset, or the game's own value in the CSV)
//   leaves the game's ebx. Then the replaced compare and jumps run as before. Every other kind (the Ballista bolt
//   included) is never touched, so the Ballista matrix and the Script Extender's ballista constants keep working.
//   Nothing in 0x192F7F..0x192F86 is a jump target (checked on the file), and every jump to 0x192F7E comes from the chains.
//   Installed by UnitPatches.Commit (launch, engine-thread map events) while any cell is set, removed when none is.
//
// IMPORTANT FOR AI AGENTS:
// - A value above the instant-kill threshold (20000 unless the Ballista matrix / SE changed it) kills at once whatever
//   the number; the game's 30000 does exactly that.
// - GameValue is a copy of the chains for the generated CSV and the "equal = unset" rule; the self-test measures it.
//
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using CrusaderDETweaker.Config.Core;
using SHCDESE.Interop;

namespace CrusaderDETweaker.Config.DamageMatrix.SiegeProjectile
{
    internal static class SiegeProjectilePatch
    {
        internal const uint HookRva = 0x192F7E;
        internal const string HookBytes = "41 3B DA 0F 8E 7F FD FF FF";   // cmp ebx, r10d; jle 0x192D06
        private const uint BelowRva = 0x192D06;                          // jle target (not an instant kill)
        private const string BelowBytes = "48 8D 05 F3 D2 E6 FF";        // lea rax, [rip - 0x192D0D]
        private const uint AboveRva = 0x192F87;                          // fall-through (instant kill)
        private const string AboveBytes = "66 42 89 BC 0E F8 08 00 00";  // mov [rsi + r9 + 0x8F8], di
        internal const int Types = 89;
        internal const int Unset = -1;

        private static readonly int[] Desired = InitDesired();
        private static readonly int[] Committed = InitDesired();
        private static long _table, _stub;
        private static bool _installed, _claimed;
        private static string _refused;

        private static int[] InitDesired()
        {
            var t = new int[3 * Types];
            for (int i = 0; i < t.Length; i++) t[i] = Unset;
            return t;
        }

        /// <summary>True while the damage function jumps to the stub.</summary>
        internal static bool Installed => _installed;

        /// <summary>The game's damage of one projectile against a unit type (a copy of the chains; see the header).</summary>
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

        /// <summary>The configured cell, -1 = the game's chain.</summary>
        internal static int Get(SiegeProjectileType projectile, eChimps target) =>
            Supports(target) ? Desired[Index(projectile, target)] : Unset;

        /// <summary>
        /// Sets a cell; reaches the game's code at the next UnitPatches.Commit. -1, and the game's own value, leave the
        /// game's chain in charge of that cell.
        /// </summary>
        internal static void Set(SiegeProjectileType projectile, eChimps target, int damage)
        {
            if (!Supports(target)) return;
            Desired[Index(projectile, target)] = Cell(projectile, target, damage);
        }

        /// <summary>The table cell for a CSV value: -1 (the game's chain) for -1 and for the game's own value.</summary>
        internal static int Cell(SiegeProjectileType projectile, eChimps target, int damage) =>
            damage < 0 || damage == GameValue(projectile, target) ? Unset : damage;

        internal static int Index(SiegeProjectileType projectile, eChimps target) => (int)projectile * Types + (int)target;

        private static bool AnySet() => Array.Exists(Desired, v => v >= 0);

        private static bool CanInstall(bool claim, out string problem)
        {
            problem = null;
            if (_installed) return true;
            if (_refused != null) { problem = _refused; return false; }
            byte[] hook = NativeCode.Hex(HookBytes), below = NativeCode.Hex(BelowBytes), above = NativeCode.Hex(AboveBytes);
            if (!NativeCode.Verify(HookRva, hook, out problem) || !NativeCode.Verify(BelowRva, below, out problem) ||
                !NativeCode.Verify(AboveRva, above, out problem)) return false;
            if (!_claimed && claim)
            {
                if (!NativeCode.Claim("SiegeProjectileDamage", new[]
                    {
                        new NativeCode.Span(HookRva, hook, false),
                        new NativeCode.Span(BelowRva, below, true),
                        new NativeCode.Span(AboveRva, above, true)
                    }, out problem))
                {
                    _refused = problem;
                    return false;
                }
                _claimed = true;
            }
            return true;
        }

        /// <summary>UnitPatches.Commit only: table, then install or remove the hook.</summary>
        internal static void Commit(string reason)
        {
            bool any = AnySet();
            if (!any && !_installed) { Array.Copy(Desired, Committed, Desired.Length); return; }   // default CSV: nothing read or written
            if (any && !_installed)
            {
                if (!CanInstall(true, out string problem))
                {
                    WarnOnce($"[SiegeProjectileDamage] Not applied: {problem}.");
                    return;
                }
                if (_stub == 0)
                {
                    _table = NativeCode.AllocateData(4 * Desired.Length);
                    _stub = NativeCode.PlaceStub(BuildStub(_table, NativeCode.Address(BelowRva), NativeCode.Address(AboveRva)));
                }
                WriteTable();
                NativeCode.WriteCode(HookRva, NativeCode.JumpTo(HookRva, 9, _stub));
                _installed = true;
                Plugin.Logger.LogInfo($"[SiegeProjectileDamage] {reason}: projectile damage hooked at RVA 0x{HookRva:X} ({Describe()}).");
            }
            else if (any)
            {
                bool changed = !SameTable();
                WriteTable();
                if (changed) Plugin.Logger.LogInfo($"[SiegeProjectileDamage] {reason}: {Describe()}.");
            }
            else
            {
                NativeCode.WriteCode(HookRva, NativeCode.Hex(HookBytes));
                _installed = false;
                WriteTable();
                Plugin.Logger.LogInfo($"[SiegeProjectileDamage] {reason}: no cell set any more, the game's code is back at RVA 0x{HookRva:X}.");
            }
        }

        private static void WriteTable()
        {
            for (int i = 0; i < Desired.Length; i++)
            {
                if (_table != 0) Marshal.WriteInt32((IntPtr)(_table + 4 * i), Desired[i]);
                Committed[i] = Desired[i];
            }
        }

        private static bool SameTable()
        {
            for (int i = 0; i < Desired.Length; i++)
                if (Committed[i] != Desired[i]) return false;
            return true;
        }

        private static string Describe()
        {
            int set = 0;
            foreach (int v in Desired) if (v >= 0) set++;
            return $"{set} cells set, the rest the game's";
        }

        private static readonly HashSet<string> Warned = new HashSet<string>();

        private static void WarnOnce(string text)
        {
            if (Warned.Add(text)) Plugin.Logger.LogWarning(text);
        }

        internal static bool InSync()
        {
            bool any = AnySet();
            if (!any) return !_installed;
            if (!_installed) return !CanInstall(false, out _);
            return SameTable();
        }

        internal static void CollectRefusals(List<string> refusals)
        {
            if (_installed || !AnySet()) return;
            if (!CanInstall(false, out string problem)) refusals.Add($"siege projectile damage ({problem})");
        }

        /// <summary>
        /// Rows of <see cref="Types"/> cells one after another in SiegeProjectileType order (Mangonel, Catapult, Trebuchet).
        /// rax and rcx are saved; flags come from the replaced compare at the end.
        /// </summary>
        internal static StubAssembler BuildStub(long table, long below, long above)
        {
            const string je = "0F 84", jne = "0F 85", js = "0F 88", ja = "0F 87";
            string row = BitConverter.ToString(BitConverter.GetBytes(4 * Types)).Replace("-", " ");
            return new StubAssembler()
                .Bytes("41 83 F8 58").Jump(ja, "done")              // cmp r8d, 88   target type
                .Bytes("50 51")                                     // push rax; push rcx
                .Rel("48 8D 05", table)                             // lea rax, [Mangonel row]
                .Bytes("66 41 83 FF 04").Jump(je, "have")           // cmp r15w, 4
                .Bytes("48 05 " + row)                              // add rax, row   (Catapult row)
                .Bytes("66 41 83 FF 02").Jump(je, "have")           // cmp r15w, 2
                .Bytes("48 05 " + row)                              // add rax, row   (Trebuchet row)
                .Bytes("66 41 83 FF 03").Jump(jne, "restore")       // cmp r15w, 3
                .Label("have")
                .Bytes("44 89 C1 8B 0C 88")                         // mov ecx, r8d; mov ecx, [rax + rcx*4]
                .Bytes("85 C9").Jump(js, "restore")                 // -1: the game's value stays
                .Bytes("8B D9")                                     // mov ebx, ecx
                .Label("restore")
                .Bytes("59 58")                                     // pop rcx; pop rax
                .Label("done")
                .Bytes("41 3B DA")                                  // cmp ebx, r10d   (replaced)
                .Rel("0F 8E", below)                                // jle 0x192D06    (replaced)
                .Rel("E9", above);                                  // back at 0x192F87
        }
    }
}
