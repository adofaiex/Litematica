using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

// ReSharper disable UnusedMember.Global
// ReSharper disable UnusedType.Global
// ReSharper disable InconsistentNaming

namespace Litematica
{
    /// <summary>
    /// All Harmony patches live here as nested classes. PatchManager discovers every
    /// nested type carrying [HarmonyPatch] automatically; each patch is applied/removed
    /// individually and gated by <see cref="Main.Settings.Enabled"/>.
    ///
    /// Template:
    /// <code>
    /// [HarmonyPatch(typeof(SomeGameClass), nameof(SomeGameClass.SomeMethod))]
    /// public static class SomeGameClass_SomeMethod
    /// {
    ///     // Simplest form:
    ///     public static void Postfix(SomeGameClass __instance) { ... }
    ///
    ///     // IL injection form (see helpers below):
    ///     public static IEnumerable&lt;CodeInstruction&gt; Transpiler(IEnumerable&lt;CodeInstruction&gt; instructions)
    ///     {
    ///         var codes = new List&lt;CodeInstruction&gt;(instructions);
    ///         InjectAtStart(codes, new CodeInstruction(OpCodes.Ldarg_0),
    ///             OpCodes.Call, typeof(ThisPatch).GetMethod(nameof(OnStart),
    ///                 BindingFlags.Static | BindingFlags.NonPublic)!);
    ///         return codes;
    ///     }
    ///
    ///     private static void OnStart(SomeGameClass __instance)
    ///     {
    ///         if (!Main.Settings.Enabled) return;
    ///         try { /* mod logic */ }
    ///         catch (Exception ex) { Main.Handler?.Error($"[Litematica][Patch] failed: {ex}"); }
    ///     }
    /// }
    /// </code>
    /// </summary>
    public static class Patches
    {
        // ---------- transpiler helpers ----------

        /// <summary>Inserts [prefixInsts..., call] at the very start of the method, moving any
        /// branch labels off the original first instruction.</summary>
        private static void InjectAtStart(List<CodeInstruction> codes, CodeInstruction prefixInst,
            OpCode callOp, MethodInfo target)
        {
            InjectAtStart(codes, new[] { prefixInst }, callOp, target);
        }

        private static void InjectAtStart(List<CodeInstruction> codes,
            CodeInstruction prefixInst1, CodeInstruction prefixInst2, OpCode callOp, MethodInfo target)
        {
            InjectAtStart(codes, new[] { prefixInst1, prefixInst2 }, callOp, target);
        }

        private static void InjectAtStart(List<CodeInstruction> codes, CodeInstruction[] prefixInsts,
            OpCode callOp, MethodInfo target)
        {
            var injected = new List<CodeInstruction>(prefixInsts)
            {
                new(callOp, target)
            };
            if (codes.Count > 0)
                codes[0].MoveLabelsTo(injected[0]);
            codes.InsertRange(0, injected);
        }

        /// <summary>Inserts [prefixInsts..., call] right before every 'ret' so the call runs on
        /// all exit paths. Branch labels targeting a ret are moved to the inserted call.</summary>
        private static void InjectBeforeEveryRet(List<CodeInstruction> codes, CodeInstruction prefixInst,
            OpCode callOp, MethodInfo target)
        {
            InjectBeforeEveryRet(codes, new[] { prefixInst }, callOp, target);
        }

        private static void InjectBeforeEveryRet(List<CodeInstruction> codes,
            OpCode callOp, MethodInfo target)
        {
            InjectBeforeEveryRet(codes, Array.Empty<CodeInstruction>(), callOp, target);
        }

        private static void InjectBeforeEveryRet(List<CodeInstruction> codes,
            CodeInstruction prefixInst1, CodeInstruction prefixInst2, OpCode callOp, MethodInfo target)
        {
            InjectBeforeEveryRet(codes, new[] { prefixInst1, prefixInst2 }, callOp, target);
        }

        private static void InjectBeforeEveryRet(List<CodeInstruction> codes, CodeInstruction[] prefixInsts,
            OpCode callOp, MethodInfo target)
        {
            for (var i = 0; i < codes.Count; i++)
            {
                if (codes[i].opcode != OpCodes.Ret) continue;

                var injected = new List<CodeInstruction>(prefixInsts)
                {
                    new(callOp, target)
                };
                codes[i].MoveLabelsTo(injected[0]);
                codes[i].MoveBlocksTo(injected[0]);
                codes.InsertRange(i, injected);
                i += injected.Count;
            }
        }
    }
}
