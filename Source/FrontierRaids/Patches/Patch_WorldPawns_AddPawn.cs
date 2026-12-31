using HarmonyLib;
using RimWorld.Planet;
using Verse;

namespace FrontierRaids
{
    // 습격 효과 정리(2026-12-21). 게임은 살아서 도망간 습격자를 월드 폰으로 보관했다가 다음 습격에 다시 데려옵니다.
    // 모드 설정 "도망간 습격자의 특수 효과 유지"(기본 켬)를 끄면, 월드로 갈 때 모드가 붙인 효과를 지웁니다
    // (GameComponent_RaidEffects.CleanIfNeeded). 켜져 있으면 아무것도 하지 않습니다.
    [HarmonyPatch(typeof(WorldPawns), "AddPawn")]
    public static class Patch_WorldPawns_AddPawn
    {
        public static void Prefix(Pawn p)
        {
            Hediff_BeerCourage.RemoveFrom(p); // 습격 27: 설정과 상관없이 맵을 떠나면 술기운 버프를 지움
            GameComponent_RaidEffects.CleanIfNeeded(p);
        }

        // 급속 재생(습격 12) 제거. 게임 원본에서 급속 재생은 깨어난 시체(변이체)만 가지므로 일반 폰에서만 지웁니다.
        public static bool RemoveRegeneration(Pawn p)
        {
            if (p == null || p.Dead || p.IsMutant || p.health?.hediffSet == null)
            {
                return false;
            }

            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("RapidRegeneration");
            Hediff regen = def != null ? p.health.hediffSet.GetFirstHediffOfDef(def) : null;
            if (regen == null)
            {
                return false;
            }

            p.health.RemoveHediff(regen);
            return true;
        }
    }
}
