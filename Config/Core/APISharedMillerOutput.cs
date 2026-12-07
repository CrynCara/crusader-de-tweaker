// Config/Core/APISharedMillerOutput.cs
//
// PURPOSE: The Miller's GoodYieldMultiplier through APIShared's worker production service (2.11.14, GitLab #30), used
//          when APIShared owns the Miller's output code (its native site group Economy.WorkerProductionOutputs:
//          flour pickup 0x138162 and drop-off 0x138290, the two sites MillerFlourPatch would change). APIShared has
//          owned them since 0.52.0, so with APIShared installed MillerFlourPatch finds the bytes changed and cannot
//          work; this registration gives APIShared the multiplier instead.
//
// API USED (APIShared.Economy, identical in the released 0.73.4 and 0.84.0, checked with Mono.Cecil):
//   WorkerProductionModifiers.TryRegister(ownerGuid, registrationId, out WorkerProductionModifierRegistration, out string
//     diagnostic, int order = 0); registration.SetProfile(WorkerProductionProfile or null);
//   new WorkerProductionProfile(IDictionary<eChimps, WorkerProductionValues> baseAmounts, ValueModifierContribution
//     fixedBonusPercent, GameplayModActivationProfile? activation); new WorkerProductionValues(human, ai);
//   ValueModifierContribution.Factor(decimal, ValueModifierStage = BeforeFixedValue), .None;
//   WorkerProductionModifiers.Status (IsAvailable, CanStart, Issues, TryGetResolvedBaseAmount).
//   APIShared's contract (docs/WORKER_PRODUCTION_BONUS.md): "Miller modifies its actual flour output of one"; base
//   factors apply to that output; no productivity bonus is added to it; fractional credits accumulate per unit. The
//   profile is prepared before a mission starts and stays fixed for that mission.
//
// SOFT DEPENDENCY, NO BUILD REFERENCE: reflection only, every member checked first (like APISharedGameActionAdapter).
//
// WHEN: GoodYield.ChooseMillerPath. The registration is made the first time a Miller multiplier other than 1 is set while
//   MillerFlourPatch cannot patch (APIShared's code is at its sites); without APIShared nothing is registered.
//   The multiplier is a factor on the base contribution for human and AI owners (every owner, like GoodYield) with no
//   fixed-bonus contribution (ValueModifierContribution.None) and no activation profile (every game mode).
//
// TIMING: the factor is only recorded by GoodYield.Set (TemplateBaseline restore + file apply set it twice per re-apply)
//   and pushed once, after the whole re-apply, by Commit (ConfigLoader.ReapplyTemplateConfigs), and only when it
//   changed: APIShared treats a profile change as a new arithmetic revision (in multiplayer it invalidates the peers'
//   agreement), so it must not see 3 -> none -> 3 at every session start. Same for every owner of the game: human and
//   AI, like GoodYield's own scaling.
//
// NEVER BLOCK A MAP: APIShared refuses to start a map while a desired profile cannot be applied (Status.CanStart false,
//   for example when its production backend is unavailable). If APIShared could start before this profile and cannot
//   after it, Commit withdraws the profile again (the Miller then delivers the game's 1 flour) and does not offer the
//   same factor again until the file changes it.
//
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using CrusaderDETweaker.Config.BepInEx.Systems.Handlers;
using SHCDESE.Interop;

namespace CrusaderDETweaker.Config.Core
{
    internal static class APISharedMillerOutput
    {
        internal const string RegistrationId = "MillerGoodYield";
        private const string ModifiersType = "APIShared.Economy.WorkerProductionModifiers";
        private const string ProfileType = "APIShared.Economy.WorkerProductionProfile";
        private const string ValuesType = "APIShared.Economy.WorkerProductionValues";
        private const string ContributionType = "APIShared.Modifiers.ValueModifierContribution";
        private const string StageType = "APIShared.Modifiers.ValueModifierStage";
        private const string ActivationType = "APIShared.GameModes.GameplayModActivationProfile";
        private const string RegistrationType = "APIShared.Economy.WorkerProductionModifierRegistration";

        private sealed class Binding
        {
            internal MethodInfo TryRegister, SetProfile, Factor, StatusGetter;
            internal PropertyInfo None;
            internal ConstructorInfo Profile, Values;
            internal Type ValuesT, ProfileT;
            internal object StageBefore;
        }

