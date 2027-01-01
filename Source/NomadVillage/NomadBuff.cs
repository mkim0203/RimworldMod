using HarmonyLib;
using RimWorld;
using Verse;

namespace NomadVillage
{
    // 유목민의 조련 버프(NomadVillage_HerdBond, 수치는 Defs)와 가축의 젖·털 버프(NomadVillage_WellTended). 유목민 소속이 아니게 되면 사라집니다.
    public class Hediff_HerdBond : HediffWithComps
    {
        public override bool ShouldRemove => base.ShouldRemove || pawn.Faction?.def != NomadDefOf.NomadVillage_Faction;

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            pawn.skills?.DirtyAptitudes();
        }

        public override void PostRemoved()
        {
            base.PostRemoved();
            pawn.skills?.DirtyAptitudes();
        }

        public static void Ensure(Pawn pawn, HediffDef def)
        {
            if (!pawn.health.hediffSet.HasHediff(def))
            {
                pawn.health.AddHediff(def);
            }
        }
    }

    // 버프를 받은 가축은 젖과 털이 빨리 찹니다.
    [HarmonyPatch(typeof(PawnUtility), nameof(PawnUtility.BodyResourceGrowthSpeed))]
    public static class Patch_PawnUtility_BodyResourceGrowthSpeed
    {
        private const float SpeedFactor = 2f;

        public static void Postfix(Pawn pawn, ref float __result)
        {
            if (pawn.Faction?.def == NomadDefOf.NomadVillage_Faction && pawn.health.hediffSet.HasHediff(NomadDefOf.NomadVillage_WellTended))
            {
                __result *= SpeedFactor;
            }
        }
    }

    // 게임은 Anomaly가 켜져 있을 때만 건강 상태의 기술 보너스를 셉니다. 꺼져 있으면 여기서 더합니다.
    [HarmonyPatch(typeof(SkillRecord), nameof(SkillRecord.Aptitude), MethodType.Getter)]
    public static class Patch_SkillRecord_Aptitude
    {
        public static bool Prepare()
        {
            return !ModsConfig.AnomalyActive;
        }

        public static void Postfix(SkillRecord __instance, Pawn ___pawn, ref int __result)
        {
            if (__instance.def == SkillDefOf.Animals && ___pawn.Faction?.def == NomadDefOf.NomadVillage_Faction
                && ___pawn.health?.hediffSet?.HasHediff(NomadDefOf.NomadVillage_HerdBond) == true)
            {
                __result += NomadDefOf.NomadVillage_HerdBond.AptitudeFor(__instance.def);
            }
        }
    }
}