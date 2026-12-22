using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 13: 일반 습격자의 5%(최소 1명, 최대 20명)를 임프 겸 생귀오파지로 바꿔치기합니다. 나머지 습격자는 그대로입니다. (Biotech 필요)
    // 2026-12-20 사용자 결정: 선정 폰은 임프 부족 폰처럼 임프 종족으로 바뀌면서 생귀오파지 유전자를 함께 가짐(한 폰이 둘 다).
    // → 원래 폰과 같은 폰 종류·세력으로 임프 제노타입 폰을 새로 만들고, 생귀오파지 제노타입의 유전자를 이종 유전자로 추가합니다.
    // 2026-12-22 사용자 결정: 종족 표시(이름·아이콘)는 생귀오파지. 유전자는 임프 + 생귀오파지 그대로.
    // 이 폰들만 옷·머리카락을 선호색으로 염색합니다.
    public class IncidentWorker_RaidSanguophageFury : IncidentWorker_FrontierRaid
    {
        private const float SelectFraction = 0.05f;
        private const int MaxSelected = 20;

        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate)
        {
            return base.FactionCanBeGroupSource(f, parms, desperate) && f.def.humanlikeFaction;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Patch_PawnGroupMakerUtility_GeneratePawns.SetSwap(SelectFraction, MaxSelected, MakeImpidSanguophage);
            try
            {
                return base.TryExecuteWorker(parms);
            }
            finally
            {
                Patch_PawnGroupMakerUtility_GeneratePawns.ClearSwap();
            }
        }

        private static XenotypeDef Impid => DefDatabase<XenotypeDef>.GetNamedSilentFail("Impid");
        private static XenotypeDef Sanguophage => DefDatabase<XenotypeDef>.GetNamedSilentFail("Sanguophage");

        private static Pawn MakeImpidSanguophage(Pawn original, Faction faction)
        {
            XenotypeDef impid = Impid;
            XenotypeDef sanguophage = Sanguophage;
            if (impid == null || sanguophage == null)
            {
                return null;
            }

            PawnGenerationRequest request = new PawnGenerationRequest(original.kindDef, faction, PawnGenerationContext.NonPlayer,
                forceGenerateNewPawn: true, allowDead: false, allowDowned: false, mustBeCapableOfViolence: true,
                forcedXenotype: impid);
            Pawn pawn = PawnGenerator.GeneratePawn(request);
            if (pawn?.genes == null)
            {
                return pawn;
            }

            foreach (GeneDef gene in sanguophage.genes)
            {
                if (!pawn.genes.HasActiveGene(gene))
                {
                    pawn.genes.AddGene(gene, true);
                    GameComponent_RaidEffects.Record(pawn, RaidEffectKind.Gene, gene);
                }
            }

            // 유전자는 건드리지 않고 표시 종족만 바꿉니다.
            GameComponent_RaidEffects.Record(pawn, RaidEffectKind.Xenotype, impid);
            pawn.genes.SetXenotypeDirect(sanguophage);

            return pawn;
        }

        // 바꿔치기된 폰: 표시 종족은 생귀오파지이고, 임프의 화염 분사를 생식 유전자로 가진 폰.
        private static bool IsImpidSanguophage(Pawn pawn)
        {
            XenotypeDef sanguophage = Sanguophage;
            return pawn.genes != null && sanguophage != null && pawn.genes.Xenotype == sanguophage
                && pawn.genes.Endogenes.Any(g => g.def.defName == "FireSpew");
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            Patch_PawnGroupMakerUtility_GeneratePawns.ClearSwap();
            foreach (Pawn pawn in pawns.Where(p => !p.Dead && IsImpidSanguophage(p)))
            {
                FrontierRaidUtility.DyeApparelFavoriteColor(pawn);
            }
        }
    }
}
