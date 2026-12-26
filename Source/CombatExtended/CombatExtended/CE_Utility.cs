using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using CombatExtended.Compatibility;
using RimWorld;
using RimWorld.Planet;
using Unity.Collections;
using UnityEngine;
using Verse;
using Verse.AI;
using Random = UnityEngine.Random;
namespace CombatExtended;

public static class CE_Utility
{
    #region Camera

    public static float CameraAltitude
    {
        get
        {
            return Find.CameraDriver?.CurrentRealPosition.y ?? -1;
        }
    }

    #endregion

    #region Math

    public static float RandomGaussian(float minValue = 0.0f, float maxValue = 1.0f)
    {
        float u, v, S;
        do
        {
            u = 2.0f * Random.value - 1.0f;
            v = 2.0f * Random.value - 1.0f;
            S = u * u + v * v;
        }
        while (S >= 1.0f);
        float std = u * Mathf.Sqrt(-2.0f * Mathf.Log(S) / S);
        float mean = (minValue + maxValue) / 2.0f;
        float sigma = (maxValue - mean) / 5.0f;
        return Mathf.Clamp(std * sigma + mean, minValue, maxValue);
    }

    #endregion

    #region Verb Utilities

    /// <summary>
    /// Retrieves the VerbPropertiesCE from the primary verb of a weapon.
    /// Used for non-verb locations that need to check verb-level flags like useEquipmentStatValues.
    /// </summary>
    public static VerbPropertiesCE GetPrimaryVerbPropsCE(Thing thing)
    {
        return (thing as ThingWithComps)?.TryGetComp<CompEquippable>()?.PrimaryVerb?.verbProps as VerbPropertiesCE;
    }

    #endregion

    #region Attachments

    /// <summary>
    /// A comibination of StatWorker.FinalizeValue and GetStatValue but with the ability to get stats without attachments affecting the calculations or using a custom list of stats
    /// </summary>
    /// <param name="platform"></param>
    /// <param name="stat"></param>
    /// <param name="applyPostProcess"></param>
    /// <returns></returns>
    public static float GetWeaponStatWith(this WeaponPlatform platform, StatDef stat, List<AttachmentLink> links, bool applyPostProcess = true)
    {
        StatRequest req = StatRequest.For(platform);
        float val = stat.Worker.GetValueUnfinalized(StatRequest.For(platform));
        if (stat.parts != null)
        {
            for (int i = 0; i < stat.parts.Count; i++)
            {
                if (!(stat.parts[i] is StatPart_Attachments))
                {
                    stat.parts[i].TransformValue(req, ref val);
                }
            }
            if (links != null)
            {
                stat.TransformValue(links, ref val);
            }
        }
        if (applyPostProcess && stat.postProcessCurve != null)
        {
            val = stat.postProcessCurve.Evaluate(val);
        }
        if (applyPostProcess && stat.postProcessStatFactors != null)
        {
            for (int j = 0; j < stat.postProcessStatFactors.Count; j++)
            {
                val *= req.Thing.GetStatValue(stat.postProcessStatFactors[j]);
            }
        }
        if (Find.Scenario != null)
        {
            val *= Find.Scenario.GetStatFactor(stat);
        }
        if (Mathf.Abs(val) > stat.roundToFiveOver)
        {
            val = Mathf.Round(val / 5f) * 5f;
        }
        if (stat.roundValue)
        {
            val = Mathf.RoundToInt(val);
        }
        if (applyPostProcess)
        {
            val = Mathf.Clamp(val, stat.minValue, stat.maxValue);
        }
        return val;
    }

    /// <summary>
    /// Used to setup the weapon from the current loadout
    /// </summary>
    /// <param name="pawn"></param>
    /// <returns></returns>
    public static bool TrySyncPlatformLoadout(this WeaponPlatform platform, Pawn pawn)
    {
        Loadout loadout = pawn.GetLoadout();
        if (loadout == null)
        {
            return false;
        }
        LoadoutSlot slot = loadout.GetSlotsFor(pawn).FirstOrFallback(s => s.weaponPlatformDef == platform.Platform);
        // if no slot mention this or it allows everything return false
        if (slot == null || slot.allowAllAttachments)
        {
            return false;
        }
        bool update = false;
        // check if the current setup include everything we need.
        foreach (AttachmentDef def in slot.attachments)
        {
            if (!platform.TargetConfig.Any(a => a == def))
            {
                update = true;
                break;
            }
        }
        if (update)
        {
            // sync the loadout with the weapon.
            platform.TargetConfig = slot.attachments;
            platform.UpdateConfiguration();
        }
        return update;
    }

    /// <summary>
    /// Used to obtain the explaination for stat values for weapons with attachments.
    /// </summary>
    /// <param name="stat">StatDef</param>
    /// <param name="links">AttachmentLinks</param>
    /// <returns>Explaination</returns>
    public static string ExplainAttachmentsStat(this StatDef stat, IEnumerable<AttachmentLink> links)
    {
        if (links == null || links.Count() == 0)
        {
            return null;
        }
        StringBuilder sb = new StringBuilder();
        bool anyOffsets = false;
        bool anyFactors = false;
        foreach (AttachmentLink link in links)
        {
            StatModifier modifier = link.statReplacers?.FirstOrFallback(m => m.stat == stat) ?? null;
            if (modifier == null)
            {
                continue;
            }
            // stop since we found an override modifier.
            sb.AppendLine("Replaced with " + link.attachment.LabelCap + ": " + modifier.value);
            break;
        }
        foreach (AttachmentLink link in links)
        {
            StatModifier modifier = link.statOffsets?.FirstOrFallback(m => m.stat == stat) ?? null;
            if (modifier == null || modifier.value == 0)
            {
                continue;
            }
            if (!anyOffsets)
            {
                sb.AppendLine("Attachment offsets:");
                anyOffsets = true;
            }
            sb.AppendLine("    " + link.attachment.LabelCap + ": " + stat.Worker.ValueToString(modifier.value, finalized: false, ToStringNumberSense.Offset));
        }
        foreach (AttachmentLink link in links)
        {
            StatModifier modifier = link.statMultipliers?.FirstOrFallback(m => m.stat == stat) ?? null;
            if (modifier == null || modifier.value == 0 || modifier.value == 1)
            {
                continue;
            }
            if (!anyFactors)
            {
                sb.AppendLine("Attachment factors:");
                anyFactors = true;
            }
            sb.AppendLine("    " + link.attachment.LabelCap + ": " + stat.Worker.ValueToString(modifier.value, finalized: false, ToStringNumberSense.Factor));
        }
        return sb.ToString();
    }

    /// <summary>
    /// A comibination of StatWorker.FinalizeValue and GetStatValue but with the ability to get stats without attachments affecting the calculations or using a custom list of stats.
    /// This version can be used with only the weapon def.
    /// </summary>
    /// <param name="platform"></param>
    /// <param name="stat"></param>
    /// <param name="applyPostProcess"></param>
    /// <returns></returns>
    public static float GetWeaponStatAbstractWith(this WeaponPlatformDef platform, StatDef stat, List<AttachmentLink> links, bool applyPostProcess = true)
    {
        platform.statBases.FirstOrFallback(s => s.stat == stat);
        StatModifier statBase = platform.statBases.FirstOrFallback(s => s.stat == stat);
        float val = statBase != null ? statBase.value : stat.defaultBaseValue;
        if (stat.parts != null)
        {
            for (int i = 0; i < stat.parts.Count; i++)
            {
                if (stat.parts[i] is StatPart_Quality || stat.parts[i] is StatPart_Quality_Offset)
                {
                    stat.parts[i].TransformValue(new StatRequest
                    {
                        qualityCategoryInt = QualityCategory.Normal
                    }, ref val);
                }
            }
            if (links != null)
            {
                stat.TransformValue(links, ref val);
            }
        }
        if (applyPostProcess && stat.postProcessCurve != null)
        {
            val = stat.postProcessCurve.Evaluate(val);
        }
        if (Find.Scenario != null)
        {
            val *= Find.Scenario.GetStatFactor(stat);
        }
        if (Mathf.Abs(val) > stat.roundToFiveOver)
        {
            val = Mathf.Round(val / 5f) * 5f;
        }
        if (stat.roundValue)
        {
            val = Mathf.RoundToInt(val);
        }
        if (applyPostProcess)
        {
            val = Mathf.Clamp(val, stat.minValue, stat.maxValue);
        }
        return val;
    }

