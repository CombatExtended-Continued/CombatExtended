using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using UnityEngine;

namespace CombatExtended;

public class ParryTracker : MapComponent
{
    private struct ParryCounter : IExposable
    {
        public int parries;
        private int timeoutTick;

        public ParryCounter(int timeoutTicks)
        {
            parries = 0;
            timeoutTick = Find.TickManager.TicksGame + timeoutTicks;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref parries, "parries", 0);
            Scribe_Values.Look(ref timeoutTick, "timeoutTick", 0);
        }

        public bool ShouldTimeout()
        {
            return Find.TickManager.TicksGame >= timeoutTick;
        }
    }

    private const int SkillPerParry = 4;    // Award another parry per this many skill levels
    private const int TicksToTimeout = 120; // Reset parry counter after this many ticks

    private Dictionary<Pawn, ParryCounter> parryTracker = new Dictionary<Pawn, ParryCounter>();
    private List<Pawn> reusablePawnList = new List<Pawn>();
    private List<Pawn> pawnsWorkingList = null;
    private List<ParryCounter> countersWorkingList = null;

    public ParryTracker(Map map) : base(map)
    {
    }

    private int GetUsedParriesFor(Pawn pawn)
    {
        if (!parryTracker.TryGetValue(pawn, out ParryCounter counter))
        {
            return 0;
        }
        return counter.parries;
    }

    public bool CheckCanParry(Pawn pawn)
    {
        if (pawn == null)
        {
            Log.Error("CE tried checking CanParry with Null-Pawn");
            return false;
        }
        var skill = pawn.skills?.GetSkill(SkillDefOf.Melee);
        int parrySkill;
        if (skill != null)
        {
            parrySkill = Mathf.RoundToInt(skill.Level / SkillPerParry);
        }
        else
        {
            parrySkill = pawn.def.GetModExtension<RacePropertiesExtensionCE>()?.maxParry ?? 1;
        }
        int parriesLeft = parrySkill - GetUsedParriesFor(pawn);
        return parriesLeft > 0;
    }

    public void RegisterParryFor(Pawn pawn, int timeoutTicks)
    {
        if (!parryTracker.TryGetValue(pawn, out ParryCounter counter))
        {
            // Register new pawn in tracker
            counter = new ParryCounter(timeoutTicks);
            parryTracker.Add(pawn, counter);
        }
        counter.parries++;
    }

    public void ResetParriesFor(Pawn pawn)
    {
        parryTracker.Remove(pawn);
    }

    public override void MapComponentTick()
    {
        if (Find.TickManager.TicksGame % 10 == 0)
        {
            reusablePawnList.Clear();

            foreach (var kvp in parryTracker)
            {
                if (kvp.Value.ShouldTimeout())
                {
                    reusablePawnList.Add(kvp.Key);
                }
            }

            for (int i = 0; i < reusablePawnList.Count; i++)
            {
                parryTracker.Remove(reusablePawnList[i]);
            }
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();

        if (Scribe.mode == LoadSaveMode.Saving)
        {
            pawnsWorkingList = new List<Pawn>();
            countersWorkingList = new List<ParryCounter>();

            foreach (var kvp in parryTracker)
            {
                pawnsWorkingList.Add(kvp.Key);
                countersWorkingList.Add(kvp.Value);
            }
        }
        else if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            pawnsWorkingList = null;
            countersWorkingList = null;
        }

        Scribe_Collections.Look(ref pawnsWorkingList, "parryPawns", LookMode.Reference);
        Scribe_Collections.Look(ref countersWorkingList, "parryCounters", LookMode.Deep);

        if (Scribe.mode == LoadSaveMode.LoadingVars)
        {
            parryTracker.Clear();
        }
        else if (Scribe.mode == LoadSaveMode.ResolvingCrossRefs)
        {
            parryTracker.Clear();

            if (pawnsWorkingList != null && countersWorkingList != null && pawnsWorkingList.Count == countersWorkingList.Count)
            {
                for (int i = 0; i < pawnsWorkingList.Count; i++)
                {
                    if (pawnsWorkingList[i] != null)
                    {
                        parryTracker[pawnsWorkingList[i]] = countersWorkingList[i];
                    }
                }
            }

            pawnsWorkingList = null;
            countersWorkingList = null;
        }
        else if (Scribe.mode == LoadSaveMode.Saving)
        {
            pawnsWorkingList = null;
            countersWorkingList = null;
        }
    }
}
