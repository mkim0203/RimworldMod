using System.Collections.Generic;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 7: 습격자 딱 1명이 등장 직후 정신 파동기를 사용한 뒤 일반 공격을 하고, 식인동물 습격이 1회 같이 발생합니다.
    public class IncidentWorker_RaidPsychicAnimalPulser : IncidentWorker_RaidArtifactUser
    {
        protected override string ArtifactDefName => "PsychicAnimalPulser";

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            base.ApplyRaidEffect(parms, map, pawns);

            IncidentDef manhunter = IncidentDefOf.ManhunterPack;
            IncidentParms manhunterParms = StorytellerUtility.DefaultParmsNow(manhunter.category, map);
            manhunterParms.forced = true;
            if (!manhunter.Worker.TryExecute(manhunterParms))
            {
                Log.Warning("[FrontierRaids] Manhunter pack for " + def.defName + " failed to fire.");
            }
        }
    }
}
