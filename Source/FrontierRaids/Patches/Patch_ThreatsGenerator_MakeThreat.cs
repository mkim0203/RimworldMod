using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 우주선 반응로 가동 중(코어 엔딩)과 왕족 승천 퀘스트(Royalty 엔딩)의 습격에도 모드 습격이 섞이게 합니다(2026-12-21).
    // 게임 원본: 반응로가 가동되면 맵에 Map_RaidBeacon 태그가 붙고, 이야기꾼의 일반 위협 주기(OnOffCycle)는 이 맵을 빼고,
    // 대신 StorytellerComp_ThreatsGenerator가 짧은 간격으로 습격을 냅니다. 이 생성기(ThreatsGenerator)는
    // 습격 종류를 RaidEnemy(와 MechCluster)로 고정해서 고르므로 모드 습격은 엔딩 동안 한 번도 뽑히지 않았습니다.
    // 왕족 승천 퀘스트(QuestNode_GenerateThreats)도 같은 생성기를 씁니다(게임 데이터에서 이 노드를 쓰는 퀘스트는 승천뿐).
    // 그래서 생성기가 RaidEnemy를 고르면 절반 확률로 켜져 있고 지금 발생 가능한 모드 습격 하나로 바꿉니다.
    // 절반은 "모드 습격 전체 빈도 합 ≈ 기본 습격"(COMMON.md 2026-12-20 결정)에 맞춘 값입니다 [해석].
    [HarmonyPatch(typeof(ThreatsGenerator), "MakeThreat")]
    public static class Patch_ThreatsGenerator_MakeThreat
    {
        private const float ReplaceChance = 0.5f;

        public static void Postfix(ref FiringIncident __result)
        {
            if (__result?.def != IncidentDefOf.RaidEnemy || __result.parms == null || !(__result.parms.target is Map))
            {
                return;
            }

            if (!Rand.Chance(ReplaceChance))
            {
                return;
            }

            IncidentParms parms = __result.parms;
            // 2026-12-21 사용자 결정: 습격 18(은 요구)은 엔딩 습격에 넣지 않음 → 엔딩 중 교체 대상에서도 뺌 [해석].
            if (FrontierRaidUtility.AllRaidDefs()
                // 습격 20(군락 여왕, 5일 뒤 공격)과 습격 21(중력부양선, 1일 이벤트)도 뺌 [해석].
                .Where(d => !(d.Worker is IncidentWorker_RaidExtortion) && !(d.Worker is IncidentWorker_RaidHiveQueen) && !(d.Worker is IncidentWorker_RaidGravship)
                    && FrontierRaidsMod.Settings.IsEnabled(d) && d.Worker.CanFireNow(parms))
                .TryRandomElement(out IncidentDef def))
            {
                __result.def = def;
            }
        }
    }
}
