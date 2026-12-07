// Config/Core/NativeCode.cs
//
// PURPOSE: Shared helpers for the unit-stat patches that write the game's code (StructureDamagePatch, RunningPatch,
//          SiegeProjectilePatch; contributed in GitHub PR 7, reworked in 2.12.0): the exact-build gate, byte checks,
//          code writes, stub and data placement near CrusaderDE.dll, the unit function table owner check and the
//          optional APIShared native-site registration.
//
// HOW:
//   - Exact build: every RVA, expected byte and register assumption of the three patches was read from ONE
//     CrusaderDE.dll (SHA-256 below, game build 24816905). Any other file (a game update) refuses all three before
//     anything is read at a fixed RVA; the log says why. Re-derive the sites for a new build and add its hash.
//   - Each site must still hold the game's bytes in memory (another mod's patch there refuses it).
//   - Stub code is written once into its own page within 2 GB of the module (a 5-byte "jmp rel32" reaches it) and
//     then made execute-read only. Stub tables live in a separate read-write page that is never executable.
//   - APIShared (soft dependency, reflection only, found with APISharedGameActionAdapter.FindAPIShared): a span we
//     write is registered Exclusive, a span we jump back to is registered Observe, each with the SHA-256 of the game's
//     bytes. A refusal leaves the feature off. Registrations are process-lived (APIShared's rule), so a hook that is
//     removed and installed again keeps its first registration.
//
// IMPORTANT FOR AI AGENTS:
// - Never write game code from here outside UnitPatches.Commit (launch, engine-thread map events, or the self-test
//   under EngineInterface.threadLock): a jmp copied over code the simulation thread is executing can tear.
// - Reads (hash, byte checks, the function table) are safe at any time.
//
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CrusaderDETweaker.Config.BepInEx.Systems.Handlers;
using SHCDESE.GameGlobals;
using SHCDESE.Interop;

namespace CrusaderDETweaker.Config.Core
{
    internal static class NativeCode
    {
        /// <summary>SHA-256 of the CrusaderDE.dll every site of the unit patches was verified on (game build 24816905).</summary>
        internal const string KnownBuildSha256 = "FBCB93195FC7EFCA9BDAC5204852EFDD76F9818F59A6711750D77C9CEF2831E2";