        private static readonly object _lock = new object();
        private static Binding _bind;
        private static object _registration;
        private static bool _tried;
        private static readonly object _registerLock = new object();
        private static decimal? _desired, _pushed;   // _pushed null at start = no profile (nothing to remove)
        private static decimal? _refused;            // a factor APIShared could not start a map with (withdrawn)

        /// <summary>True once the registration with APIShared succeeded.</summary>
        internal static bool Registered => _registration != null;

        /// <summary>Why the registration was not made (log / self-test); null when registered.</summary>
        internal static string Reason { get; private set; } = "not tried";

        /// <summary>The factor pushed to APIShared last (null = no profile).</summary>
        internal static decimal? Pushed { get { lock (_lock) return _pushed; } }

        /// <summary>
        /// Registers once (GoodYield, the first time APIShared's code is found at the Miller's sites with a multiplier other
        /// than 1). Without APIShared, or with one lacking a member used here, nothing is registered (Reason says why).
        /// </summary>
        internal static void TryRegisterOnce()
        {
            lock (_registerLock)
            {
                if (_tried) return;
                _tried = true;
                Register();
            }
        }

        private static void Register()
        {
            try
            {
                Assembly asm = APISharedGameActionAdapter.FindAPIShared(out string version);
                if (asm == null) { Reason = "APIShared is not installed"; return; }
                if (!TryBind(asm, out Binding bind, out string missing)) { Reason = $"APIShared {version} lacks {missing}"; return; }
                var args = new object[] { PluginInfo.PLUGIN_GUID, RegistrationId, null, null, 0 };
                bool ok = (bool)bind.TryRegister.Invoke(null, args);
                if (!ok || args[2] == null)
                {
                    Reason = $"APIShared {version} refused the registration: {args[3] as string ?? "no reason given"}";
                    return;
                }
                _bind = bind;
                _registration = args[2];
                Reason = null;
                Plugin.Logger.LogInfo($"[GoodYield] Registered with APIShared {version}'s worker production service (used for the Miller when APIShared owns the Miller's code).");
            }
            catch (Exception ex)
            {
                Exception inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                Reason = $"registration failed: {inner.GetType().Name}: {inner.Message}";
            }
        }

        /// <summary>The factor for a multiplier in thousandths: null for the game's 1 (no profile), else milli / 1000 exactly.</summary>
        internal static decimal? DesiredFactor(int milli) => milli == GoodYield.GameMilli ? (decimal?)null : milli / 1000m;

        /// <summary>Records the Miller's factor (null or 1 = no profile). Pushed by Commit.</summary>
        internal static void SetDesired(decimal? factor)
        {
            if (factor.HasValue && factor.Value == 1m) factor = null;
            lock (_lock) _desired = factor;
        }

        /// <summary>Pushes the recorded factor to APIShared if it differs from the last push (after a whole template re-apply).</summary>
        internal static void Commit(string reason)
        {
            if (_registration == null) return;
            decimal? desired;
            lock (_lock)
            {
                desired = _desired;
                if (desired == _pushed) return;
                if (desired.HasValue && desired == _refused) return;
                _refused = null;
            }
            try
            {
                object profile = desired.HasValue ? BuildProfile(_bind, desired.Value) : null;
                bool couldStart = CanStart(out _);
                _bind.SetProfile.Invoke(_registration, new[] { profile });
                if (profile != null && couldStart && !CanStart(out string issues))
                {
                    _bind.SetProfile.Invoke(_registration, new object[] { null });
                    lock (_lock) { _pushed = null; _refused = desired; }
                    Plugin.Logger.LogWarning($"[GoodYield] CHIMP_TYPE_MILLER: APIShared cannot start a map with GoodYieldMultiplier {desired.Value:0.###} ({reason}): {issues}. " +
                                             "Withdrawn: the Miller delivers the game's 1 flour per trip.");
                    return;
                }
                lock (_lock) _pushed = desired;
                Plugin.Logger.LogInfo(desired.HasValue
                    ? $"[GoodYield] CHIMP_TYPE_MILLER: GoodYieldMultiplier {desired.Value:0.###} handed to APIShared ({reason}): the Miller's flour output of 1 becomes {desired.Value:0.###} (APIShared owns the Miller's code; it applies from the next map start). {DescribeStatus()}"
                    : $"[GoodYield] CHIMP_TYPE_MILLER: no GoodYieldMultiplier for APIShared ({reason}); the Miller delivers the game's 1 flour per trip. {DescribeStatus()}");
            }
            catch (Exception ex)
            {
                Exception inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                Plugin.Logger.LogWarning($"[GoodYield] CHIMP_TYPE_MILLER: APIShared did not take the multiplier ({reason}): {inner.GetType().Name}: {inner.Message}");
            }
        }

