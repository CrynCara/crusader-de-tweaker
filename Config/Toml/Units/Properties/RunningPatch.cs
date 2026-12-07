// Config/Toml/Units/Properties/RunningPatch.cs
//
// PURPOSE: Units file: Running = "game" | "always" | "never" and RunStrength = 1..4, per unit type.
//
// HOW THE GAME DOES IT (CrusaderDE.dll, game 2.8.2):
//   - Unit +0x916 is the run flag: -1 = holding, 0 = walking, n >= 1 = running. The unit's own behaviour code sets it.
//   - The movement tick (RVA 0x1841E6, "inc dword [unit + 0x9AC]") takes a step once more than
//     speed (+0x9A2) + run flag + terrain (+0x74C) ticks passed, and then moves run flag + 1 sub-steps. Running with
//     strength n is therefore n+1 sub-steps per speed+n+1 ticks.
//   - Animation +0x660: 1 = walk, 0x81 = run.
//
// WHAT THIS DOES: a stub at the movement tick rewrites the run flag of configured unit types before the game reads
//   it. "always" sets it to RunStrength (not while holding), "never" sets it to 0, "game" with a RunStrength other
//   than 1 only strengthens running the unit starts by itself. Types with a usable run animation also get it.
//
// IMPORTANT FOR AI AGENTS:
// - The stub is installed with the first non-default value and then stays; a table entry of 0 behaves like the game.
// - It overrides the run-speed bonus properties (KnightRunSpeedBonus etc.) for units it is configured for.
//
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using CrusaderDETweaker.Config.Core;
using CrusaderDETweaker.Config.Toml.Core;
using SHCDESE.Interop;

namespace CrusaderDETweaker.Config.Toml.Units.Properties
{
    internal static class RunningPatch
    {
        internal const string Game = "game", Always = "always", Never = "never";
        internal const uint HookRva = 0x1841E6;
        private const string HookBytes = "FF 80 AC 09 00 00";   // inc dword [rax + 0x9AC]
        private const int Types = 89;

        private const int AlwaysBit = 0x100, NeverBit = 0x200, AnimationBit = 0x10000;

        /// <summary>
        /// Unit types with run frames: their behaviour code uses animation 0x81, plus the Ambusher (unused run frames)
        /// and the Assassin (observed running in game). All others only get faster.
        /// </summary>
        private static readonly HashSet<int> RunAnimation = new HashSet<int>
        {
            4, 6, 8, 9, 10, 15, 16, 17, 18, 19, 20, 22, 24, 26, 28, 30, 32, 36, 37, 44, 45, 52, 53, 63, 64, 67, 70, 72,
            73, 78, 81, 82, 84, 85, 86, 87
        };

        private static readonly string[] Modes = new string[Types];
        private static readonly int[] Strengths = new int[Types];
        private static long _table, _counter;
        private static bool _refused;

        internal static bool Installed => _table != 0;

        /// <summary>How often the stub ran (self-test), 0 until installed.</summary>
        internal static int Calls => _counter == 0 ? 0 : Marshal.ReadInt32((IntPtr)_counter);

        internal static bool Supports(eChimps unit) => (int)unit > 0 && (int)unit < Types;

        internal static string Mode(eChimps unit) => Modes[(int)unit] ?? Game;

        internal static int Strength(eChimps unit) => Strengths[(int)unit] == 0 ? 1 : Strengths[(int)unit];

        internal static void Set(eChimps unit, string mode, int strength)
        {
            int type = (int)unit;
            Modes[type] = mode;
            Strengths[type] = strength;
            int word = Encode(type, mode, strength);
            if (word != 0 && !Install()) return;
            if (_table != 0) Marshal.WriteInt32((IntPtr)(_table + 4 * type), word);
        }

        /// <summary>The table word for one unit type: 0 = leave the game alone.</summary>
        internal static int Encode(int type, string mode, int strength)
        {
            int modeBit = mode == Always ? AlwaysBit : mode == Never ? NeverBit : 0;
            if (modeBit == 0 && strength == 1) return 0;
            return modeBit | strength | (RunAnimation.Contains(type) ? AnimationBit : 0);
        }

