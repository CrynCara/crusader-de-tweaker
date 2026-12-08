// Config/Toml/Units/Properties/RunningPatch.cs
//
// PURPOSE: Units file: Running = "game" | "always" | "never" and RunStrength = 1..4 (-1 = the unit's own), per unit type
//          (contributed in GitHub PR 7, reworked in 2.12.0).
//
// HOW THE GAME DOES IT (CrusaderDE.dll game build 24816905, NativeCode.KnownBuildSha256):
//   - Unit +0x916 is the run value: -1 = holding, 0 = walking, 1..4 = running. The unit's own behaviour code sets it:
//     1 for most units, 2 for the Knight (RVA 0x1496B5), Arab Horseman (0x16E7E1), Camel Lancer (0x1734B1) and Heavy
//     Camel (0x17A8A4) (those four immediates are the Script Extender's *RunSpeedBonus settings). Some update functions
//     store larger numbers there (Tunneler 101 / 110 / 303, Pikeman 10, Engineer 400, Lord 70, ...); what those mean
//     is [unverified], so values above a type's own run value (at least 4) are left alone.
//   - The movement tick (units tick 0x182B00, "inc dword [unit + 0x9AC]" at RVA 0x1841E6) takes a step once more than
//     speed (+0x9A2) + run value + terrain (+0x74C) ticks passed, and then moves run value + 1 sub-steps. Running with
//     value n is therefore n+1 sub-steps per speed+n+1 ticks.
//   - Animation +0x660: 1 = walk, 0x81 = run. Measured on a Knight (self-test run-20261207-224025): 1 while it walks up
//     to an attack, 0x81 while it runs; a plain move order uses 0, which the stub leaves alone (the unit moves at the run
//     value with its usual frames).
//
// WHAT THIS DOES: a stub at the movement tick (6 bytes at 0x1841E6 -> jmp) rewrites the run value of configured unit
//   types right before the game reads it at 0x184203. The register state there was read from the known build: rax = the
//   unit (0x1841B9..0x1841C7), and rcx / rdx / r8 / r9 / flags are written before they are read again (0x1841EC..
//   0x18420B); the stub still saves what it uses. Per type, one table word (separate read-write data page):
//     "always": walking (0) -> RunStrength (or the type's own run value with -1); running 1..own: RunStrength
//               (with -1 the unit's own value stays);
//     "never":  running 1..own -> 0 (walking);
//     "game":   with a RunStrength, only running the unit starts itself is set to it; with -1 nothing.
//   Types with a usable run animation also switch it (walk <-> run); the others only get faster or slower.
//   The hook is installed or removed only by UnitPatches.Commit (launch, engine-thread map events): installed while any
//   type has a non-zero word, removed (the game's 6 bytes back) when none has.
//
// IMPORTANT FOR AI AGENTS:
// - The stub writes +0x916 and +0x660 of every configured unit on every movement tick. Another mod that writes those
//   fields (or reads +0x916 at 0x184203, e.g. a movement cadence patch) sees our value; a unit type configured here wins.
// - The own run value of the four types above is read from their immediate at commit time (so a *RunSpeedBonus setting
//   counts); it is 1 for every other type.
// - It overrides the run-speed bonus properties (KnightRunSpeedBonus etc.) only for units configured here.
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
        internal const int Own = -1;                       // RunStrength -1: the unit's own run value
        internal const uint HookRva = 0x1841E6;
        internal const string HookBytes = "FF 80 AC 09 00 00";        // inc dword [rax + 0x9AC]
        private const uint ResumeRva = 0x1841EC;
        private const string ResumeBytes = "8B 90 AC 09 00 00";       // mov edx, [rax + 0x9AC]
        private const int Types = 89;

        internal const int AlwaysBit = 0x10000, NeverBit = 0x20000, OwnBit = 0x40000, AnimationBit = 0x80000;

        /// <summary>
        /// Unit types with run frames: their behaviour code uses animation 0x81, plus the Ambusher (unused run frames)
        /// and the Assassin (observed running in game). All others only get faster.
        /// </summary>
        private static readonly HashSet<int> RunAnimation = new HashSet<int>
        {
            4, 6, 8, 9, 10, 15, 16, 17, 18, 19, 20, 22, 24, 26, 28, 30, 32, 36, 37, 44, 45, 52, 53, 63, 64, 67, 70, 72,
            73, 78, 81, 82, 84, 85, 86, 87
        };

        /// <summary>The four types whose update writes a run value other than 1, and where (an imm32 after one opcode byte).</summary>
        private static readonly Dictionary<eChimps, (uint rva, byte opcode)> OwnRunSites = new Dictionary<eChimps, (uint, byte)>
        {
            { eChimps.CHIMP_TYPE_KNIGHT, (0x1496B5, 0xB8) },                // mov eax, 2
            { eChimps.CHIMP_TYPE_ARAB_HORSEMAN, (0x16E7E1, 0xBE) },         // mov esi, 2
            { eChimps.CHIMP_TYPE_BEDOUIN_CAMEL_LANCER, (0x1734B1, 0xB8) },  // mov eax, 2
            { eChimps.CHIMP_TYPE_BEDOUIN_HEAVY_CAMEL, (0x17A8A4, 0xBA) },   // mov edx, 2
        };

        private static readonly string[] Modes = new string[Types];
        private static readonly int[] Strengths = InitStrengths();
        private static readonly int[] Committed = new int[Types];
        private static long _table, _stub;
        private static bool _installed, _claimed;
        private static string _refused;

        private static int[] InitStrengths()
        {
            var s = new int[Types];
            for (int i = 0; i < Types; i++) s[i] = Own;
            return s;
        }

        /// <summary>True while the movement tick jumps to the stub.</summary>
        internal static bool Installed => _installed;

        internal static bool Supports(eChimps unit) => (int)unit > 0 && (int)unit < Types;

        internal static string Mode(eChimps unit) => Modes[(int)unit] ?? Game;

        /// <summary>The configured RunStrength, -1 = the unit's own run value.</summary>
        internal static int Strength(eChimps unit) => Strengths[(int)unit];

        /// <summary>The run value the game's code gives this type when it runs by itself (1, or the four immediates above).</summary>
        internal static int GameRunValue(eChimps unit)
        {
            if (!OwnRunSites.TryGetValue(unit, out var site)) return 1;
            try
            {
                if (!NativeCode.IsKnownBuild(out _) || !NativeCode.Holds(site.rva, new[] { site.opcode })) return 2;
                int value = NativeCode.ReadInt32(site.rva + 1);
                return Math.Max(1, Math.Min(255, value));
            }
            catch (Exception)
            {
                return 2;   // module not readable (yet): the game build's value
            }
        }

        /// <summary>Sets what the configs ask for; reaches the game's code at the next UnitPatches.Commit.</summary>
        internal static void Set(eChimps unit, string mode, int strength)
        {
            if (!Supports(unit)) return;
            Modes[(int)unit] = mode;
            Strengths[(int)unit] = strength;
        }

        /// <summary>
        /// The table word for one unit type: 0 = leave the game alone. Bits 0-7 the run value to set, 8-15 the highest
        /// value still treated as running (larger = a special state of that unit, left alone), then the mode bits.
        /// </summary>
        internal static int Encode(int type, string mode, int strength, int ownRun)
        {
            bool own = strength == Own;
            int modeBit = mode == Always ? AlwaysBit : mode == Never ? NeverBit : 0;
            if (modeBit == 0 && own) return 0;
            int value = own ? ownRun : strength;
            int ceiling = Math.Max(4, Math.Max(ownRun, value));
            return modeBit | (own ? OwnBit : 0) | (RunAnimation.Contains(type) ? AnimationBit : 0)
                   | (Math.Min(ceiling, 255) << 8) | Math.Min(value, 255);
        }

        private static int[] DesiredWords()
        {
            var words = new int[Types];
            for (int type = 1; type < Types; type++)
            {
                string mode = Modes[type] ?? Game;
                if (mode == Game && Strengths[type] == Own) continue;
                words[type] = Encode(type, mode, Strengths[type], GameRunValue((eChimps)type));
            }
            return words;
        }

        private static bool AnyConfigured()
        {
            for (int type = 1; type < Types; type++)
                if ((Modes[type] ?? Game) != Game || Strengths[type] != Own) return true;
            return false;
        }

        /// <summary>True when the hook can be installed (or is): known build, the game's bytes at both spans, APIShared.</summary>
        private static bool CanInstall(bool claim, out string problem)
        {
            problem = null;
            if (_installed) return true;
            if (_refused != null) { problem = _refused; return false; }
            byte[] hook = NativeCode.Hex(HookBytes), resume = NativeCode.Hex(ResumeBytes);
            if (!NativeCode.Verify(HookRva, hook, out problem) || !NativeCode.Verify(ResumeRva, resume, out problem)) return false;
            if (!_claimed && claim)
            {
                if (!NativeCode.Claim("Running", new[]
                    {
                        new NativeCode.Span(HookRva, hook, false),
                        new NativeCode.Span(ResumeRva, resume, true)
                    }, out problem))
                {
                    _refused = problem;
                    return false;
                }
                _claimed = true;
            }
            return true;
        }

        /// <summary>UnitPatches.Commit only: table words, then install or remove the hook.</summary>
        internal static void Commit(string reason)
        {
            if (!AnyConfigured() && !_installed) return;   // default config: nothing read, nothing written
            int[] words = DesiredWords();
            bool any = Array.Exists(words, w => w != 0);
            if (any && !_installed)
            {
                if (!CanInstall(true, out string problem))
                {
                    WarnOnce($"[Running] Not applied: {problem}.");
                    return;
                }
                if (_stub == 0)
                {
                    _table = NativeCode.AllocateData(4 * Types);
                    _stub = NativeCode.PlaceStub(BuildStub(_table, NativeCode.Address(ResumeRva)));
                }
                WriteTable(words);
                NativeCode.WriteCode(HookRva, NativeCode.JumpTo(HookRva, 6, _stub));
                _installed = true;
                Plugin.Logger.LogInfo($"[Running] {reason}: movement tick hooked at RVA 0x{HookRva:X} ({Describe(words)}).");
            }
            else if (any)
            {
                if (!SameWords(words)) Plugin.Logger.LogInfo($"[Running] {reason}: {Describe(words)}.");
                WriteTable(words);
            }
            else if (_installed)
            {
                NativeCode.WriteCode(HookRva, NativeCode.Hex(HookBytes));
                _installed = false;
                WriteTable(words);
                Plugin.Logger.LogInfo($"[Running] {reason}: nothing configured any more, the game's movement tick is back at RVA 0x{HookRva:X}.");
            }
        }

        private static void WriteTable(int[] words)
        {
            for (int type = 0; type < Types; type++)
            {
                if (_table != 0) Marshal.WriteInt32((IntPtr)(_table + 4 * type), words[type]);
                Committed[type] = words[type];
            }
        }

        private static bool SameWords(int[] words)
        {
            for (int type = 0; type < Types; type++)
                if (Committed[type] != words[type]) return false;
            return true;
        }

        private static string Describe(int[] words)
        {
            var parts = new List<string>();
            for (int type = 1; type < Types; type++)
                if (words[type] != 0)
                    parts.Add($"{(eChimps)type} {Modes[type] ?? Game} {(Strengths[type] == Own ? $"own {words[type] & 0xFF}" : Strengths[type].ToString())}");
            return string.Join(", ", parts);
        }

        private static readonly HashSet<string> Warned = new HashSet<string>();

        private static void WarnOnce(string text)
        {
            if (Warned.Add(text)) Plugin.Logger.LogWarning(text);
        }

        /// <summary>True when the hook state and table match the configs (or the hook cannot be installed on this PC).</summary>
        internal static bool InSync()
        {
            if (!AnyConfigured()) return !_installed;
            int[] words = DesiredWords();
            bool any = Array.Exists(words, w => w != 0);
            if (any && !_installed) return !CanInstall(false, out _);
            return any == _installed && SameWords(words);
        }

        internal static void CollectRefusals(List<string> refusals)
        {
            if (!AnyConfigured() || _installed) return;
            if (!Array.Exists(DesiredWords(), w => w != 0)) return;
            if (!CanInstall(false, out string problem)) refusals.Add($"Running / RunStrength ({problem})");
        }

        /// <summary>rax = unit. Saves rcx, rdx, r8; ends with the replaced instruction and jumps to <paramref name="resume"/>.</summary>
        internal static StubAssembler BuildStub(long table, long resume)
        {
            const string jz = "0F 84", jnz = "0F 85", js = "0F 88", ja = "0F 87", jmp = "E9";
            return new StubAssembler()
                .Bytes("51 52 41 50")                                    // push rcx; push rdx; push r8
                .Bytes("0F B7 88 E6 06 00 00")                           // movzx ecx, word [rax+0x6E6]   unit type
                .Bytes("83 F9 58").Jump(ja, "end")                       // cmp ecx, 88
                .Rel("48 8D 15", table).Bytes("8B 14 8A")                // lea rdx, [table]; mov edx, [rdx+rcx*4]
                .Bytes("85 D2").Jump(jz, "end")                          // 0 = not configured
                .Bytes("0F BF 88 16 09 00 00")                           // movsx ecx, word [rax+0x916]   run value
                .Bytes("85 C9").Jump(js, "end")                          // -1 = holding
                .Bytes("41 89 D0 41 C1 E8 08 45 0F B6 C0")               // r8d = (edx >> 8) & 0xFF        highest running value
                .Bytes("44 39 C1").Jump(ja, "end")                       // cmp ecx, r8d: above = a special state, left alone
                .Bytes("F7 C2 00 00 02 00").Jump(jnz, "never")
                .Bytes("F7 C2 00 00 01 00").Jump(jnz, "always")
                .Bytes("85 C9").Jump(jz, "end")                          // "game": only running the unit started itself
                .Jump(jmp, "set")
                .Label("always")
                .Bytes("85 C9").Jump(jz, "set")                          // walking -> run
                .Bytes("F7 C2 00 00 04 00").Jump(jnz, "end")             // RunStrength -1: the unit's own run value stays
                .Label("set")
                .Bytes("0F B6 CA")                                       // movzx ecx, dl
                .Bytes("66 89 88 16 09 00 00")                           // mov [rax+0x916], cx
                .Bytes("F7 C2 00 00 08 00").Jump(jz, "end")              // has a run animation?
                .Bytes("83 B8 60 06 00 00 01").Jump(jnz, "end")          // walking animation
                .Bytes("C7 80 60 06 00 00 81 00 00 00").Jump(jmp, "end") // -> running animation
                .Label("never")
                .Bytes("85 C9").Jump(jz, "end")
                .Bytes("66 C7 80 16 09 00 00 00 00")                     // mov word [rax+0x916], 0
                .Bytes("F7 C2 00 00 08 00").Jump(jz, "end")
                .Bytes("81 B8 60 06 00 00 81 00 00 00").Jump(jnz, "end")
                .Bytes("C7 80 60 06 00 00 01 00 00 00")                  // running -> walking animation
                .Label("end")
                .Bytes("41 58 5A 59")                                    // pop r8; pop rdx; pop rcx
                .Bytes(HookBytes)                                        // the replaced instruction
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

        /// <summary>The desired value (TemplateBaseline restores "game").</summary>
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

        /// <summary>The "# Default:" comment: the run value the game's code gives this type.</summary>
        protected override bool TryGetOriginalValue(eChimps unit, out int value)
        {
            value = RunningPatch.GameRunValue(unit);
            return true;
        }

        /// <summary>The desired value, -1 = the unit's own (TemplateBaseline restores -1).</summary>
        protected override bool TryGetFromAPI(eChimps unit, out int value)
        {
            value = RunningPatch.Strength(unit);
            return true;
        }

        protected override void SetToAPI(eChimps unit, int value) =>
            RunningPatch.Set(unit, RunningPatch.Mode(unit), value);
    }
}
