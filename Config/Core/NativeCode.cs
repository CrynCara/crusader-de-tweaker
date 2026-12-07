// Config/Core/NativeCode.cs
//
// PURPOSE: Shared helpers for the unit-stat patches that write the game's code (StructureDamagePatch, RunningPatch,
//          SiegeProjectilePatch): verified writes, a code cave near CrusaderDE.dll, a tiny stub assembler and the
//          optional APIShared native-site registration.
//
// HOW:
//   - Every site is an RVA plus the exact bytes the game has there. The bytes must match BOTH the DLL on disk (right
//     game version) and the loaded module (no other mod wrote there); otherwise the feature stays off with a warning.
//   - Stubs live in one page allocated within 2 GB of the module, so a 5-byte "jmp rel32" reaches them.
//   - When APIShared is installed, each span is registered in its NativeSiteRegistry first (reflection, no hard
//     dependency). A refusal leaves the feature off.
//
// IMPORTANT FOR AI AGENTS:
// - A game update moves the RVAs: the byte checks then fail and nothing is written. Re-find the sites.
//
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CrusaderDETweaker.Config.Core
{
    internal static class NativeCode
    {
        private const uint PageExecuteReadWrite = 0x40;
        private const uint MemCommitReserve = 0x3000;
        private const int CaveSize = 0x4000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protect, out uint old);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint type, uint protect);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        private static extern bool FlushInstructionCache(IntPtr process, IntPtr address, UIntPtr size);

        private static byte[] _file;
        private static IntPtr _cave;
        private static int _caveUsed;

        internal static byte[] Hex(string text)
        {
            string[] tokens = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var bytes = new byte[tokens.Length];
            for (int i = 0; i < tokens.Length; i++) bytes[i] = Convert.ToByte(tokens[i], 16);
            return bytes;
        }

        internal static long Address(uint rva)
        {
            IntPtr module = GameCode.ModuleBase;
            if (module == IntPtr.Zero) throw new InvalidOperationException(GameCode.ModuleName + " is not loaded");
            return module.ToInt64() + rva;
        }

        /// <summary>True when the DLL on disk and the loaded module both hold <paramref name="expected"/> at the RVA.</summary>
        internal static bool Verify(uint rva, byte[] expected, out string problem)
        {
            problem = null;
            if (_file == null) _file = GameCode.ReadModuleFile();
            int offset = FileOffset(_file, rva);
            for (int i = 0; i < expected.Length; i++)
            {
                if (offset < 0 || _file[offset + i] != expected[i])
                {
                    problem = $"{GameCode.ModuleName} has different code at RVA 0x{rva:X} (another game version?)";
                    return false;
                }
            }
            var live = new byte[expected.Length];
            Marshal.Copy((IntPtr)Address(rva), live, 0, live.Length);
            for (int i = 0; i < expected.Length; i++)
            {
                if (live[i] != expected[i])
                {
                    problem = $"the game code at RVA 0x{rva:X} was changed by another mod";
                    return false;
                }
            }
            return true;
        }

        internal static int ReadInt32(uint rva) => Marshal.ReadInt32((IntPtr)Address(rva));

        internal static void Write(uint rva, byte[] bytes)
        {
            var address = (IntPtr)Address(rva);
            var size = (UIntPtr)bytes.Length;
            if (!VirtualProtect(address, size, PageExecuteReadWrite, out uint old))
                throw new InvalidOperationException($"VirtualProtect failed at RVA 0x{rva:X} (error {Marshal.GetLastWin32Error()})");
            try { Marshal.Copy(bytes, 0, address, bytes.Length); }
            finally
            {
                VirtualProtect(address, size, old, out _);
                FlushInstructionCache(GetCurrentProcess(), address, size);
            }
        }

        /// <summary>Zeroed memory near the module for stubs and their tables.</summary>
        internal static long Allocate(int length)
        {
            if (_cave == IntPtr.Zero) _cave = AllocateNear(GameCode.ModuleBase.ToInt64());
            int aligned = (length + 15) & ~15;
            if (_caveUsed + aligned > CaveSize) throw new InvalidOperationException("The code cave is full");
            long result = _cave.ToInt64() + _caveUsed;
            _caveUsed += aligned;
            return result;
        }

        /// <summary>Replaces the instructions at <paramref name="rva"/> by "jmp stub" padded with NOPs.</summary>
        internal static void Redirect(uint rva, int length, long stub)
        {
            var patch = new byte[length];
            patch[0] = 0xE9;
            BitConverter.GetBytes(checked((int)(stub - (Address(rva) + 5)))).CopyTo(patch, 1);
            for (int i = 5; i < length; i++) patch[i] = 0x90;
            Write(rva, patch);
        }

        private static IntPtr AllocateNear(long module)
        {
            for (long step = 1; step < 0x6000; step++)
            {
                foreach (long target in new[] { module - step * 0x10000, module + 0x9000000 + step * 0x10000 })
                {
                    if (target <= 0x10000) continue;
                    IntPtr p = VirtualAlloc((IntPtr)target, (UIntPtr)CaveSize, MemCommitReserve, PageExecuteReadWrite);
                    if (p != IntPtr.Zero && Math.Abs(p.ToInt64() - module) < 0x70000000) return p;
                }
            }
            throw new InvalidOperationException("No free memory near " + GameCode.ModuleName);
        }

        private static int FileOffset(byte[] file, uint rva)
        {
            int pe = BitConverter.ToInt32(file, 0x3C);
            int sections = BitConverter.ToUInt16(file, pe + 6);
            int optional = BitConverter.ToUInt16(file, pe + 20);
            for (int i = 0; i < sections; i++)
            {
                int s = pe + 24 + optional + i * 40;
                uint virtualSize = BitConverter.ToUInt32(file, s + 8);
                uint virtualAddress = BitConverter.ToUInt32(file, s + 12);
                if (rva >= virtualAddress && rva < virtualAddress + virtualSize)
                    return BitConverter.ToInt32(file, s + 20) + (int)(rva - virtualAddress);
            }
            return -1;
        }

        // ------------------------------------------------------------------ APIShared (optional)

        /// <summary>Registers the spans as exclusively written. True when accepted or when APIShared is absent.</summary>
        internal static bool Claim(string name, IList<(uint rva, int length)> spans)
        {
            Type registry = Type.GetType("APIShared.NativeSites.NativeSiteRegistry, APIShared");
            Type spanType = Type.GetType("APIShared.NativeSites.NativeSiteSpan, APIShared");
            Type modeType = Type.GetType("APIShared.NativeSites.NativeSiteMode, APIShared");
            if (registry == null || spanType == null || modeType == null) return true;
            try
            {
                var register = registry.GetMethod("Register",
                    new[] { typeof(string), typeof(string), typeof(IReadOnlyList<>).MakeGenericType(spanType) });
                if (register == null) return true;
                Array array = Array.CreateInstance(spanType, spans.Count);
                object exclusive = Enum.ToObject(modeType, 0);
                for (int i = 0; i < spans.Count; i++)
                    array.SetValue(Activator.CreateInstance(spanType, (int)spans[i].rva, spans[i].length, exclusive, null), i);
                object result = register.Invoke(null, new object[] { PluginInfo.PLUGIN_GUID, name, array });
                if ((bool)result.GetType().GetProperty("Succeeded").GetValue(result)) return true;
                Plugin.Logger.LogWarning($"[{name}] Not applied: APIShared reports another owner of this game code: " +
                                         result.GetType().GetProperty("Reason")?.GetValue(result));
                return false;
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogWarning($"[{name}] Could not register with APIShared ({ex.GetBaseException().Message}); applying without.");
                return true;
            }
        }
    }

    /// <summary>
    /// Just enough of an x64 assembler for the two stubs: literal bytes, labels, jumps (always rel32), jumps back
    /// into the game and RIP-relative operands pointing at the stub's data.
    /// </summary>
    internal sealed class StubAssembler
    {
        private readonly List<byte> _code = new List<byte>();
        private readonly Dictionary<string, int> _labels = new Dictionary<string, int>();
        private readonly List<(int at, string label)> _labelFixups = new List<(int, string)>();
        private readonly List<(int at, long target)> _addressFixups = new List<(int, long)>();

        internal StubAssembler Bytes(string hex) { _code.AddRange(NativeCode.Hex(hex)); return this; }

        internal StubAssembler Label(string name) { _labels.Add(name, _code.Count); return this; }

        /// <summary>"E9" (jmp) or "0F 8x" (jcc) to a label.</summary>
        internal StubAssembler Jump(string opcode, string label)
        {
            Bytes(opcode);
            _labelFixups.Add((_code.Count, label));
            return Bytes("00 00 00 00");
        }

        /// <summary>An instruction ending in a rel32/disp32 operand that points at an absolute address.</summary>
        internal StubAssembler Rel(string opcode, long target)
        {
            Bytes(opcode);
            _addressFixups.Add((_code.Count, target));
            return Bytes("00 00 00 00");
        }

        /// <summary>The finished code for a stub placed at <paramref name="origin"/>.</summary>
        internal byte[] Build(long origin)
        {
            byte[] code = _code.ToArray();
            foreach (var (at, label) in _labelFixups)
                BitConverter.GetBytes(_labels[label] - (at + 4)).CopyTo(code, at);
            foreach (var (at, target) in _addressFixups)
                BitConverter.GetBytes(checked((int)(target - (origin + at + 4)))).CopyTo(code, at);
            return code;
        }

        internal int Length => _code.Count;
    }
}
