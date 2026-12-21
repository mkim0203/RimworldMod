using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 12: 습격 폰의 5%(최소 1명, 최대 10명)가 급속 재생(Anomaly RapidRegeneration)을 가지고 등장합니다. (Anomaly 필요)
    // 재생 한계량은 원래 게임 규칙 그대로: 깨어난 부자연 시체(UnnaturalCorpseTracker.TurnAwoken)와 같은
    // CombatPointsPerHpRegenCurve에 현재 위협 포인트(StorytellerUtility.DefaultThreatPointsNow)를 넣은 값(IL 확인).
    // 재생량이 남아 있는 동안 죽지 않는 원래 효과(preventsDeath)도 그대로 둡니다(2026-12-20 사용자 결정).
    // 선정 폰은 옷·머리카락을 선호색으로 염색합니다.
    public class IncidentWorker_RaidUnnaturalRegeneration : IncidentWorker_FrontierRaid
    {
        private const float SelectFraction = 0.05f;
        private const int MaxSelected = 10;

        private static readonly AccessTools.FieldRef<SimpleCurve> RegenCurve =
            AccessTools.StaticFieldRefAccess<SimpleCurve>(AccessTools.Field(typeof(UnnaturalCorpseTracker), "CombatPointsPerHpRegenCurve"));

        // 2026-12-21 사용자 결정: 게임 기본 세력 선택(가중치)은 같은 세력만 자주 나와서, 적대 인간형 세력 중 균등 랜덤으로 고릅니다.
        // 맞는 세력이 없으면 게임 기본 선택에 맡깁니다.
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (parms.faction == null)
            {
                parms.faction = FrontierRaidUtility.RandomHostileHumanlikeFaction(this, parms);
            }

            return base.TryExecuteWorker(parms);
        }

        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate)
        {
            return base.FactionCanBeGroupSource(f, parms, desperate) && f.def.humanlikeFaction;
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            HediffDef regenDef = DefDatabase<HediffDef>.GetNamedSilentFail("RapidRegeneration");
            if (regenDef == null)
            {
                return;
            }

            SimpleCurve curve = RegenCurve();
            float hpCapacity = curve != null ? curve.Evaluate(StorytellerUtility.DefaultThreatPointsNow(map)) : 0f;
            if (hpCapacity <= 0f)
            {
                Log.Warning("[FrontierRaids] Rapid regeneration curve not found; raid 12 effect skipped.");
                return;
            }

            int count = FrontierRaidUtility.CountByFraction(pawns.Count, SelectFraction, MaxSelected);
            List<Pawn> selected = pawns
                .Where(p => !p.Dead && p.RaceProps.Humanlike && p.health != null)
                .InRandomOrder()
                .Take(count)
                .ToList();

            foreach (Pawn pawn in selected)
            {
                if (pawn.health.AddHediff(regenDef) is Hediff_RapidRegeneration regen)
                {
                    regen.SetHpCapacity(hpCapacity);
                }

                GameComponent_RaidEffects.Record(pawn, RaidEffectKind.Hediff, regenDef);

                FrontierRaidUtility.DyeApparelFavoriteColor(pawn);
            }
        }
    }
}
