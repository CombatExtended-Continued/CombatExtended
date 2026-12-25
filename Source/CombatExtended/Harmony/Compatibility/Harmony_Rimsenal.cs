using System.Reflection;
using HarmonyLib;
using Verse;

namespace CombatExtended.HarmonyCE.Compatibility;

// Unload CE ammo before Rimsenal's modular reconfigure destroys the old weapon.
[HarmonyPatch]
internal static class Harmony_RimsenalModularReconfigure
{
    private static bool Prepare() =>
        ModLister.GetActiveModWithIdentifier("rimsenal.core") != null
        && AccessTools.TypeByName("Rimsenal.Core.ModularWeaponUtility") != null;

    private static MethodBase TargetMethod() =>
        AccessTools.Method("Rimsenal.Core.ModularWeaponUtility:TryReplace");

    private static void Prefix(ThingWithComps original)
    {
        var ammo = original?.TryGetComp<CompAmmoUser>();
        if (ammo == null || !ammo.UseAmmo)
        {
            return;
        }

        var underBarrel = original.TryGetComp<CompUnderBarrel>();
        if (underBarrel != null && !underBarrel.OneAmmoHolder && underBarrel.Props.propsUnderBarrel != null
            && underBarrel.CompAmmo != null && underBarrel.CompFireModes != null)
        {
            ammo.TryUnload();
            underBarrel.SwitchToUB();
            ammo.TryUnload();
            underBarrel.SwithToB();
        }
        else
        {
            ammo.TryUnload();
        }
    }
}