        private static bool Install()
        {
            if (_table != 0) return true;
            if (_refused) return false;
            byte[] original = NativeCode.Hex(HookBytes);
            if (!NativeCode.Verify(HookRva, original, out string problem))
            {
                Plugin.Logger.LogWarning($"[Running] Not applied: {problem}.");
                _refused = true;
                return false;
            }
            if (!NativeCode.Claim("Running", new[] { (HookRva, original.Length) }))
            {
                _refused = true;
                return false;
            }

            long table = NativeCode.Allocate(4 * Types);
            long counter = NativeCode.Allocate(4);
            StubAssembler stub = BuildStub(table, counter, NativeCode.Address(HookRva) + original.Length);
            long origin = NativeCode.Allocate(stub.Length);
            byte[] code = stub.Build(origin);
            Marshal.Copy(code, 0, (IntPtr)origin, code.Length);
            NativeCode.Redirect(HookRva, original.Length, origin);
            _table = table;
            _counter = counter;
            Plugin.Logger.LogInfo($"[Running] Movement tick hooked at RVA 0x{HookRva:X}.");
            return true;
        }

        /// <summary>rax = unit. Preserves rcx and rdx; ends with the replaced instruction.</summary>
        internal static StubAssembler BuildStub(long table, long counter, long resume)
        {
            const string jz = "0F 84", jnz = "0F 85", js = "0F 88", ja = "0F 87", jmp = "E9";
            return new StubAssembler()
                .Rel("FF 05", counter)                                   // inc dword [counter]
                .Bytes("51 52")                                          // push rcx; push rdx
                .Bytes("0F B7 88 E6 06 00 00")                           // movzx ecx, word [rax+0x6E6]   type
                .Bytes("83 F9 58").Jump(ja, "end")                       // cmp ecx, 88
                .Rel("48 8D 15", table).Bytes("8B 14 8A")                // lea rdx, [table]; mov edx, [rdx+rcx*4]
                .Bytes("85 D2").Jump(jz, "end")
                .Bytes("0F BF 88 16 09 00 00")                           // movsx ecx, word [rax+0x916]
                .Bytes("85 C9").Jump(js, "end")                          // -1 = holding
                .Bytes("F7 C2 00 02 00 00").Jump(jnz, "never")
                .Bytes("F7 C2 00 01 00 00").Jump(jnz, "run")
                .Bytes("85 C9").Jump(jz, "end")                          // "game": only units that run themselves
                .Label("run")
                .Bytes("0F B6 CA")                                       // movzx ecx, dl   strength
                .Bytes("66 89 88 16 09 00 00")                           // mov [rax+0x916], cx
                .Bytes("F7 C2 00 00 01 00").Jump(jz, "end")              // has a run animation?
                .Bytes("83 B8 60 06 00 00 01").Jump(jnz, "end")          // walking
                .Bytes("C7 80 60 06 00 00 81 00 00 00").Jump(jmp, "end") // -> running
                .Label("never")
                .Bytes("66 C7 80 16 09 00 00 00 00")                     // mov word [rax+0x916], 0
                .Bytes("F7 C2 00 00 01 00").Jump(jz, "end")
                .Bytes("81 B8 60 06 00 00 81 00 00 00").Jump(jnz, "end")
                .Bytes("C7 80 60 06 00 00 01 00 00 00")                  // running -> walking
                .Label("end")
                .Bytes("5A 59")                                          // pop rdx; pop rcx
                .Bytes(HookBytes)
                .Rel("E9", resume);
        }
    }

    internal sealed class RunningProperty : PropertyHandler<eChimps, string>
    {
        public RunningProperty() : base("Running") { }

        internal override bool CanApplyTo(eChimps unit) => RunningPatch.Supports(unit);

        internal override bool ValidateValue(string value) =>
            value == RunningPatch.Game || value == RunningPatch.Always || value == RunningPatch.Never;

        internal override bool TryParseValue(object tomlValue, out string result)
        {
            result = (tomlValue as string)?.Trim().ToLowerInvariant();
            return result != null;
        }

        protected override bool TryGetOriginalValue(eChimps unit, out string value)
        {
            value = RunningPatch.Game;
            return true;
        }

        protected override bool TryGetFromAPI(eChimps unit, out string value)
        {
            value = RunningPatch.Mode(unit);
            return true;
        }

        protected override void SetToAPI(eChimps unit, string value) =>
            RunningPatch.Set(unit, value, RunningPatch.Strength(unit));
    }

    internal sealed class RunStrengthProperty : PropertyHandler<eChimps, int>
    {
        public RunStrengthProperty() : base("RunStrength") { }

        internal override bool CanApplyTo(eChimps unit) => RunningPatch.Supports(unit);

        internal override bool ValidateValue(int value) => value >= 1 && value <= 4;

        protected override bool TryGetOriginalValue(eChimps unit, out int value)
        {
            value = 1;
            return true;
        }

        protected override bool TryGetFromAPI(eChimps unit, out int value)
        {
            value = RunningPatch.Strength(unit);
            return true;
        }

        protected override void SetToAPI(eChimps unit, int value) =>
            RunningPatch.Set(unit, RunningPatch.Mode(unit), value);
    }
}
