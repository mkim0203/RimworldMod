using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace FrontierRaids
{
    // 습격 14: 습격 폰의 10%(최소 1명, 최대 30명)가 화염 분사(FireSpew) 또는 산성 분사(AcidSpray) 유전자를 가지고 등장합니다. (Biotech 필요)
    // 2026-12-20 사용자 결정: 한 폰이 두 유전자를 함께 갖지 않게, 선정 폰을 절반씩 나눠 줌. 능력 사용은 게임 기본 AI 규칙(임프 부족과 같음).
    // [해석] 이미 둘 중 하나를 가진 폰(예: 임프의 화염 분사)은 그쪽으로 분류하고 다른 유전자는 주지 않음. 홀수면 남는 1명은 랜덤.
    // 염색: 화염 분사는 붉은색(Structure_Red), 산성 분사는 녹색(Structure_Green), 옷·머리카락.
    public class IncidentWorker_RaidInnerSpew : IncidentWorker_FrontierRaid
    {
        private const float SelectFraction = 0.10f;
        private const int MaxSelected = 30;

        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate)
        {
            return base.FactionCanBeGroupSource(f, parms, desperate) && f.def.humanlikeFaction;
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            GeneDef fire = DefDatabase<GeneDef>.GetNamedSilentFail("FireSpew");
            GeneDef acid = DefDatabase<GeneDef>.GetNamedSilentFail("AcidSpray");
            if (fire == null || acid == null)
            {
                return;
            }

            Color red = DefDatabase<ColorDef>.GetNamedSilentFail("Structure_Red")?.color ?? new Color(0.46f, 0.19f, 0.22f);
            Color green = DefDatabase<ColorDef>.GetNamedSilentFail("Structure_Green")?.color ?? new Color(0.35f, 0.41f, 0.24f);

            int count = FrontierRaidUtility.CountByFraction(pawns.Count, SelectFraction, MaxSelected);
            List<Pawn> selected = pawns
                .Where(p => !p.Dead && p.RaceProps.Humanlike && p.genes != null)
                .InRandomOrder()
                .Take(count)
                .ToList();

            // 이미 유전자를 가진 폰을 먼저 분류하고, 나머지는 두 쪽 인원이 비슷해지도록 나눕니다.
            List<Pawn> fireGroup = selected.Where(p => p.genes.HasActiveGene(fire)).ToList();
            List<Pawn> acidGroup = selected.Where(p => !p.genes.HasActiveGene(fire) && p.genes.HasActiveGene(acid)).ToList();
            foreach (Pawn pawn in selected.Except(fireGroup).Except(acidGroup))
            {
                bool toFire = fireGroup.Count < acidGroup.Count || (fireGroup.Count == acidGroup.Count && Rand.Bool);
                (toFire ? fireGroup : acidGroup).Add(pawn);
            }

            foreach (Pawn pawn in fireGroup)
            {
                if (!pawn.genes.HasActiveGene(fire))
                {
                    pawn.genes.AddGene(fire, true);
                    GameComponent_RaidEffects.Record(pawn, RaidEffectKind.Gene, fire);
                }

                FrontierRaidUtility.DyeApparelAndHair(pawn, red);
            }

            foreach (Pawn pawn in acidGroup)
            {
                if (!pawn.genes.HasActiveGene(acid))
                {
                    pawn.genes.AddGene(acid, true);
                    GameComponent_RaidEffects.Record(pawn, RaidEffectKind.Gene, acid);
                }

                FrontierRaidUtility.DyeApparelAndHair(pawn, green);
            }
        }
    }
}
