using System.Collections.Generic;
using HarmonyLib;
using Verse;
using RimWorld;
using System.Reflection.Emit;
using System.Reflection;

namespace CombatExtended.HarmonyCE;

[HarmonyPatch(typeof(Verb), nameof(Verb.IsStillUsableBy))]
internal static class Harmony_Verb_IsStillUsableBy
{
    internal static void Postfix(Verb __instance, ref bool __result, Pawn pawn)
    {
        if (__result)
        {
            var tool = __instance.tool as ToolCE;
            if (tool != null)
            {
                __result = tool.restrictedGender == Gender.None || tool.restrictedGender == pawn.gender;
            }
        }
    }
}

[HarmonyPatch(typeof(Verb), nameof(Verb.TryCastNextBurstShot))]
internal static class Harmony_Verb_TryCastNextBurstShot
{
    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        FieldInfo fverbProps = AccessTools.Field(typeof(Verb), nameof(Verb.verbProps));
        MethodInfo ticksBetweenBurstShots = AccessTools.PropertyGetter(typeof(Verb), nameof(Verb.TicksBetweenBurstShots));

        MethodInfo pnonInterruptingSelfCast = AccessTools.PropertyGetter(typeof(Verb), nameof(Verb.NonInterruptingSelfCast));
        MethodInfo pCasterPawn = AccessTools.PropertyGetter(typeof(Verb), nameof(Verb.CasterPawn));
        MethodInfo pSpawned = AccessTools.PropertyGetter(typeof(Pawn), nameof(Pawn.Spawned));

        string patch = HarmonyBase.GetClassName(MethodBase.GetCurrentMethod()?.DeclaringType);

        CodeMatcher matcher = new(instructions);
        matcher
        .Start()
        .MatchEndForward(CodeMatch.Calls(ticksBetweenBurstShots))
        .ThrowIfInvalid($"Combat Extended :: {patch}: Couldn't apply ticksBetweenBurstShots override")
        .SetInstruction(CodeInstruction.Call(typeof(Harmony_Verb_TryCastNextBurstShot), nameof(GetTicksBetweenBurstShots)))
        .MatchEndForward(CodeMatch.Calls(pnonInterruptingSelfCast), CodeMatch.Branches())
        .ThrowIfInvalid($"Combat Extended :: {patch}: Couldn't apply riposte check");

        Label blockEndLabel = (Label)matcher.Instruction.operand;

        // Check if the caster pawn is spawned before attempting to set them into cooldown stance,
        // since the caster may be dead as a result e.g. a successful melee riposte in TryCastShot().
        // Vanilla already performs this check if the attack connected, but not when it missed.
        return matcher.Insert(
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Callvirt, pCasterPawn),
            new CodeInstruction(OpCodes.Callvirt, pSpawned),
            new CodeInstruction(OpCodes.Brfalse_S, blockEndLabel)
        ).InstructionEnumeration();
    }

    private static int GetTicksBetweenBurstShots(Verb verb)
    {
        float ticksBetweenBurstShots = verb.verbProps.ticksBetweenBurstShots;
        if (verb is Verb_LaunchProjectileCE && verb.verbProps is VerbPropertiesCE verbPropsCE && verbPropsCE.useEquipmentStatValues && verb.EquipmentSource != null)
        {
            float modified = verb.EquipmentSource.GetStatValue(CE_StatDefOf.TicksBetweenBurstShots);
            if (modified > 0)
            {
                ticksBetweenBurstShots = modified;
            }
        }
        return (int)ticksBetweenBurstShots;
    }
}
