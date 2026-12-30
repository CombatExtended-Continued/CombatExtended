using Verse;

namespace CombatExtended;

/// <summary>A handheld mortar needs open sky above the shooter.</summary>
public class Verb_ShootHandheldMortarCE : Verb_ShootMortarCE
{
    public override bool CanHitTargetFrom(IntVec3 root, LocalTargetInfo targ, out string report)
    {
        if (IsRoofed(root))
        {
            report = "Roofed".Translate().CapitalizeFirst();
            return false;
        }

        return base.CanHitTargetFrom(root, targ, out report);
    }

    public override bool TryStartCastOn(LocalTargetInfo castTarg, LocalTargetInfo destTarg,
        bool surpriseAttack = false, bool canHitNonTargetPawns = true, bool preventFriendlyFire = false,
        bool nonInterruptingSelfCast = false)
    {
        return caster != null && !IsRoofed(caster.Position)
            && base.TryStartCastOn(castTarg, destTarg, surpriseAttack, canHitNonTargetPawns,
                preventFriendlyFire, nonInterruptingSelfCast);
    }

    public override bool TryCastShot()
    {
        // A roof can appear while the pawn is warming up.
        return caster != null && !IsRoofed(caster.Position) && base.TryCastShot();
    }

    private bool IsRoofed(IntVec3 cell)
    {
        Map map = caster?.Map;
        return map != null && cell.InBounds(map) && cell.Roofed(map);
    }
}