        /// <summary>APIShared's Status.CanStart, with its issues when false (true when the status cannot be read).</summary>
        private static bool CanStart(out string issues)
        {
            issues = "";
            object status = _bind.StatusGetter.Invoke(null, null);
            if (status == null) return true;
            Type t = status.GetType();
            if (!(t.GetProperty("CanStart")?.GetValue(status, null) is bool can) || can) return true;
            var parts = new List<string>();
            if (t.GetProperty("Issues")?.GetValue(status, null) is IEnumerable list)
                foreach (object issue in list)
                {
                    Type it = issue?.GetType();
                    parts.Add($"{it?.GetProperty("Code")?.GetValue(issue, null)}: {it?.GetProperty("Diagnostic")?.GetValue(issue, null)?.ToString().TrimEnd('.')}");
                    if (parts.Count == 3) break;
                }
            issues = parts.Count > 0 ? string.Join(" | ", parts) : "no issue named";
            return false;
        }

        /// <summary>APIShared's prepared status in one line (log / self-test).</summary>
        internal static string DescribeStatus()
        {
            if (_bind == null) return "APIShared worker production: not registered (" + Reason + ")";
            try
            {
                object status = _bind.StatusGetter.Invoke(null, null);
                if (status == null) return "APIShared worker production status: none";
                Type t = status.GetType();
                object available = t.GetProperty("IsAvailable")?.GetValue(status, null);
                object canStart = t.GetProperty("CanStart")?.GetValue(status, null);
                var issues = t.GetProperty("Issues")?.GetValue(status, null) as IEnumerable;
                var parts = new List<string>();
                if (issues != null)
                    foreach (object issue in issues)
                    {
                        Type it = issue?.GetType();
                        parts.Add($"{it?.GetProperty("Code")?.GetValue(issue, null)}: {it?.GetProperty("Diagnostic")?.GetValue(issue, null)?.ToString().TrimEnd('.')}");
                        if (parts.Count == 3) break;
                    }
                string miller = TryGetResolvedMiller(false, out decimal human) && TryGetResolvedMiller(true, out decimal ai) ? $"{human:0.###} / {ai:0.###}" : "not resolved";
                return $"APIShared worker production: available {available}, can start {canStart}, Miller output human / AI {miller}" +
                       (parts.Count > 0 ? "; issues: " + string.Join(" | ", parts) : "");
            }
            catch (Exception ex)
            {
                return "APIShared worker production status unreadable: " + ex.Message;
            }
        }

        /// <summary>APIShared's prepared Miller output for input 1 (Status.TryGetResolvedBaseAmount), as a decimal.</summary>
        internal static bool TryGetResolvedMiller(bool aiPlayer, out decimal amount)
        {
            amount = 0m;
            if (_bind == null) return false;
            object status = _bind.StatusGetter.Invoke(null, null);
            MethodInfo m = status?.GetType().GetMethod("TryGetResolvedBaseAmount");
            if (m == null) return false;
            var args = new object[] { eChimps.CHIMP_TYPE_MILLER, aiPlayer, 1, null };
            if (!(bool)m.Invoke(status, args) || args[3] == null) return false;
            object r = args[3];
            Type rt = r.GetType();
            decimal whole = Convert.ToDecimal(rt.GetProperty("Whole").GetValue(r, null));
            decimal num = Convert.ToDecimal(rt.GetProperty("FractionNumerator").GetValue(r, null));
            decimal den = Convert.ToDecimal(rt.GetProperty("FractionDenominator").GetValue(r, null));
            amount = whole + (den == 0m ? 0m : num / den);
            return true;
        }

        /// <summary>Capability check without registering (offline checks against an APIShared DLL).</summary>
        internal static bool CheckCapability(Assembly asm, out string missing) => TryBind(asm, out _, out missing);