        private const uint PageReadWrite = 0x04, PageExecuteRead = 0x20, PageExecuteReadWrite = 0x40;
        private const uint MemCommitReserve = 0x3000;
        private const int PageSize = 0x1000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protect, out uint old);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint type, uint protect);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        private static extern bool FlushInstructionCache(IntPtr process, IntPtr address, UIntPtr size);

        [StructLayout(LayoutKind.Sequential)]
        private struct RuntimeFunction { internal uint Begin, End, Unwind; }

        [DllImport("kernel32.dll")]
        private static extern IntPtr RtlLookupFunctionEntry(ulong controlPc, out ulong imageBase, IntPtr historyTable);

        private static byte[] _file;
        private static bool _buildChecked, _buildKnown;
        private static string _buildProblem;
        private static IntPtr _data;
        private static int _dataUsed;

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

        /// <summary>
        /// True when the loaded CrusaderDE.dll is the build the unit patches were verified on (cached; the file is read
        /// once). False with the reason otherwise; nothing may then be read or written at the patches' fixed RVAs.
        /// </summary>
        internal static bool IsKnownBuild(out string problem)
        {
            if (!_buildChecked)
            {
                _buildChecked = true;
                try
                {
                    _file = GameCode.ReadModuleFile();
                    string sha;
                    using (var hash = SHA256.Create()) sha = ToHex(hash.ComputeHash(_file));
                    _buildKnown = string.Equals(sha, KnownBuildSha256, StringComparison.OrdinalIgnoreCase);
                    if (!_buildKnown)
                    {
                        _buildProblem = $"{GameCode.ModuleName} is not the game build these patches were made for (SHA-256 {sha.Substring(0, 12)}..., expected {KnownBuildSha256.Substring(0, 12)}...; a game update?)";
                        _file = null;
                    }
                }
                catch (Exception ex)
                {
                    _buildKnown = false;
                    _buildProblem = $"{GameCode.ModuleName} could not be read ({ex.Message})";
                    _file = null;
                }
            }
            problem = _buildKnown ? null : _buildProblem;
            return _buildKnown;
        }

        /// <summary>
        /// True when the DLL on disk (the known build) and the loaded module both hold <paramref name="expected"/> at
        /// the RVA. Memory differing from the file = another mod changed that code.
        /// </summary>
        internal static bool Verify(uint rva, byte[] expected, out string problem)
        {
            if (!FileHolds(rva, expected, out problem)) return false;
            if (!Holds(rva, expected))
            {
                problem = $"the game code at RVA 0x{rva:X} was changed by another mod";
                return false;
            }
            return true;
        }

        /// <summary>True when CrusaderDE.dll on disk is the known build and holds <paramref name="expected"/> at the RVA.</summary>
        internal static bool FileHolds(uint rva, byte[] expected, out string problem)
        {
            if (!IsKnownBuild(out problem)) return false;
            int offset = FileOffset(_file, rva);
            for (int i = 0; i < expected.Length; i++)
            {
                if (offset < 0 || _file[offset + i] != expected[i])
                {
                    problem = $"{GameCode.ModuleName} has different code at RVA 0x{rva:X} than expected";
                    return false;
                }
            }
            return true;
        }

        /// <summary>True when the loaded module holds <paramref name="bytes"/> at the RVA.</summary>
        internal static bool Holds(uint rva, byte[] bytes)
        {
            var live = new byte[bytes.Length];
            Marshal.Copy((IntPtr)Address(rva), live, 0, live.Length);
            for (int i = 0; i < bytes.Length; i++)
                if (live[i] != bytes[i]) return false;
            return true;
        }

        internal static int ReadInt32(uint rva) => Marshal.ReadInt32((IntPtr)Address(rva));

        /// <summary>Writes game code (UnitPatches.Commit only: launch, engine-thread map events, the self-test under the engine lock).</summary>
        internal static void WriteCode(uint rva, byte[] bytes)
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

        /// <summary>"jmp target" at <paramref name="rva"/>, padded with NOPs to <paramref name="length"/> bytes.</summary>
        internal static byte[] JumpTo(uint rva, int length, long target)
        {
            var patch = new byte[length];
            patch[0] = 0xE9;
            BitConverter.GetBytes(checked((int)(target - (Address(rva) + 5)))).CopyTo(patch, 1);
            for (int i = 5; i < length; i++) patch[i] = 0x90;
            return patch;
        }

        /// <summary>Zeroed, read-write, never executable memory near the module for stub tables.</summary>
        internal static long AllocateData(int length)
        {
            if (_data == IntPtr.Zero) _data = AllocateNear(PageSize, PageReadWrite);
            int aligned = (length + 15) & ~15;
            if (_dataUsed + aligned > PageSize) throw new InvalidOperationException("The stub data page is full");
            long result = _data.ToInt64() + _dataUsed;
            _dataUsed += aligned;
            return result;
        }

        /// <summary>
        /// Writes a stub into a page of its own near the module and makes that page execute-read only. Returns its address.
        /// The stub is never written again; its tables are separate data (AllocateData).
        /// </summary>
        internal static long PlaceStub(StubAssembler stub)
        {
            if (stub.Length > PageSize) throw new InvalidOperationException("The stub is larger than a page");
            IntPtr page = AllocateNear(PageSize, PageReadWrite);
            byte[] code = stub.Build(page.ToInt64());
            Marshal.Copy(code, 0, page, code.Length);
            if (!VirtualProtect(page, (UIntPtr)PageSize, PageExecuteRead, out _))
                throw new InvalidOperationException($"VirtualProtect (execute-read) failed for a stub page (error {Marshal.GetLastWin32Error()})");
            FlushInstructionCache(GetCurrentProcess(), page, (UIntPtr)PageSize);
            return page.ToInt64();
        }

        private static IntPtr AllocateNear(int size, uint protect)
        {
            long module = GameCode.ModuleBase.ToInt64();
            for (long step = 1; step < 0x6000; step++)
            {
                foreach (long target in new[] { module - step * 0x10000, module + 0x9000000 + step * 0x10000 })
                {
                    if (target <= 0x10000) continue;
                    IntPtr p = VirtualAlloc((IntPtr)target, (UIntPtr)size, MemCommitReserve, protect);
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

        // ------------------------------------------------------------------ unit function table

        /// <summary>
        /// True when the unit function table entry of <paramref name="unit"/> is the game's own function and the span lies
        /// inside it. The Script Extender's RegisterAIStateTracker replaces an entry with a copy of the function, and a
        /// mod can hook it: a constant written in the game's function then does nothing (EngineerSpeedPatch's check).
        /// </summary>
        internal static unsafe bool InUnitFunction(eChimps unit, uint rva, int length, out string problem)
        {
            problem = null;
            ulong* table = (ulong*)GameGlobalsManager.Instance.GameUnitFunctionsVTable.Pointer;
            if (table == null) { problem = "the Script Extender has no unit function table"; return false; }
            ulong module = (ulong)GameCode.ModuleBase.ToInt64();
            ulong fn = table[(int)unit];
            IntPtr entry = RtlLookupFunctionEntry(fn, out ulong fnModule, IntPtr.Zero);
            if (entry == IntPtr.Zero || fnModule != module)
            {
                problem = $"the {unit} update 0x{fn:X} is not the game's (replaced by the Script Extender or another mod)";
                return false;
            }
            var rf = (RuntimeFunction)Marshal.PtrToStructure(entry, typeof(RuntimeFunction));
            if (fn - module != rf.Begin)
            {
                problem = $"the {unit} update 0x{fn - module:X} does not start a game function (hooked?)";
                return false;
            }
            if (rva < rf.Begin || rva + (uint)length > rf.End)
            {
                problem = $"RVA 0x{rva:X} is not in the {unit} update 0x{rf.Begin:X}-0x{rf.End:X}";
                return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ APIShared (optional)

        internal struct Span
        {
            internal uint Rva;
            internal byte[] Original;   // the game's bytes (their SHA-256 goes to APIShared)
            internal bool Observe;      // false = we write it (Exclusive), true = we jump back to it (Observe)

            internal Span(uint rva, byte[] original, bool observe) { Rva = rva; Original = original; Observe = observe; }
        }

        /// <summary>
        /// Registers the spans with APIShared's NativeSiteRegistry under one name. True when accepted (or registered
        /// before), or when APIShared or its registry is absent. False with the reason when APIShared refuses.
        /// </summary>
        internal static bool Claim(string name, IList<Span> spans, out string problem)
        {
            problem = null;
            Assembly asm;
            string version;
            try { asm = APISharedGameActionAdapter.FindAPIShared(out version); }
            catch (Exception ex) { Plugin.Logger.LogWarning($"[{name}] APIShared lookup failed ({ex.Message}); applying without registering."); return true; }
            if (asm == null) return true;

            Type registry = asm.GetType("APIShared.NativeSites.NativeSiteRegistry", false);
            Type spanType = asm.GetType("APIShared.NativeSites.NativeSiteSpan", false);
            Type modeType = asm.GetType("APIShared.NativeSites.NativeSiteMode", false);
            if (registry == null || spanType == null || modeType == null) return true;   // an APIShared without the registry
            try
            {
                MethodInfo register = registry.GetMethod("Register",
                    new[] { typeof(string), typeof(string), typeof(IReadOnlyList<>).MakeGenericType(spanType) });
                if (register == null) return true;
                Array array = Array.CreateInstance(spanType, spans.Count);
                for (int i = 0; i < spans.Count; i++)
                {
                    object mode = Enum.Parse(modeType, spans[i].Observe ? "Observe" : "Exclusive");
                    string sha;
                    using (var hash = SHA256.Create()) sha = ToHex(hash.ComputeHash(spans[i].Original));
                    array.SetValue(Activator.CreateInstance(spanType, (int)spans[i].Rva, spans[i].Original.Length, mode, sha), i);
                }
                object result = register.Invoke(null, new object[] { PluginInfo.PLUGIN_GUID, name, array });
                bool ok = (bool)result.GetType().GetProperty("Succeeded").GetValue(result);
                string status = result.GetType().GetProperty("Status")?.GetValue(result)?.ToString();
                if (ok || status == "AlreadyRegistered") return true;
                problem = $"APIShared {version} refused the native site ({status}): {result.GetType().GetProperty("Reason")?.GetValue(result)}";
                return false;
            }
            catch (Exception ex)
            {
                Exception inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                Plugin.Logger.LogWarning($"[{name}] Could not register with APIShared {version} ({inner.Message}); applying without.");
                return true;
            }
        }

        private static string ToHex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", string.Empty);
    }

    /// <summary>
    /// Just enough of an x64 assembler for the two stubs: literal bytes, labels, jumps (rel32) to labels, and rel32 /
    /// RIP-relative operands pointing at absolute addresses (the game's code, the stub's data page).
    /// </summary>
    internal sealed class StubAssembler
    {
        private readonly List<byte> _code = new List<byte>();
        private readonly Dictionary<string, int> _labels = new Dictionary<string, int>();
        private readonly List<(int at, string label)> _labelFixups = new List<(int, string)>();
        private readonly List<(int at, int end, long target)> _addressFixups = new List<(int, int, long)>();

        internal StubAssembler Bytes(string hex) { _code.AddRange(NativeCode.Hex(hex)); return this; }

        internal StubAssembler Label(string name) { _labels.Add(name, _code.Count); return this; }

        /// <summary>"E9" (jmp) or "0F 8x" (jcc) to a label.</summary>
        internal StubAssembler Jump(string opcode, string label)
        {
            Bytes(opcode);
            _labelFixups.Add((_code.Count, label));
            return Bytes("00 00 00 00");
        }

        /// <summary>
        /// An instruction whose rel32 / disp32 operand points at an absolute address: <paramref name="opcode"/>, the
        /// operand, then <paramref name="tail"/> (e.g. an imm8 after a RIP-relative operand; RIP is the instruction end).
        /// </summary>
        internal StubAssembler Rel(string opcode, long target, string tail = null)
        {
            Bytes(opcode);
            int at = _code.Count;
            Bytes("00 00 00 00");
            if (tail != null) Bytes(tail);
            _addressFixups.Add((at, _code.Count, target));
            return this;
        }

        /// <summary>The finished code for a stub placed at <paramref name="origin"/>.</summary>
        internal byte[] Build(long origin)
        {
            byte[] code = _code.ToArray();
            foreach (var (at, label) in _labelFixups)
                BitConverter.GetBytes(_labels[label] - (at + 4)).CopyTo(code, at);
            foreach (var (at, end, target) in _addressFixups)
                BitConverter.GetBytes(checked((int)(target - (origin + end)))).CopyTo(code, at);
            return code;
        }

        internal int Length => _code.Count;
    }
}
