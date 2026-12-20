using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 7, 8 공통: 습격자 딱 1명이 등장 직후 일회용 아티팩트를 사용한 뒤 일반 공격을 합니다.
    public abstract class IncidentWorker_RaidArtifactUser : IncidentWorker_FrontierRaid
    {
        protected abstract string ArtifactDefName { get; }

        // 아티팩트는 살아있는(Flesh) 폰만 쓸 수 있어 인간형 세력만 습격 세력으로 고릅니다.
        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate)
        {
            return base.FactionCanBeGroupSource(f, parms, desperate) && f.def.humanlikeFaction;
        }

        // 혼자 오는 습격자라 공성·잠입 같은 전략 대신 바로 공격하는 전략으로 고정합니다.
        public override void ResolveRaidStrategy(IncidentParms parms, PawnGroupKindDef groupKind)
        {
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Patch_PawnGroupMakerUtility_GeneratePawns.limitToSingleHumanlike = true;
            try
            {
                return base.TryExecuteWorker(parms);
            }
            finally
            {
                Patch_PawnGroupMakerUtility_GeneratePawns.limitToSingleHumanlike = false;
            }
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            // 폰 생성은 끝났으므로, 이후 다른 사건에 1명 제한이 번지지 않게 바로 끕니다.
            Patch_PawnGroupMakerUtility_GeneratePawns.limitToSingleHumanlike = false;

            ThingDef artifactDef = DefDatabase<ThingDef>.GetNamedSilentFail(ArtifactDefName);
            Pawn user = pawns.Where(p => p.RaceProps.Humanlike && !p.Dead).RandomElementWithFallback();
            if (artifactDef != null && user != null)
            {
                FrontierRaidUtility.RaidComp(map).AddTask(new RaidPawnTask_UseArtifact
                {
                    pawn = user,
                    artifactDef = artifactDef
                });
            }
            else
            {
                Log.Warning("[FrontierRaids] " + def.defName + ": no artifact user (" + ArtifactDefName + ").");
            }
        }
    }
}
