using HarmonyLib;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 2026-12-21 사용자 보고 오류 수정: 공성 로드(LordToil_Siege)가 기술(skills)·작업 설정이 없는 폰(동물, 메카노이드, 변이체 등)을
    // 건설 담당으로 고르면 SetAsBuilder와 JobGiver_Work에서 NullReferenceException이 납니다.
    // 게임 원본의 건설 담당 조건(CanBeBuilder)은 작업 유형 비활성만 보므로, 기술이 있는 인간형만 건설 담당이 되게 합니다.
    // 습격 17은 건설 인원을 100%로 올려서 이런 폰이 섞이면 더 잘 걸렸습니다. 일반 공성 습격에도 같은 문제가 있어 함께 막습니다.
    [HarmonyPatch(typeof(LordToil_Siege), "CanBeBuilder")]
    public static class Patch_LordToil_Siege_CanBeBuilder
    {
        public static void Postfix(Pawn p, ref bool __result)
        {
            if (__result && !Patch_LordToil_Siege_SetAsBuilder.CanBuild(p))
            {
                __result = false;
            }
        }
    }

    // 이미 건설 임무를 받은 폰(이전 세이브 등)이 조건에 맞지 않으면 건설 대신 방어 임무를 줍니다.
    [HarmonyPatch(typeof(LordToil_Siege), "SetAsBuilder")]
    public static class Patch_LordToil_Siege_SetAsBuilder
    {
        public static bool CanBuild(Pawn p)
        {
            return p != null && p.RaceProps.Humanlike && !p.IsMutant && p.skills != null && p.mindState != null;
        }

        public static bool Prefix(LordToil_Siege __instance, Pawn p)
        {
            if (CanBuild(p))
            {
                return true;
            }

            if (p?.mindState != null)
            {
                AccessTools.Method(typeof(LordToil_Siege), "SetAsDefender")?.Invoke(__instance, new object[] { p });
            }

            return false;
        }
    }
}