    /// <summary>
    /// Return wether you attach an attachment to a weapon with having to remove stuff.
    /// </summary>
    /// <param name="attachment">Attachment</param>
    /// <param name="platform">Weapon</param>
    /// <returns>Wether you can attach without conflicts</returns>
    public static bool CanAttachTo(this AttachmentDef attachment, WeaponPlatform platform)
    {
        foreach (AttachmentLink link in platform.attachments)
        {
            if (!platform.Platform.AttachmentsCompatible(link.attachment, attachment))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Used to tranform a stat for a given attachment link list. It will first check for overriden stats then apply offsets and multipliers.
    /// </summary>
    /// <param name="stat">StatDef</param>
    /// <param name="links">The current attachment links</param>
    /// <param name="val">Val</param>
    public static void TransformValue(this StatDef stat, List<AttachmentLink> links, ref float val)
    {
        if (links == null || links.Count == 0)
        {
            return;
        }
        for (int i = 0; i < links.Count; i++)
        {
            AttachmentLink link = links[i];
            StatModifier modifier = link.statReplacers?.FirstOrFallback(m => m.stat == stat) ?? null;
            if (modifier == null)
            {
                continue;
            }
            // stop since we found an override modifier.
            val = modifier.value;
            return;
        }
        for (int i = 0; i < links.Count; i++)
        {
            AttachmentLink link = links[i];
            StatModifier modifier = link.statOffsets?.FirstOrFallback(m => m.stat == stat) ?? null;
            if (modifier == null)
            {
                continue;
            }
            val += modifier.value;
        }
        for (int i = 0; i < links.Count; i++)
        {
            AttachmentLink link = links[i];
            StatModifier modifier = link.statMultipliers?.FirstOrFallback(m => m.stat == stat) ?? null;
            if (modifier == null || modifier.value <= 0)
            {
                continue;
            }
            val *= modifier.value;
        }
    }

    #endregion

    #region Blitting
    private const int blitMaxDimensions = 64;

    /// <summary>
    /// Code from https://gamedev.stackexchange.com/questions/92285/unity3d-resize-texture-without-corruption
    /// </summary>
    /// <param name="texture">Any texture with or without read-write protection</param>
    /// <param name="blitRect">The Rect to be extracted from the <i>rtSize</i>'d render of <i>texture</i> (.x+.width, .y+.height smaller than <i>rtSize</i>)</param>
    /// <param name="rtSize">The size that <i>texture</i> is to be rendered at</param>
    /// <returns>Texture2D of size <i>blitRect</i>.width, <i>blitRect</i>.height extracted from a <i>rtSize</i>[0] width, <i>rtSize</i>[1] height render of <i>texture</i> starting at position (<i>blitRect</i>.x, <i>blitRect</i>.y).</returns>
    public static Texture2D Blit(this Texture2D texture, Rect blitRect, int[] rtSize)
    {
        var prevFilterMode = texture.filterMode;
        texture.filterMode = FilterMode.Point;

        RenderTexture rt = RenderTexture
                           .GetTemporary(rtSize[0],                        //render width
                                         rtSize[1],                       //render height
                                         0,                               //no depth buffer
                                         RenderTextureFormat.Default,     //default (=automatic) color mode
                                         RenderTextureReadWrite.Default,  //default (=automatic) r/w mode
                                         1);                              //no anti-aliasing (1=none,2=2x,4=4x,8=8x)

        rt.filterMode = FilterMode.Point;

        RenderTexture.active = rt;

        Graphics.Blit(texture, rt);

        Texture2D blit = new Texture2D((int)blitRect.width, (int)blitRect.height);
        blit.ReadPixels(blitRect, 0, 0);
        blit.Apply();

        RenderTexture.active = null;

        texture.filterMode = prevFilterMode;

        return blit;
    }

    /// <summary>
    /// Texture2D.GetPixels() method circumventing the read-write protection and taking into account <i>blitMaxDimensions</i>.
    /// </summary>
    /// <param name="texture">Any texture with/without read-write protection, of any size (but will be scaled to blitMaxDimensions if larger than those)</param>
    /// <param name="width">Final width of Color[]</param>
    /// <param name="height">Final height of Color[]</param>
    /// <returns>Color[] array after resizing to fit blitMaxDimensions</returns>
    public static Color[] GetColorSafe(this Texture2D texture, out int width, out int height)
    {
        (width, height) = GetScaledSize(texture);

        Color[] color = null;

        var blitRect = new Rect(0, 0, width, height);
        var rtSize = new[] { width, height };

        if (width == texture.width && height == texture.height)
        {
            try
            {
                color = texture.GetPixels();
            }
            catch
            {
                color = texture.Blit(blitRect, rtSize).GetPixels();
            }
        }
        else
        {
            color = texture.Blit(blitRect, rtSize).GetPixels();
        }
        return color;
    }

    public static (int width, int height) GetScaledSize(Texture2D texture)
    {
        int width = texture.width;
        int height = texture.height;
        if (texture.width > texture.height)
        {
            width = Math.Min(width, blitMaxDimensions);
            height = (int)(width * (texture.height / (float)texture.width));
        }
        else if (texture.height > texture.width)
        {
            height = Math.Min(height, blitMaxDimensions);
            width = (int)(height * (texture.width / (float)texture.height));
        }
        else
        {
            width = Math.Min(width, blitMaxDimensions);
            height = Math.Min(height, blitMaxDimensions);
        }
        return (width, height);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RenderTexture BlitToRenderTexture(Texture2D tex, int w, int h)
    {
        RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.Default, RenderTextureReadWrite.Default, 1);
        rt.filterMode = FilterMode.Point;
        Graphics.Blit(tex, rt);
        return rt;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color[] ConvertToColors(NativeArray<Color32> raw)
    {
        Color[] colors = new Color[raw.Length];
        for (int i = 0; i < raw.Length; i++)
        {
            colors[i] = new Color(raw[i].r / 255f, raw[i].g / 255f, raw[i].b / 255f, raw[i].a / 255f);
        }
        return colors;
    }

    public static Texture2D BlitCrop(this Texture2D texture, Rect blitRect)
    {
        return texture.Blit(blitRect, new[] { texture.width, texture.height });
    }
    #endregion

    #region Misc
    /// <summary>
    /// Returns the last occurance (instead of first) of a modextension
    /// </summary>

    public static T GetLastModExtension<T>(this Def def) where T : DefModExtension
    {
        if (def.modExtensions == null)
        {
            return null;
        }
        for (int i = def.modExtensions.Count - 1; i >= 0; i--)
        {
            if (def.modExtensions[i] is T)
            {
                return def.modExtensions[i] as T;
            }
        }
        return null;
    }
    public static List<ThingDef> allWeaponDefs = new List<ThingDef>();

    public static void UpdateLabel(this Def def, string label)
    {
        def.label = label;
        def.cachedLabelCap = "";
    }

    /// <summary>
    /// Generates a random Vector2 in a circle with given radius
    /// </summary>
    public static Vector2 GenRandInCircle(float radius)
    {
        //Fancy math to get random point in circle
        double angle = Rand.Value * Math.PI * 2;
        double range = Rand.Value * radius;
        return new Vector2((float)(range * Math.Cos(angle)), (float)(range * Math.Sin(angle)));
    }

    /// <summary>
    /// Calculates the actual current movement speed of a pawn
    /// </summary>
    /// <param name="pawn">Pawn to calculate speed of</param>
    /// <returns>Move speed in cells per second</returns>
    public static float GetMoveSpeed(Pawn pawn)
    {
        if (!pawn.pather.Moving)
        {
            return 0f;
        }
        float movePerTick = 60 / pawn.GetStatValue(StatDefOf.MoveSpeed, false);    //Movement per tick

        //pawn.pather.nextCellCostLeft
        //the orginial is (pawn.Position, false, pawn.Position) before 1.3

        movePerTick += pawn.Map.pathing.For(pawn).pathGrid.CalculatedCostAt(pawn.pather.nextCell, perceivedStatic: false, pawn.Position);
        Building edifice = pawn.Position.GetEdifice(pawn.Map);
        if (edifice != null)
        {
            movePerTick += edifice.PathWalkCostFor(pawn);
        }

        //Case switch to handle walking, jogging, etc.
        if (pawn.CurJob != null)
        {
            switch (pawn.CurJob.locomotionUrgency)
            {
                case LocomotionUrgency.Amble:
                    movePerTick *= 3;
                    if (movePerTick < 60)
                    {
                        movePerTick = 60;
                    }
                    break;
                case LocomotionUrgency.Walk:
                    movePerTick *= 2;
                    if (movePerTick < 50)
                    {
                        movePerTick = 50;
                    }
                    break;
                case LocomotionUrgency.Jog:
                    break;
                case LocomotionUrgency.Sprint:
                    movePerTick = Mathf.RoundToInt(movePerTick * 0.75f);
                    break;
            }
        }
        return 60 / movePerTick;
    }

    /// <summary>
    /// Night vision efficiency of a pawn ignoring weapon optics (apparel, implants, genes and race only).
    /// Used to reduce the darkness penalty to movement, work and reading speed.
    /// </summary>
    public static float NightVisionWithoutWeapon(Pawn pawn)
    {
        StatDef stat = CE_StatDefOf.NightVisionEfficiency;
        float normal = pawn.GetStatValue(stat);
        ThingWithComps weapon = pawn.equipment?.Primary;

        // No weapon, or the weapon is not the source of the value: the regular value is already weapon-free.
        if (weapon == null || weapon.GetStatValue(CE_StatDefOf.NightVisionEfficiency_Weapon) < normal)
        {
            return normal;
        }

        // The weapon may be the source: select again from base value and offsets with weapons ignored.
        StatRequest req = StatRequest.For(pawn);
        float result = stat.Worker.GetValueUnfinalized(req, true);
        foreach (StatPart part in stat.parts)
        {
            if (part is StatPart_StatSelect select)
            {
                select.TransformValue(req, ref result, false);
            }
        }
        return Mathf.Clamp(result, stat.minValue, stat.maxValue);
    }

    public static float GetLightingShift(Thing caster, float glowAtTarget)
    {
        return Mathf.Max((1.0f - glowAtTarget) * (1.0f - caster.GetStatValue(CE_StatDefOf.NightVisionEfficiency)), 0f);
    }

    public static float ClosestDistBetween(Vector2 origin, Vector2 destination, Vector2 target)
    {
        return Mathf.Abs((destination.y - origin.y) * target.x - (destination.x - origin.x) * target.y + destination.x * origin.y - destination.y * origin.x) / (destination - origin).magnitude;
    }

    public static float DistanceBetweenTiles(int firstTile, int endTile, int maxCells = 500)
    {
        return Find.WorldGrid.TraversalDistanceBetween(firstTile, endTile, maxDist: maxCells);
    }

    public static IntVec3 ExitCell(this Ray ray, Map map)
    {
        Vector3 mapSize = map.Size.ToVector3();
        mapSize.y = Mathf.Max(mapSize.x, mapSize.z);
        Bounds mapBounds = new Bounds(mapSize.Yto0() / 2f, mapSize);
        mapBounds.IntersectRay(ray, out float dist);
        Vector3 exitCell = ray.GetPoint(dist);
        exitCell.x = Mathf.Clamp(exitCell.x, 0, mapSize.x - 1);
        exitCell.z = Mathf.Clamp(exitCell.z, 0, mapSize.z - 1);
        exitCell.y = 0;
        return exitCell.ToIntVec3();
    }

    /// <summary>
    /// Attempts to find a turret operator. Accepts any Thing as input and does a sanity check to make sure it is an actual turret.
    /// </summary>
    /// <param name="thing">The turret to check for an operator</param>
    /// <returns>Turret operator if one is found, null if not</returns>
    public static Pawn TryGetTurretOperator(Thing thing)
    {
        // Building_TurretGunCE DOES NOT inherit from Building_TurretGun!!!
        if (thing is Building_Turret)
        {
            CompMannable comp = thing.TryGetComp<CompMannable>();
            if (comp != null)
            {
                return comp.ManningPawn;
            }
        }
        return null;
    }

    /// <summary>
    /// Extension method to determine whether a pawn has equipped a shield
    /// </summary>
    /// <returns>True if the pawn has a shield equipped</returns>
    public static bool HasShield(this Pawn pawn)
    {
        if ((pawn.apparel?.WornApparelCount ?? 0) == 0)
        {
            return false;
        }
        return pawn.apparel.WornApparel.Any(a => a is Apparel_Shield);
    }

    /// <summary>
    /// Extension method to determine whether a pawn has equipped two handed weapon
    /// </summary>
    /// <returns>True if the pawn has equipped a two handed weapon</returns>
    public static bool HasTwoWeapon(this Pawn pawn)
    {
        if (pawn.equipment?.Primary == null)
        {
            return false;
        }
        return !(pawn.equipment.Primary.def.weaponTags?.Contains(Apparel_Shield.OneHandedTag) ?? false);
    }

    /// <summary>
    /// Extension method to determine whether a pawn has equipped two handed weapon
    /// </summary>
    /// <returns>True if the pawn has equipped a two handed weapon</returns>
    public static bool IsTwoHandedWeapon(this Thing weapon)
    {
        return !(weapon.def.weaponTags?.Contains(Apparel_Shield.OneHandedTag) ?? false);
    }

    /// <summary>
    /// Extension method to determine whether a ranged weapon has ammo available to it
    /// </summary>
    /// <returns>True if the gun has no CompAmmoUser, doesn't use ammo or has ammo in its magazine or carrier inventory, false otherwise</returns>
    public static bool HasAmmo(this ThingWithComps gun)
    {
        CompAmmoUser comp = gun.TryGetComp<CompAmmoUser>();
        if (comp == null)
        {
            return true;
        }
        return !comp.UseAmmo || comp.CurMagCount > 0 || comp.HasAmmo;
    }

    public static bool CanBeStabilized(this Hediff diff)
    {
        HediffWithComps hediff = diff as HediffWithComps;
        if (hediff == null)
        {
            return false;
        }
        if (hediff.BleedRate == 0f || hediff.IsTended() || hediff.IsPermanent())
        {
            return false;
        }
        HediffComp_Stabilize comp = hediff.TryGetComp<HediffComp_Stabilize>();
        return comp != null && !comp.Stabilized;
    }

    /// <summary>
    /// Attempts to get the weapon from the equipper of the weapon that launched the projectile
    /// </summary>
    /// <param name="launcher">The equipper of the weapon that launched the projectile</param>
    /// <returns>Weapon if one is found, null if not</returns>
    /*
     * Fundamentally broken - will null ref if launcher pawn drops equipment in-between firing the projectile and it impacting -NIA
    public static Thing GetWeaponFromLauncher(Thing launcher)
    {
        if (launcher is Pawn pawn)
            return pawn.equipment?.Primary;
        if (launcher is Building_TurretGunCE turretCE)
            return turretCE.Gun;
        return null;
    }
    */

    /// <summary>
    /// A copy of the same function in Rimworld.EquipmentUtility, except changing requirement to Verb.
    /// </summary>
    /// 

    private static readonly SimpleCurve RecoilCurveAxisY = new SimpleCurve
{
    new CurvePoint(0f, 0f),
    new CurvePoint(1f, 0.03f),
    new CurvePoint(2f, 0.04f)
};

    private static readonly SimpleCurve RecoilCurveRotation = new SimpleCurve
{
    new CurvePoint(0f, 0f),
    new CurvePoint(1f, 2.5f),
    new CurvePoint(2f, 3f)
};

    const float RecoilMagicNumber = 2.6f;
    const float MuzzleRiseMagicNumber = 0.1f;

    public static void Recoil(ThingDef weaponDef, Verb shootVerb, out Vector3 drawOffset, out float angleOffset, float aimAngle, bool handheld)
    {
        drawOffset = Vector3.zero;
        angleOffset = 0f;
        if (shootVerb == null || shootVerb.IsMeleeAttack)
        {
            return;
        }

        float baseDuration = shootVerb.verbProps.burstShotCount > 1
            ? shootVerb.verbProps.ticksBetweenBurstShots
            : weaponDef.GetStatValueDef(StatDefOf.RangedWeapon_Cooldown) * 20f;
        // Very short bursts disable the animation even if the weapon extends its recoil duration.
        if (baseDuration < 2)
        {
            return;
        }

        var recoilAdjustExtension = weaponDef.GetModExtension<GunDrawExtension>();
        float duration = recoilAdjustExtension?.recoilTick > 0 ? recoilAdjustExtension.recoilTick : baseDuration;
        int elapsedTicks = Find.TickManager.TicksGame - shootVerb.LastShotTick;
        if (elapsedTicks >= duration)
        {
            return;
        }

        float recoil = 0f;
        if (shootVerb is Verb_LaunchProjectileCE verbCE)
        {
            recoil = verbCE.RecoilAmount;
        }
        else
        {
            recoil = ((VerbPropertiesCE)shootVerb.verbProps).recoilAmount;
        }

        recoil = Math.Min(recoil * recoil, 20) * RecoilMagicNumber * Mathf.Clamp((float)Math.Log10(baseDuration), 0.1f, 10);

        Rand.PushState(shootVerb.LastShotTick);
        try
        {
            float muzzleJumpModifier = 10 * (float)Math.Log10(recoil) + 3;
            if (recoilAdjustExtension != null)
            {
                recoil *= recoilAdjustExtension.recoilModifier;
                recoil = recoilAdjustExtension.recoilScale > 0 ? recoilAdjustExtension.recoilScale : recoil;
                muzzleJumpModifier *= recoilAdjustExtension.muzzleJumpModifier > 0 ? recoilAdjustExtension.muzzleJumpModifier : 1;
            }

            if (recoil <= 0) { return; }

            if (handheld)
            {
                if (weaponDef.weaponTags != null && weaponDef.weaponTags.Contains("CE_OneHandedWeapon"))
                {
                    recoil /= 3;
                    muzzleJumpModifier *= 1.5f;
                }
                else
                {
                    recoil /= 1.3f;
                }
                if (recoil > 15)
                {
                    recoil = 15;
                }
            }

            float progress = Mathf.Clamp01(elapsedTicks / duration);
            float remainingRecoil = Mathf.Lerp(recoil, 0f, progress);
            drawOffset = new Vector3(0f, 0f, -RecoilCurveAxisY.Evaluate(progress)) * remainingRecoil;
            angleOffset = (handheld ? -1 : Rand.Sign) * RecoilCurveRotation.Evaluate(progress) * remainingRecoil * MuzzleRiseMagicNumber * muzzleJumpModifier;
            drawOffset = drawOffset.RotatedBy(aimAngle);
        }
        finally
        {
            Rand.PopState();
        }
    }
    #endregion Misc

    #region MoteThrower
    public static void GenerateAmmoCasings(ProjectilePropertiesCE projProps, Vector3 drawPosition, Map map, float shotRotation = -180f, float recoilAmount = 2f, bool fromPawn = false, GunDrawExtension extension = null, int randSeedOverride = -1)
    {
        if (projProps.dropsCasings)
        {
            if (Controller.settings.ShowCasings)
            {
                ThrowEmptyCasing(drawPosition, map, DefDatabase<FleckDef>.GetNamed(projProps.casingMoteDefname), recoilAmount, shotRotation, 1f, fromPawn, extension, randSeedOverride);
            }
            if (Controller.settings.CreateCasingsFilth)
            {
                MakeCasingFilth(drawPosition.ToIntVec3(), map, DefDatabase<ThingDef>.GetNamed(projProps.casingFilthDefname));
            }
        }
    }


    //Don't use it when frompawn since pawn gun draw harmony patch handled it.
    static Vector3 CasingOffsetRotated(GunDrawExtension ext, float shotRotation, bool flip)
    {
        if (ext == null || ext.CasingOffset == Vector2.zero)
        {
            return Vector3.zero;
        }
        return (new Vector3(flip ? -ext.CasingOffset.x : ext.CasingOffset.x, 0, ext.CasingOffset.y) + RandomOriginOffset(ext.CasingOffsetRandomRange)).RotatedBy(shotRotation);
    }

    //No need to null check as the function calling it already handled it
    static Vector3 RandomOriginOffset(Vector2 randRange)
    {
        if (randRange.y == 0 && randRange.x == 0)
        {
            return Vector3.zero;
        }
        return new Vector3(Rand.Range(-randRange.x, randRange.x), 0, Rand.Range(-randRange.y, randRange.y));
    }


    public static void ThrowEmptyCasing(Vector3 loc, Map map, FleckDef casingFleckDef, float recoilAmount, float shotRotation, float size = 1f, bool fromPawn = false, GunDrawExtension extension = null, int randSeedOverride = -1)
    {
        if (!loc.ShouldSpawnMotesAt(map) || map.moteCounter.SaturatedLowPriority)
        {
            return;
        }
        if (recoilAmount <= 0)
        {
            recoilAmount = 1; //avoid division errors in case of guns without recoil
        }
        if (randSeedOverride > 0)
        {
            Rand.PushState(randSeedOverride);
        }
        else
        {
            Rand.PushState();
        }
        FleckCreationData creationData = FleckMaker.GetDataStatic(loc, map, casingFleckDef);
        creationData.velocitySpeed = Rand.Range(1.5f, 2f) * recoilAmount;
        creationData.airTimeLeft = Rand.Range(1f, 1.5f) / creationData.velocitySpeed;

        //Just in case a super low recoil caused the airtimeleft to be super high.
        if (creationData.airTimeLeft > 1.5f)
        {
            creationData.airTimeLeft = Rand.Range(1f, 1.5f);
        }


        creationData.scale = Rand.Range(0.5f, 0.3f) * size;
        creationData.spawnPosition = loc;
        int randomAngle = Rand.Range(-20, 20);
        //shotRotation goes from -270 to +90, while fleck angle uses 0 to 360 degrees (0 deg being North for both cases), so a conversion is used
        //^ not anymore, now it gets aiming angle instead
        //+90 makes casings fly to gun's right side
        bool flip = false;
        if (fromPawn && shotRotation > 200f && shotRotation < 340f)
        {
            flip = true;
        }


        creationData.rotation = (flip ? shotRotation + 90 : shotRotation + 90) + Rand.Range(-3f, 4f);
        creationData.rotationRate = Rand.Range(-150, 150) / recoilAmount;


        float casingAngleOffset = 0;
        //Extension overrides
        if (extension != null)
        {
            if (fromPawn)
            {
                creationData.spawnPosition += RandomOriginOffset(extension.CasingOffsetRandomRange).RotatedBy(shotRotation);
            }
            else
            {
                creationData.spawnPosition += CasingOffsetRotated(extension, shotRotation, flip);
            }
            casingAngleOffset = extension.CasingAngleOffset;

            if (extension.AdvancedCasingVariables)
            {
                casingAngleOffset += extension.CasingAngleOffsetRange.RandomInRange;

                if (extension.CasingLifeTimeOverrideRange.min > 0)
                {
                    creationData.airTimeLeft = extension.CasingLifeTimeOverrideRange.RandomInRange;
                }
                else if (extension.CasingLifeTimeMultiplier > 0)
                {
                    creationData.airTimeLeft *= extension.CasingLifeTimeMultiplier;
                }

                if (extension.CasingSpeedOverrideRange.min > 0)
                {
                    creationData.velocitySpeed = extension.CasingSpeedOverrideRange.RandomInRange;
                }
                else if (extension.CasingSpeedMultiplier > 0)
                {
                    creationData.velocitySpeed *= extension.CasingSpeedMultiplier;
                }
            }

            creationData.scale *= extension.CasingSizeOffset;

            creationData.rotation += Rand.Range(-extension.CasingRotationRandomRange, extension.CasingRotationRandomRange);
        }

        creationData.velocityAngle = flip ? shotRotation - 90 - casingAngleOffset + randomAngle : shotRotation + 90 + casingAngleOffset + randomAngle;
        map.flecks.CreateFleck(creationData);
        Rand.PopState();
    }

    public static void MakeCasingFilth(IntVec3 position, Map map, ThingDef casingFilthDef)
    {
        Rand.PushState();
        float makeFilthChance = Rand.Range(0f, 1f);
        if (makeFilthChance > 0.9f && position.Walkable(map))
        {
            FilthMaker.TryMakeFilth(position, map, casingFilthDef);
        }
        Rand.PopState();
    }

    public static void MakeIconOverlay(Pawn pawn, ThingDef moteDef)
    {
        if (pawn.Map == null)
        {
            return;
        }
        MoteThrownAttached moteThrown = (MoteThrownAttached)ThingMaker.MakeThing(moteDef);
        moteThrown.Attach(pawn);
        moteThrown.exactPosition = pawn.DrawPos;
        moteThrown.Scale = 1.0f;
        moteThrown.SetVelocity(Rand.Range(20f, 25f), 0.4f);
        GenSpawn.Spawn(moteThrown, pawn.Position, pawn.Map);
    }
    #endregion

    #region Physics
    /// <summary>
    /// Gravity constant in meters per second squared
    /// </summary>
    public const float GravityConst = 9.8f;
    public const float MetersPerCellWidth = 5f;
    public const float MetersPerCellHeight = 1.75f;

    public static Bounds GetBoundsFor(IntVec3 cell, RoofDef roof)
    {
        if (roof == null)
        {
            return new Bounds();
        }

        float height = CollisionVertical.WallCollisionHeight;

        if (roof.isNatural)
        {
            height *= CollisionVertical.NaturalRoofThicknessMultiplier;
        }

        if (roof.isThickRoof)
        {
            height *= CollisionVertical.ThickRoofThicknessMultiplier;
        }

        height = Mathf.Max(0.1f, height - CollisionVertical.WallCollisionHeight);

        Vector3 center = cell.ToVector3Shifted();
        center.y = CollisionVertical.WallCollisionHeight + height / 2f;

        return new Bounds(center,
                          new Vector3(1f, height, 1f));
    }

    public static Bounds GetBoundsFor(Thing thing)
    {
        if (thing == null)
        {
            return new Bounds();
        }
        var height = new CollisionVertical(thing);
        float length;
        float width;
        var thingPos = thing.DrawPos;
        thingPos.y = height.Max - height.HeightRange.Span / 2;
        if (thing is Building)
        {
            IntVec2 rotatedSize = thing.RotatedSize;
            length = rotatedSize.x;
            width = rotatedSize.z;
        }
        else
        {
            width = GetCollisionWidth(thing);
            length = width;
        }
        Bounds bounds = new Bounds(thingPos, new Vector3(length, height.HeightRange.Span, width));
        return bounds;
    }

    /// <summary>
    /// Calculates the width of an object for purposes of bullet collision. Return value is distance from center of object to its edge in cells, so a wall filling out an entire cell has a width of 0.5.
    /// Also accounts for general body type, humanoids must be specified in the humanoidBodyList and will have reduced width relative to their overall body size.
    /// </summary>
    /// <param name="thing">The Thing to measure width of</param>
    /// <returns>Distance from center of Thing to its edge in cells</returns>
    public static float GetCollisionWidth(Thing thing)
    {
        /* Possible solution for fixing tree widths
        if (thing.IsTree())
        {
            return (thing as Plant).def.graphicData.shadowData.volume.x;
        }*/

        var pawn = thing as Pawn;
        if (pawn != null)
        {
            return GetCollisionBodyFactors(pawn).x;
        }

        return 1f;    //Buildings, etc. fill out a full square
    }

    /// <summary>
    /// Calculates whether a directed line segment intercepts a radius circle. Used to determine the intersection point.
    /// https://en.wikipedia.org/wiki/Distance_from_a_point_to_a_line#Vector_formulation
    /// Cases:
    ///  1. Start is inside, not catching outbound -> false
    ///  2. Start is inside, end is inside -> false
    ///  3. Start is inside, end is outside -> true
    ///  4. Start is outside, end is inside -> true
    ///  5. Start is outside, end is outside -> is closest point inside
    /// </summary>
    /// <param name="lineStart">The start point of the line segment</param>
    /// <param name="lineEnd">The end point of the line segment</param>
    /// <param name="center">The center of the circle</param>
    /// <param name="radius">The radius of the circle</param>
    /// <param name="map">Used for debug higlight</param>
    /// <returns>The expected intersection point, or null if the line doesn't intersect.</returns>
    public static Vector3? IntersectionPoint(Vector3 lineStart, Vector3 lineEnd, Vector3 center, float radius, bool catchOutbound = true, bool spherical = false, Map map = null)
    {
#if DEBUG
        void Message(string msg)
        {
            if (Controller.settings.DebugDrawInterceptChecks)
            {
                Log.Message(msg);
            }
        }
        if (Controller.settings.DebugDrawInterceptChecks)
        {
            map?.debugDrawer.debugCells.Clear();
            map?.debugDrawer.debugLines.Clear();
            map?.debugDrawer.DebugDrawerUpdate();
            map?.debugDrawer.FlashLine(lineStart.ToIntVec3(), lineEnd.ToIntVec3(), color: SimpleColor.Red);
        }
        Message($"p1 = {lineStart}, p2 = {lineEnd}, center = {center}, radius = {radius}");
#endif
        float radSq = radius * radius;

        // Switch to local coords.  Our virtual center is now 0,0,0
        Vector3 lp1 = lineStart - center;
        Vector3 lp2 = lineEnd - center;
        if (!spherical)
        {
            // The shield wants to do a 2-d check, so discard the y component of our local start and end
            // We do this after the conversion to local coords, so that we only have to mutate 2 vectors instead of 3.
            // Note that center is left unmutated, because it is not used in the rest of the function.
            // p1, p2 are left unmutated, but are only used when creating the output vectors to convert back from local coords.
            lp1.y = 0;
            lp2.y = 0;
        }
        float lp1sq = lp1.sqrMagnitude;
        float lp2sq = lp2.sqrMagnitude;
        Vector3 displacement;
        float displacementSq;

        bool isOutbound = lp1sq < radSq;

        if (isOutbound) // Case 1, 2, or 3
        {
            if (!catchOutbound || lp2sq < radSq) // Case 1 or 2
            {
#if DEBUG
                Message("Case 1 or 2");
#endif
                return null;
            }
            // Case 3
#if DEBUG
            Message("Case 3");
#endif
            displacement = (lp2 - lp1);
            displacementSq = displacement.sqrMagnitude;
        }
        else // case 4 or 5
        {
#if DEBUG
            Message("Case 4 or 5");
#endif
            displacement = (lp2 - lp1);
            displacementSq = displacement.sqrMagnitude;
            if (lp2sq > radSq) // case 5
            {
#if DEBUG
                Message("Case 5");
#endif
                float length = Mathf.Sqrt(displacementSq);
                // direction vector is a unit vector along the flight path
                Vector3 direction = displacement / length;

                // inline Dot product calculation
                // This is the length of the projection along the direction unit vector of (lp1 back toward the origin).
                float projectionDistance = -lp1.x * direction.x - lp1.y * direction.y - lp1.z * direction.z;

                if (projectionDistance <= 0 || projectionDistance >= length) // One of the ends is closest, and both are outside, so we didn't cross
                {
#if DEBUG
                    Log.Message("Endpoint is closest");
#endif
                    return null;
                }
                Vector3 closestPoint = lp1 + (projectionDistance / length) * displacement;
#if DEBUG
                Message($"Closest point {closestPoint}, distance: {closestPoint.sqrMagnitude}");
#endif
                if (closestPoint.sqrMagnitude > radSq) // closest point is still outside
                {
                    return null;
                }
            }
        }

        if (Mathf.Approximately(displacementSq, 0.0f))
        {
            return null;
        }

        float a = displacementSq;
        float b = 2 * (displacement.x * lp1.x + displacement.y * lp1.y + displacement.z * lp1.z);
        float c = lp1sq - radSq;

        float det = b * b - 4 * a * c; //b²-4ac
#if DEBUG
        Message($"b = {b}, c = {c}, det = {det}");
#endif
        // determinate is negative
        if (det < 0)
        {
            Log.Error("Det < 0, but we crossed the radius of the circle");
            //  line does not intersect
            return null;
        }
        // det is 0 or higher.  So the roots are -b ± √(det) / 2a
        var sqrtdet = Mathf.Sqrt(det);
        float mu1 = (-b + sqrtdet) / (2 * a);
        float mu2 = (-b - sqrtdet) / (2 * a);

        Vector3 pos = new(lineStart.x + mu1 * displacement.x, lineStart.y + mu1 * displacement.y, lineStart.z + mu1 * displacement.z);
        Vector3 neg = new(lineStart.x + mu2 * displacement.x, lineStart.y + mu2 * displacement.y, lineStart.z + mu2 * displacement.z);

        // The correct intersection point will be the one closer to the line's start, unless the segment starts inside the circle.
        Vector3 sect;
        if (
            (isOutbound && (lineEnd - pos).sqrMagnitude < (lineEnd - neg).sqrMagnitude) ||
            (!isOutbound && (lineStart - pos).sqrMagnitude < (lineStart - neg).sqrMagnitude)
        )
        {
            sect = pos;
        }
        else
        {
            sect = neg;
        }
#if DEBUG
        if (Controller.settings.DebugDrawInterceptChecks)
        {
            map?.debugDrawer.FlashCell(sect.ToIntVec3(), 1, "0");
        }
#endif
        return sect;
    }

    /// <summary>
    /// Calculates body scale factors based on body type
    /// RacePropertiesExtensionCE determines any factors for size and can override normal sizegen if needed
    /// </summary>
    /// <param name="pawn">Which pawn to measure for</param>
    /// <returns>Width factor as First, height factor as second</returns>
    public static Vector2 GetCollisionBodyFactors(Pawn pawn)
    {
        if (pawn == null)
        {
            Log.Error("CE calling GetCollisionBodyHeightFactor with nullPawn");
            return new Vector2(1, 1);
        }

        Vector2 factors;
        if (Patches.GetCollisionBodyFactors(pawn, out factors))
        {
            return factors;
        }

        RacePropertiesExtensionCE props = pawn.def.GetModExtension<RacePropertiesExtensionCE>() ?? new RacePropertiesExtensionCE();
        if (props.overrideFactors == false)
        {
            factors = BoundsInjector.ForPawn(pawn);
            factors.x *= props.horiScale;
            factors.y *= props.vertScale;
        }
        else
        {
            factors = new Vector2(props.horiScale, props.vertScale);
        }

        if (pawn.GetPosture() != PawnPosture.Standing || pawn.Downed)
        {

            var shape = props.bodyShape ?? CE_BodyShapeDefOf.Invalid;

            if (shape == CE_BodyShapeDefOf.Invalid)
            {
                Log.ErrorOnce("CE returning BodyType Undefined for pawn " + pawn, 35000198 + pawn.GetHashCode());
            }

            factors.x *= shape.widthLaying / shape.width;
            factors.y *= shape.heightLaying / shape.height;
            if (pawn.Downed)
            {
                factors.y *= shape.heightLaying;
            }
        }

        return factors;
    }

    /// <summary>
    /// Determines whether a pawn should be currently crouching down or not
    /// </summary>
    /// <returns>True for humanlike pawns currently doing a job during which they should be crouching down</returns>
    public static bool IsCrouching(this Pawn pawn)
    {
        return pawn.RaceProps.Humanlike && !pawn.Downed && (pawn.CurJob?.def.GetModExtension<JobDefExtensionCE>()?.isCrouchJob ?? false);
    }

    public static bool IsPlant(this Thing thing)
    {
        return thing.def.category == ThingCategory.Plant;
    }

    public static float MaxProjectileRange(float shotHeight, float shotSpeed, float shotAngle, float gravityPerWidth)
    {
        //Fragment at 0f height early opt-out
        if (shotHeight < 0.001f)
        {
            return (Mathf.Pow(shotSpeed, 2f) / gravityPerWidth) * Mathf.Sin(2f * shotAngle);
        }
        return ((shotSpeed * Mathf.Cos(shotAngle)) / gravityPerWidth) * (shotSpeed * Mathf.Sin(shotAngle) + Mathf.Sqrt(Mathf.Pow(shotSpeed * Mathf.Sin(shotAngle), 2f) + 2f * gravityPerWidth * shotHeight));
    }

    #endregion Physics

    #region Inventory

    public static void TryUpdateInventory(Pawn pawn)
    {
        if (pawn != null)
        {
            CompInventory comp = pawn.TryGetComp<CompInventory>();
            if (comp != null)
            {
                comp.UpdateInventory();
            }
        }
    }

    public static void TryUpdateInventory(ThingOwner owner)
    {
        Pawn pawn = owner?.Owner?.ParentHolder as Pawn;
        if (pawn != null)
        {
            TryUpdateInventory(pawn);
        }
    }

    /// <summary>
    /// Get all weapons a pawn has.
    /// </summary>
    /// <param name="pawn">Pawn</param>
    /// <param name="weapons">Weapons</param>
    /// <param name="rebuild">(Slow) wether to rebuild the cache</param>
    /// <returns>If this pawn has a CompInventory or not</returns>
    public static bool TryGetAllWeaponsInInventory(this Pawn_InventoryTracker inventoryTracker, out IEnumerable<ThingWithComps> weapons, Func<ThingWithComps, bool> predicate = null, bool rebuildInvetory = false)
    {
        Pawn pawn = inventoryTracker.pawn;
        weapons = null;
        CompInventory compInventory = pawn.TryGetComp<CompInventory>();
        // check is this pawn has a CompInventory
        if (compInventory == null)
        {
            return false;
        }
        if (rebuildInvetory)
        {
            compInventory.UpdateInventory();
        }
        // Add all weapons in the inventory
        weapons = (predicate == null ? compInventory.weapons : compInventory.weapons.Where(w => predicate.Invoke(w)));
        return true;
    }

    #endregion

    #region Lighting

    /// <summary>
    /// Used to get the lighting penalty multiplier for a given range
    /// </summary>
    /// <returns></returns>
    public static float LightingRangeMultiplier(float range)
    {
        return lightingCurve.Evaluate(range);
    }

    private static Map[] _mapsLighting = new Map[20];
    private static LightingTracker[] _lightingTrackers = new LightingTracker[20];

    public static LightingTracker GetLightingTracker(this Map map)
    {
        int index = map?.Index ?? -1;
        if (index < 0)
        {
            return null;
        }
        if (index >= _mapsLighting.Length)
        {
            int expandedLength = Mathf.Max(_mapsLighting.Length * 2, index + 1);
            Map[] maps = new Map[expandedLength];
            LightingTracker[] trackers = new LightingTracker[expandedLength];
            Array.Copy(_mapsLighting, maps, _mapsLighting.Length);
            Array.Copy(_lightingTrackers, trackers, _lightingTrackers.Length);
            _mapsLighting = maps;
            _lightingTrackers = trackers;
        }
        if (_mapsLighting[index] == map)
        {
            return _lightingTrackers[index];
        }
        return _lightingTrackers[index] = (_mapsLighting[index] = map).GetComponent<LightingTracker>();
    }

    private static Map[] _mapsDanger = new Map[20];
    private static DangerTracker[] _DangerTrackers = new DangerTracker[20];

    public static DangerTracker GetDangerTracker(this Map map)
    {
        int index = map?.Index ?? -1;
        if (index < 0)
        {
            return null;
        }
        if (index >= _mapsDanger.Length)
        {
            int expandedLength = Mathf.Max(_mapsDanger.Length * 2, index + 1);
            Map[] maps = new Map[expandedLength];
            DangerTracker[] trackers = new DangerTracker[expandedLength];
            Array.Copy(_mapsDanger, maps, _mapsDanger.Length);
            Array.Copy(_DangerTrackers, trackers, _DangerTrackers.Length);
            _mapsDanger = maps;
            _DangerTrackers = trackers;
        }
        if (_mapsDanger[index] == map)
        {
            return _DangerTrackers[index];
        }
        return _DangerTrackers[index] = (_mapsDanger[index] = map).GetComponent<DangerTracker>();
    }

    #endregion

    #region Initialization

    private static readonly SimpleCurve lightingCurve = new SimpleCurve();

    static CE_Utility()
    {
        lightingCurve.Add(05.00f, 0.05f);
        lightingCurve.Add(10.00f, 0.15f);
        lightingCurve.Add(22.00f, 0.475f);
        lightingCurve.Add(35.00f, 1.00f);
        lightingCurve.Add(60.00f, 1.20f);
        lightingCurve.Add(90.00f, 2.00f);
    }

    #endregion

    public static float DistanceToSegment(this Vector3 point, Vector3 lineStart, Vector3 lineEnd, out Vector3 closest)
    {
        float dx = lineEnd.x - lineStart.x;
        float dz = lineEnd.z - lineStart.z;
        if ((dx == 0) && (dz == 0))
        {
            closest = lineStart;
            dx = point.x - lineStart.x;
            dz = point.z - lineStart.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
        float t = ((point.x - lineStart.x) * dx + (point.z - lineStart.z) * dz) / (dx * dx + dz * dz);
        if (t < 0)
        {
            closest = new Vector3(lineStart.x, 0, lineStart.z);
            dx = point.x - lineStart.x;
            dz = point.z - lineStart.z;
        }
        else if (t > 1)
        {
            closest = new Vector3(lineEnd.x, 0, lineEnd.z);
            dx = point.x - lineEnd.x;
            dz = point.z - lineEnd.z;
        }
        else
        {
            closest = new Vector3(lineStart.x + t * dx, 0, lineStart.z + t * dz);
            dx = point.x - closest.x;
            dz = point.z - closest.z;
        }
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>
    /// Finds intersection point for two segments
    /// </summary>
    /// <param name="A">First point of first segment</param>
    /// <param name="B">Second point of first segment</param>
    /// <param name="C">First point of second segment</param>
    /// <param name="D">Second point of second segment</param>
    /// <param name="result">Intersection point or <see cref="Vector2.negativeInfinity"/></param>
    /// <returns>True if intersects, false if not</returns>
    public static bool TryFindIntersectionPoint(Vector2 A, Vector2 B, Vector2 C, Vector2 D, out Vector2 result)
    {
        float x1 = A.x, y1 = A.y, x2 = B.x, y2 = B.y, x3 = C.x, y3 = C.y, x4 = D.x, y4 = D.y;
        var det = ((x4 - x3) * (y2 - y1) - (y4 - y3) * (x2 - x1));
        if (Mathf.Abs(det) < 0.0000001f)
        {
            result = Vector2.negativeInfinity;
            return false;
        }
        var alpha = ((x4 - x3) * (y3 - y1) - (y4 - y3) * (x3 - x1)) / det;
        var beta = ((x2 - x1) * (y3 - y1) - (y2 - y1) * (x3 - x1)) / det;
        if (alpha < 0.0f || alpha > 1.0f || beta < 0.0f || beta > 1.0f)
        {
            result = Vector2.negativeInfinity;
            return false;
        }
        result = new Vector2(x1 + alpha * (x2 - x1), y1 + alpha * (y2 - y1));
        return true;
    }

    public static Vector3 ToVec3Gridified(this Vector3 originalVec3)
    {
        Vector2 tempVec2 = new Vector2(originalVec3.normalized.x, originalVec3.normalized.z);
        float factor = Math.Max(Mathf.Abs(tempVec2.x), Mathf.Abs(tempVec2.y));
        // If factor <= 0.6f, something has definitely gone wrong (or the vector is a zero vector);
        if (factor <= 0.6f)
        {
            return originalVec3;
        }
        //Log.Warning("ToVec3Gridified " + (new Vector3(originalVec3.x / highestNormalCoord, originalVec3.y, originalVec3.z / highestNormalCoord)).ToString());
        return new Vector3(originalVec3.x / factor, originalVec3.y, originalVec3.z / factor);
    }

    public static object LaunchProjectileCE(ThingDef projectileDef,
                                            Vector2 origin,
                                            LocalTargetInfo target,
                                            Thing shooter,
                                            float shotAngle,
                                            float shotRotation,
                                            float shotHeight,
                                            float shotSpeed)
    {
        projectileDef = projectileDef.GetProjectile();
        ProjectileCE projectile = (ProjectileCE)ThingMaker.MakeThing(projectileDef);
        GenSpawn.Spawn(projectile, shooter.Position, shooter.Map);

        projectile.ExactPosition = origin;
        projectile.canTargetSelf = false;
        projectile.minCollisionDistance = 1;
        projectile.intendedTarget = target;
        projectile.mount = null;
        projectile.AccuracyFactor = 1;


        projectile.Launch(
            shooter,
            origin,
            shotAngle,
            shotRotation,
            shotHeight,
            shotSpeed,
            shooter);
        return projectile;
    }

    public static ThingDef GetProjectile(this ThingDef thingDef)
    {
        if (thingDef.projectile != null)
        {
            return thingDef;
        }
        if (thingDef is AmmoDef ammoDef)
        {
            ThingDef user;
            if ((user = ammoDef.Users.FirstOrFallback()) != null)
            {
                CompProperties_AmmoUser props = user.GetCompProperties<CompProperties_AmmoUser>();
                AmmoSetDef asd = props.ammoSet;
                AmmoLink ammoLink;
                if ((ammoLink = asd.ammoTypes.FirstOrFallback()) != null)
                {
                    return ammoLink.projectile;
                }
            }
            else
            {
                return ammoDef.detonateProjectile;
            }
        }
        return thingDef;
    }

    public static void DamageOutsideSquishy(DamageWorker_AddInjury __instance, DamageInfo dinfo, Pawn pawn, float totalDamage, DamageWorker.DamageResult result, float lastHitPartHealth)
    {
        var hitPart = dinfo.HitPart;

        if (hitPart.depth != BodyPartDepth.Outside
                || dinfo.Def == DamageDefOf.SurgicalCut
                || dinfo.Def == DamageDefOf.ExecutionCut
                || !hitPart.def.tags.Contains(CE_BodyPartTagDefOf.OutsideSquishy))
        {
            return;
        }

        var parent = hitPart.parent;
        if (parent == null)
        {
            return;
        }

        float hitPartHealth = lastHitPartHealth;
        if (hitPartHealth > totalDamage)
        {
            return;
        }

        dinfo.SetHitPart(parent);
        float parentPartHealth = pawn.health.hediffSet.GetPartHealth(parent);
        if (parentPartHealth <= 0f || parent.coverageAbs <= 0f)
        {
            return;
        }

        Hediff_Injury hediff_Injury = (Hediff_Injury)HediffMaker.MakeHediff(HealthUtility.GetHediffDefFromDamage(dinfo.Def, pawn, parent), pawn);
        hediff_Injury.Part = parent;
        hediff_Injury.sourceDef = dinfo.Weapon;
        hediff_Injury.sourceBodyPartGroup = dinfo.WeaponBodyPartGroup;
        hediff_Injury.Severity = totalDamage - (hitPartHealth * hitPartHealth / totalDamage);
        if (hediff_Injury.Severity <= 0f)
        {
            hediff_Injury.Severity = 1f;
        }
        __instance.FinalizeAndAddInjury(pawn, hediff_Injury, dinfo, result);
    }

    private static readonly List<PawnKindDef> _validPawnKinds = new List<PawnKindDef>();

    public static Pawn GetRandomWorldPawn(this Faction faction, bool capableOfCombat = true)
    {
        Pawn pawn = Find.World.worldPawns.AllPawnsAlive.Where(p => p.Faction == faction && (!capableOfCombat || p.kindDef.isFighter || p.kindDef.isGoodBreacher)).RandomElementWithFallback();
        if (pawn != null)
        {
            return pawn;
        }
        Log.Warning($"CE: Couldn't find world pawns for faction {faction}. CE had to create a new one..");
        _validPawnKinds.Clear();
        foreach (PawnGroupMaker group in capableOfCombat ? faction.def.pawnGroupMakers.Where(x => x.kindDef == PawnGroupKindDefOf.Combat) : faction.def.pawnGroupMakers)
        {
            foreach (PawnGenOption option in group.options)
            {
                _validPawnKinds.Add(option.kind);
            }
        }
        if (faction.def.fixedLeaderKinds != null)
        {
            _validPawnKinds.AddRange(faction.def.fixedLeaderKinds);
        }
        if (_validPawnKinds.TryRandomElement(out var result))
        {
            PawnGenerationRequest request = new PawnGenerationRequest(result, faction, PawnGenerationContext.NonPlayer, -1, faction.def.leaderForceGenerateNewPawn);
            Gender gender = faction.ideos.PrimaryIdeo.SupremeGender;
            if (gender != 0)
            {
                request.FixedGender = gender;
            }
            pawn = PawnGenerator.GeneratePawn(request);
            if (pawn.RaceProps.IsFlesh)
            {
                pawn.relations.everSeenByPlayer = true;
            }
            if (!Find.WorldPawns.Contains(pawn))
            {
                Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
            }
        }
        return pawn;
    }

    /// <summary>
    /// Calculates the shot angle necessary to reach <i>range</i> with a projectile of speed <i>velocity</i> at a height difference of <i>heightDifference</i>, returning either the upper or lower arc in radians. Does not take into account air resistance.
    /// </summary>
    /// <param name="velocity">Projectile velocity in cells per second.</param>
    /// <param name="range">Cells between shooter and target.</param>
    /// <param name="heightDifference">Difference between initial shot height and target height in vertical cells.</param>
    /// <param name="flyOverhead">Whether to take the lower (False) or upper (True) arc angle.</param>
    /// <returns>Arc angle in radians off the ground.</returns>
    public static float GetShotAngle(float velocity, float range, float heightDifference, bool flyOverhead, float gravity)
    {
        float squareRootCheck = Mathf.Sqrt(Mathf.Pow(velocity, 4f) - gravity * (gravity * Mathf.Pow(range, 2f) + 2f * heightDifference * Mathf.Pow(velocity, 2f)));
        if (float.IsNaN(squareRootCheck))
        {
            //Target is too far to hit with given velocity/range/gravity params
            //set firing angle for maximum distance
            Log.Warning("[CE] Tried to fire projectile to unreachable target cell, truncating to maximum distance.");
            return 45.0f * Mathf.Deg2Rad;
        }
        return Mathf.Atan((Mathf.Pow(velocity, 2f) + (flyOverhead ? 1f : -1f) * squareRootCheck) / (gravity * range));
    }

    /// <summary>
    /// Old LaunchProjectileCE overload for backwards compatibility
    /// </summary>
    [Obsolete("Use LaunchProjectileCE_New with an explicit effectiveRange; this overload is retained for backwards compatibility.", false)]
    public static object LaunchProjectileCE(ThingDef projectileDef,
                                            ThingDef _ammoDef,
                                            Def _ammosetDef,
                                            Vector2 origin,
                                            LocalTargetInfo target,
                                            Pawn launcher,
                                            float shotAngle,
                                            float shotRotation,
                                            float shotHeight,
                                            float shotSpeed)
    {
        // forward to LaunchProjectileCE_New
        return LaunchProjectileCE_New(projectileDef, _ammoDef, _ammosetDef, origin, target, launcher,
            shotAngle, shotRotation, shotHeight, shotSpeed, 1000f);
    }

    /// <summary>
    /// Range-aware variant of LaunchProjectileCE. effectiveRange is the weapon/turret's effective
    /// range, forwarded to ProjectileCE.RayCast.
    /// </summary>
    public static object LaunchProjectileCE_New(ThingDef projectileDef,
                                            ThingDef _ammoDef,
                                            Def _ammosetDef,
                                            Vector2 origin,
                                            LocalTargetInfo target,
                                            Pawn launcher,
                                            float shotAngle,
                                            float shotRotation,
                                            float shotHeight,
                                            float shotSpeed,
                                            float effectiveRange)
    {
        if (_ammoDef is AmmoDef ammoDef && _ammosetDef is AmmoSetDef ammosetDef)
        {
            foreach (var al in ammosetDef.ammoTypes)
            {
                if (al.ammo == ammoDef)
                {
                    projectileDef = al.projectile;
                    break;
                }
            }
        }
        else
        {
            projectileDef = projectileDef.GetProjectile();
        }
        var p = ThingMaker.MakeThing(projectileDef);
        ProjectileCE projectile = (ProjectileCE)p;
        GenSpawn.Spawn(projectile, launcher.Position, launcher.Map);
        projectile.ExactPosition = origin;
        projectile.canTargetSelf = false;
        projectile.minCollisionDistance = 1;
        projectile.intendedTarget = target;
        projectile.mount = null;
        projectile.AccuracyFactor = 1;

        var charges = launcher.TryGetComp<CompCharges>();
        if (charges?.GetChargeBracket((target.Cell - launcher.Position).LengthHorizontal, shotHeight, projectile.Props.GravityPerWidth,
                out var bracket) ?? false)
        {
            shotSpeed = bracket.x;
        }

        ProjectilePropertiesCE pprop = projectileDef.projectile as ProjectilePropertiesCE;
        bool instant = false;
        float spreadDegrees = 0;
        float aperatureSize = 0.03f;
        if (pprop != null)
        {
            instant = pprop.isInstant;
        }
        if (instant)
        {
            projectile.RayCast(
                launcher,
                null,
                origin,
                shotAngle,
                shotRotation,
                shotHeight,
                shotSpeed,
                spreadDegrees,
                aperatureSize,
                launcher,
                effectiveRange: effectiveRange);
        }
        else
        {
            projectile.Launch(
                launcher,
                origin,
                shotAngle,
                shotRotation,
                shotHeight,
                shotSpeed,
                launcher);
        }
        return projectile;
    }

    public static FactionStrengthTracker GetStrengthTracker(this Faction faction) => Find.World.GetComponent<WorldStrengthTracker>().GetFactionTracker(faction);

    internal static IEnumerable<Thing> ContainedThings(this IThingHolder thingHolder)
    {
        if (thingHolder == null)
        {
            yield break;
        }
        var heldThings = thingHolder.GetDirectlyHeldThings();
        if (heldThings != null)
        {
            foreach (var thing in heldThings)
            {
                if (thing is IThingHolder childThingHolder && (thing is Skyfaller || thing is IActiveTransporter))
                {
                    foreach (var childThing in ContainedThings(childThingHolder))
                    {
                        yield return childThing;
                    }
                    if (thing is IActiveTransporter dropPod)
                    {
                        foreach (var childThing in ContainedThings(dropPod.Contents))
                        {
                            yield return childThing;
                        }
                    }
                }
                else if (thing != null)
                {
                    yield return thing;
                }
            }
        }
    }
    internal static T ElementAtOrLast<T>(this IEnumerable<T> enumerable, int index)
    {
        var source = enumerable.GetEnumerator();
        T current = source.Current;
        for (int i = 0; i < index; i++)
        {
            if (!source.MoveNext())
            {
                break;
            }
            current = source.Current;
        }
        return current;
    }

    internal static List<Tool> GetThingDefTools(ThingDef thingDef)
    {
        List<Tool> tools = new List<Tool>();
        if (thingDef.isTechHediff)
        {
            tools = GetTechHediffTools(thingDef);
        }
        else if (thingDef.IsWeapon || thingDef.category == ThingCategory.Pawn)
        {
            tools = thingDef.tools?.ToList();
        }

        return tools;
    }

    public static float CalculateAbsorbedDamage(ProjectileCE projectile)
    {
        float damageAmount = projectile.DamageAmount;
        ProjectilePropertiesCE projectileProperties = projectile.Props;
        if (projectileProperties == null)
        {
            return damageAmount;
        }
        float secondaryShieldDamageAmount = 0f;
        List<SecondaryDamage> secondaryDamageProperties = projectileProperties?.secondaryDamage;
        DamageDefExtensionCE damDefCE = projectileProperties.damageDef.GetModExtension<DamageDefExtensionCE>();
        var shieldDamageMultiplier = projectile.ShieldDamageMultiplier;
        if (damDefCE != null && damDefCE.shieldDamageMultiplier > projectile.ShieldDamageMultiplier)
        {
            shieldDamageMultiplier = damDefCE.shieldDamageMultiplier;
        }

        if (!secondaryDamageProperties.NullOrEmpty())
        {
            foreach (SecondaryDamage secondaryDamageInfo in secondaryDamageProperties)
            {
                var secondaryDamageModExt = secondaryDamageInfo.def.GetModExtension<DamageDefExtensionCE>();
                if ((secondaryDamageInfo.def.harmsHealth || (secondaryDamageModExt?.secondaryDamageShieldOverride ?? false)) && Rand.Chance(secondaryDamageInfo.chance))
                {
                    var secondaryDamageMultiplierValue = secondaryDamageInfo.shieldDamageMultiplier;
                    if (secondaryDamageModExt != null && secondaryDamageModExt.shieldDamageMultiplier != secondaryDamageMultiplierValue)
                    {
                        secondaryDamageMultiplierValue = secondaryDamageModExt.shieldDamageMultiplier;
                    }
                    secondaryShieldDamageAmount += (secondaryDamageInfo.amount * secondaryDamageMultiplierValue);

                }
            }
        }
        float shieldDamage = damageAmount * shieldDamageMultiplier;
        int totalShieldDamage = Mathf.FloorToInt(shieldDamage + secondaryShieldDamageAmount);
        if (Rand.Value > shieldDamage - damageAmount)
        {
            totalShieldDamage++;
        }
        return totalShieldDamage;
    }

    internal static List<Tool> GetTechHediffTools(ThingDef thingDef)
    {
        List<Tool> techHediffTools = new List<Tool>();
        List<RecipeDef> allDefsListForReading = DefDatabase<RecipeDef>.AllDefsListForReading;
        for (int i = 0; i < allDefsListForReading.Count; i++)
        {
            if (allDefsListForReading[i].IsIngredient(thingDef))
            {
                HediffDef hediffDef = allDefsListForReading[i].addsHediff;
                HediffCompProperties_VerbGiver hediffCompProperties_VerbGiver = hediffDef?.comps?.FirstOrDefault(x => x is HediffCompProperties_VerbGiver) as HediffCompProperties_VerbGiver;
                if (hediffCompProperties_VerbGiver != null && !hediffCompProperties_VerbGiver.tools.NullOrEmpty() && hediffCompProperties_VerbGiver.tools.All(t => t is ToolCE))
                {
                    techHediffTools = hediffCompProperties_VerbGiver.tools.ToList();
                }
            }
        }
        return techHediffTools;
    }
}
