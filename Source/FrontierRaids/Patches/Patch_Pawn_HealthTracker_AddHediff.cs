using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 패치 대상: Pawn_HealthTracker.AddHediff(Hediff, BodyPartRecord, DamageInfo?, DamageResult)
    // 이유 (2026-12-20 게임 테스트, 습격 12): 죽지 않는 상태(급속 재생 preventsDeath)를 가진 적 인간형이 쓰러지면,
    //   게임은 '쓰러지면 사망' 확률에 걸렸을 때 뇌에 '부위 없음'(MissingBodyPart)을 붙여 죽이려 함(CheckForStateChange, IL 확인).
    //   그래도 죽지 않으므로 다시 같은 처리를 하는데, 이번에는 뇌가 이미 없어 부위가 null인 '부위 없음'이 추가되고
    //   그 뒤로 매 틱 HealthTickInterval에서 NullReferenceException이 남.
    // → 부위가 null인 '부위 없음'은 추가하지 않습니다(이런 상태는 게임에 정상적으로 존재하지 않음).
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.AddHediff),
        new[] { typeof(Hediff), typeof(BodyPartRecord), typeof(DamageInfo?), typeof(DamageWorker.DamageResult) })]
    public static class Patch_Pawn_HealthTracker_AddHediff
    {
        public static bool Prefix(Hediff hediff, BodyPartRecord part)
        {
            return !(hediff is Hediff_MissingPart && part == null && hediff.Part == null);
        }

        // 이미 저장된 게임에 남아 있는, 부위가 null인 '부위 없음' 상태를 지웁니다. 지운 수를 돌려줍니다.
        public static int RemoveBrokenMissingParts(Pawn pawn)
        {
            List<Hediff> hediffs = pawn?.health?.hediffSet?.hediffs;
            if (hediffs == null)
            {
                return 0;
            }

            int removed = hediffs.RemoveAll(h => h == null || (h is Hediff_MissingPart && h.Part == null));
            if (removed > 0)
            {
                pawn.health.hediffSet.DirtyCache();
            }

            return removed;
        }
    }
}
