using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Verse;

namespace CombatExtended.HarmonyCE;

/// <summary>
/// Retargets Korean base-game DefInjected entries whose attacks CE replaced.
/// The original injection still validates and records the translation against its new field.
/// </summary>
[HarmonyPatch(typeof(DefInjectionPackage), "SetDefFieldAtPath")]
internal static class Harmony_DefInjectionPackage
{
    private static readonly MethodInfo GetField = AccessTools.Method(typeof(Type), nameof(Type.GetField),
        new[] { typeof(string), typeof(BindingFlags) });
    private static readonly MethodInfo GetInjectionField =
        AccessTools.Method(typeof(Harmony_DefInjectionPackage), nameof(FindInjectionField));

    private static void Prefix(Type defType, ref string path)
    {
        if (defType != typeof(ThingDef) || LanguageDatabase.activeLanguage?.LegacyFolderName != "Korean")
        {
            return;
        }

        // Leave an explicit game or mod alias in control of its translation.
        if (TKeySystem.TryGetNormalizedPath(path, out _))
        {
            return;
        }

        var parts = path.Split('.');
        if (parts.Length != 4 || DefDatabase<ThingDef>.GetNamedSilentFail(parts[0]) is not ThingDef def)
        {
            return;
        }

        int index = -1;
        if (parts[1] == "verbs" && parts[3] == "label")
        {
            index = FindVerb(def, parts[2]);
        }
        else if (parts[1] == "tools" && parts[3] is "label" or "labelNoLocation")
        {
            index = FindTool(def, parts[2]);
        }

        if (index >= 0)
        {
            path = $"{parts[0]}.{parts[1]}.{index}.{parts[3]}";
        }
    }

    private static int FindVerb(ThingDef def, string handle)
    {
        Type replacement = (def.defName, handle) switch
        {
            ("Artillery_AutoMortar" or "Artillery_Mortar" or "Gun_RocketswarmLauncher", "Verb_Shoot") => typeof(Verb_ShootMortarCE),
            ("Pila", "Verb_Shoot") or
            ("Gun_DoomsdayRocket" or "Gun_TripleRocket", "Verb_ShootOneUse") or
            ("Weapon_GrenadeEMP", "throw_EMP_grenade") or
            ("Weapon_GrenadeFrag", "throw_frag_grenade") or
            ("Weapon_GrenadeMolotov", "throw_molotov") or
            ("Weapon_GrenadeTox", "throw_tox_grenade") => typeof(Verb_ShootCEOneUse),
            ("Apparel_ArmorCataphractPhoenix", "launch_incendiary") or
            ("Apparel_ArmorMarineGrenadier", "launch_frag_grenade") => typeof(Verb_LaunchProjectileStaticCE),
            ("Gun_MiniFlameblaster", "Verb_SpewFire") or
            ("Gun_Incinerator", "Verb_ArcSprayIncinerator") => typeof(Verb_ShootCE),
            (_, "Verb_Shoot") => typeof(Verb_ShootCE),
            _ => null
        };

        var verbs = def.Verbs;
        if (replacement == null || verbs.NullOrEmpty() ||
            verbs.Any(verb => verb.verbClass?.Name == handle || verb.label?.Replace(' ', '_') == handle))
        {
            return -1;
        }

        // Match the actual CE replacement rather than guessing from its position.
        return FindUniqueIndex(verbs, verb => verb.verbClass == replacement);
    }

    private static int FindTool(ThingDef def, string handle)
    {
        if (def.tools.NullOrEmpty())
        {
            return -1;
        }

        // These labels refer to the same part on CE's replacement tool.
        var (label, bodyPart) = (def.defName, handle) switch
        {
            ("WoodLog", "log") => (null, null),
            ("MeleeWeapon_Ikwa", "handle") => ("shaft", "Shaft"),
            ("MeleeWeapon_Spear", "point") => ("head", "Head"),
            ("Cassowary" or "Emu" or "Ostrich" or "Chicken" or "Duck" or "Goose" or "Turkey" or
             "Flamingo" or "Heron" or "Swan", "beak") => (null, "Beak"),
            ("Tortoise" or "SeaTurtle", "beak") => (null, "TurtleBeakAttackTool"),
            ("YorkshireTerrier", "cute_little_teeth") or ("Deer", "teeth") => (null, "Teeth"),
            ("Monkey", "left_fist") => (null, "LeftHand"),
            ("Monkey", "right_fist") => (null, "RightHand"),
            ("Iguana" or "MonitorLizard", "left_claw") => (null, "FrontLeftClaws"),
            ("Iguana" or "MonitorLizard", "right_claw") => (null, "FrontRightClaws"),
            ("Cobra", "venomfangs") => ("fangs", null),
            ("Walrus", "tusk") => ("tusks", null),
            ("Gun_BeamRepeater" or "Gun_BeamRepeater_Unique", "barrels") => ("barrel", null),
            ("Bow_Great" or "Bow_Recurve" or "Bow_Short" or "Bow_Great_Unique" or "NerveSpiker", "limb") => (null, null),
            _ => (null, null)
        };

        bool unnamedTool = def.tools.Count == 1 && (def.defName, handle) is
            ("WoodLog", "log") or
            ("Bow_Great" or "Bow_Recurve" or "Bow_Short" or "Bow_Great_Unique" or "NerveSpiker", "limb");
        if (label == null && bodyPart == null && !unnamedTool)
        {
            return -1;
        }

        // For paired labels, the first injection changes the label before RimWorld
        // reaches labelNoLocation. The linked body part identifies the tool for both.
        return FindUniqueIndex(def.tools, tool => tool is ToolCE &&
            (bodyPart != null ? tool.linkedBodyPartsGroup?.defName == bodyPart : tool.label == label));
    }

    private static int FindUniqueIndex<T>(IReadOnlyList<T> entries, Predicate<T> match)
    {
        int found = -1;
        for (int i = 0; i < entries.Count; i++)
        {
            if (!match(entries[i]))
            {
                continue;
            }
            if (found >= 0)
            {
                return -1;
            }
            found = i;
        }
        return found;
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(GetField))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = GetInjectionField;
            }
            yield return instruction;
        }
    }

    private static FieldInfo FindInjectionField(Type type, string name, BindingFlags flags)
    {
        // CE's grenades and pila are AmmoDefs. The private verbs list is declared
        // by ThingDef, so Type.GetField on AmmoDef cannot resolve it directly.
        return type.GetField(name, flags) ??
            (name == "verbs" && typeof(AmmoDef).IsAssignableFrom(type) &&
                LanguageDatabase.activeLanguage?.LegacyFolderName == "Korean"
                ? typeof(ThingDef).GetField(name, flags)
                : null);
    }
}
