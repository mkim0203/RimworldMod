using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 4 크립조이너 습격자 보정.
    // 2026-12-20 게임 테스트: 크립조이너 형태 폰을 PawnGenerator로만 만들면 크립조이너 트래커의
    // downside 등이 비어 있어 Pawn_CreepJoinerTracker.CheckTriggersTickInterval에서 매 틱 NullReferenceException이 남.
    // 보정: (1) 장단점 Def를 유효한 값으로 채우고(장점은 '망자의 군주'), (2) 트래커를 비활성(duplicated=true)으로 둬서
    // 배신·이탈 같은 합류 이벤트용 효과가 적 습격자에게 일어나지 않게 함. 비활성이어도 외형(형태)은 유지됨.
    public static class CreepjoinerRaiderUtility
    {
        private static readonly FieldInfo DuplicatedField = AccessTools.Field(typeof(Pawn_CreepJoinerTracker), "duplicated");

        public static void Prepare(Pawn pawn)
        {
            Pawn_CreepJoinerTracker tracker = pawn?.creepjoiner;
            if (tracker == null)
            {
                return;
            }

            FillMissingDefs(tracker);
            DuplicatedField?.SetValue(tracker, true);
        }

        // 저장된 게임에 이미 있는, 장단점이 비어 있는 플레이어 외 크립조이너를 고칩니다.
        public static bool NeedsRepair(Pawn pawn)
        {
            return pawn?.creepjoiner != null && !pawn.IsColonist && pawn.Faction != Faction.OfPlayer
                && (pawn.creepjoiner.downside == null || pawn.creepjoiner.benefit == null
                    || pawn.creepjoiner.aggressive == null || pawn.creepjoiner.rejection == null);
        }

        private static void FillMissingDefs(Pawn_CreepJoinerTracker tracker)
        {
            CreepJoinerBenefitDef overlord = DefDatabase<CreepJoinerBenefitDef>.GetNamedSilentFail("ShamblerOverlord");
            tracker.benefit = tracker.benefit ?? overlord ?? DefDatabase<CreepJoinerBenefitDef>.AllDefs.RandomElementWithFallback();
            tracker.downside = tracker.downside ?? DefDatabase<CreepJoinerDownsideDef>.AllDefs.RandomElementWithFallback();
            tracker.aggressive = tracker.aggressive ?? DefDatabase<CreepJoinerAggressiveDef>.AllDefs.RandomElementWithFallback();
            tracker.rejection = tracker.rejection ?? DefDatabase<CreepJoinerRejectionDef>.AllDefs.RandomElementWithFallback();
        }
    }
}
