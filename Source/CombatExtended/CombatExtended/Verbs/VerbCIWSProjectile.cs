using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using Verse;

namespace CombatExtended;

public class VerbCIWSProjectile : VerbCIWS<ProjectileCE>
{
    public new VerbProperties_CIWSProjectile Props => verbProps as VerbProperties_CIWSProjectile;

    public override IEnumerable<ProjectileCE> Targets => Caster.Map?.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).OfType<ProjectileCE>() ?? Array.Empty<ProjectileCE>();

    protected override bool IsFriendlyTo(ProjectileCE thing)
    {
        if (!base.IsFriendlyTo(thing))
        {
            return false;
        }
        // The launcher is lost if it was destroyed before the game was saved, fall back to its faction.
        return thing.launcher != null ? !thing.launcher.HostileTo(Caster) : !Caster.HostileTo(thing.LauncherFaction);
    }

    protected override IEnumerable<Vector3> PredictPositions(ProjectileCE target, int maxTicks)
    {
        return target.TrajectoryWorker.PredictPositions(target, maxTicks);
    }
}
public class VerbProperties_CIWSProjectile : VerbProperties_CIWS
{
    public VerbProperties_CIWSProjectile()
    {
        this.verbClass = typeof(VerbCIWSProjectile);
        this.holdFireIcon = "UI/Buttons/CE_CIWS_Projectile";
        this.holdFireLabel = "HoldCloseInProjectilesFire";
        this.holdFireDesc = "HoldCloseInProjectilesFireDesc";
    }
    public override bool Interceptable(ThingDef targetDef) => targetDef.projectile.speed < maximumSpeed && targetDef.projectile.flyOverhead && base.Interceptable(targetDef);
    public float maximumSpeed = 80;
    public bool shouldInterceptUnpredictable = true;
    protected override IEnumerable<ThingDef> InitAllTargets() => DefDatabase<ThingDef>.AllDefsListForReading.Where(x => x.projectile != null && x.projectile.flyOverhead && x.projectile.speed < maximumSpeed);
}