        /// <summary>
        /// Offline check: binds and builds the profile this mod would hand over for <paramref name="factor"/>, without
        /// registering (scripts/check_apishared_capability.ps1 runs it against released APIShared DLLs).
        /// </summary>
        internal static bool ProbeProfile(Assembly asm, decimal factor, out string detail)
        {
            if (!TryBind(asm, out Binding bind, out string missing)) { detail = "lacks " + missing; return false; }
            try
            {
                object profile = BuildProfile(bind, factor);
                detail = profile == null ? "no profile" : $"{profile.GetType().FullName} built for CHIMP_TYPE_MILLER x {factor}";
                return profile != null;
            }
            catch (Exception ex)
            {
                Exception inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                detail = $"{inner.GetType().Name}: {inner.Message}";
                return false;
            }
        }

        private static bool TryBind(Assembly asm, out Binding bind, out string missing)
        {
            bind = null;
            var absent = new List<string>();
            Type tMods = asm.GetType(ModifiersType, false), tProfile = asm.GetType(ProfileType, false), tValues = asm.GetType(ValuesType, false),
                 tContrib = asm.GetType(ContributionType, false), tStage = asm.GetType(StageType, false),
                 tActivation = asm.GetType(ActivationType, false), tReg = asm.GetType(RegistrationType, false);
            foreach (var (t, n) in new[] { (tMods, ModifiersType), (tProfile, ProfileType), (tValues, ValuesType), (tContrib, ContributionType),
                                            (tStage, StageType), (tActivation, ActivationType), (tReg, RegistrationType) })
                if (t == null) absent.Add(n);
            if (absent.Count > 0) { missing = string.Join(", ", absent); return false; }

            var b = new Binding { ValuesT = tValues, ProfileT = tProfile };
            b.TryRegister = tMods.GetMethod("TryRegister", BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(string), typeof(string), tReg.MakeByRefType(), typeof(string).MakeByRefType(), typeof(int) }, null);
            if (b.TryRegister == null || b.TryRegister.ReturnType != typeof(bool)) absent.Add("WorkerProductionModifiers.TryRegister(string, string, out registration, out string, int)");
            b.StatusGetter = tMods.GetProperty("Status", BindingFlags.Public | BindingFlags.Static)?.GetGetMethod();
            if (b.StatusGetter == null) absent.Add("WorkerProductionModifiers.Status");
            b.SetProfile = tReg.GetMethod("SetProfile", BindingFlags.Public | BindingFlags.Instance, null, new[] { tProfile }, null);
            if (b.SetProfile == null) absent.Add("WorkerProductionModifierRegistration.SetProfile(profile)");
            Type dict = typeof(IDictionary<,>).MakeGenericType(typeof(eChimps), tValues);
            b.Profile = tProfile.GetConstructor(new[] { dict, tContrib, typeof(Nullable<>).MakeGenericType(tActivation) });
            if (b.Profile == null) absent.Add("WorkerProductionProfile(baseAmounts, fixedBonusPercent, activation)");
            b.Values = tValues.GetConstructor(new[] { tContrib, tContrib });
            if (b.Values == null) absent.Add("WorkerProductionValues(human, ai)");
            b.Factor = tContrib.GetMethod("Factor", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(decimal), tStage }, null);
            if (b.Factor == null) absent.Add("ValueModifierContribution.Factor(decimal, stage)");
            b.None = tContrib.GetProperty("None", BindingFlags.Public | BindingFlags.Static);
            if (b.None == null) absent.Add("ValueModifierContribution.None");
            try { b.StageBefore = Enum.Parse(tStage, "BeforeFixedValue"); }
            catch { absent.Add("ValueModifierStage.BeforeFixedValue"); }
            missing = string.Join(", ", absent);
            if (absent.Count > 0) return false;
            bind = b;
            return true;
        }

        private static object BuildProfile(Binding b, decimal factor)
        {
            object contribution = b.Factor.Invoke(null, new[] { (object)factor, b.StageBefore });
            object values = b.Values.Invoke(new[] { contribution, contribution });   // human, AI: like GoodYield, every owner
            var dict = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(eChimps), b.ValuesT));
            dict.Add(eChimps.CHIMP_TYPE_MILLER, values);
            return b.Profile.Invoke(new[] { dict, b.None.GetValue(null, null), null });
        }
    }
}
