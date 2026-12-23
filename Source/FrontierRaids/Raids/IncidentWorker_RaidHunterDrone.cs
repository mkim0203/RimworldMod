using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 19: 습격 폰의 5%(최소 1명, 최대 20명)가 추적 드론 배낭을 입고 등장하고, 교전이 시작되면 드론을 풉니다. (Odyssey 필요)
    public class IncidentWorker_RaidHunterDrone : IncidentWorker_FrontierRaid
    {
        private const float WearerFraction = 0.05f;
        private const int MaxPackWearers = 20;

        // 배낭은 인간형만 입을 수 있어 인간형 세력만 습격 세력으로 고릅니다.
        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate)
        {
            return base.FactionCanBeGroupSource(f, parms, desperate) && f.def.humanlikeFaction;
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            ThingDef packDef = DefDatabase<ThingDef>.GetNamedSilentFail("Apparel_PackHunter");
            if (packDef == null)
            {
                return;
            }

            int count = FrontierRaidUtility.CountByFraction(pawns.Count, WearerFraction, MaxPackWearers);
            List<Pawn> wearers = pawns
                .Where(p => !p.Dead && p.RaceProps.Humanlike && p.apparel != null && packDef.apparel.PawnCanWear(p))
                .InRandomOrder()
                .Take(count)
                .ToList();

            foreach (Pawn pawn in wearers)
            {
                Apparel pack = (Apparel)ThingMaker.MakeThing(packDef);
                pawn.apparel.Wear(pack, dropReplacedApparel: false);
                FrontierRaidUtility.RaidComp(map).AddTask(new RaidPawnTask_DeployHunterPack
                {
                    pawn = pawn,
                    pack = pack
                });
            }
        }
    }
}
