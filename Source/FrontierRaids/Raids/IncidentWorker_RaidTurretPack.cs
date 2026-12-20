using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace FrontierRaids
{
    // 습격 5: 습격 폰의 5%(최대 20명)가 포탑 배낭을 입고 등장하고, 공격당하면 근처에 포탑을 설치합니다. (Anomaly 필요)
    public class IncidentWorker_RaidTurretPack : IncidentWorker_FrontierRaid
    {
        // 2026-12-20 사용자 결정: 습격 폰 수의 5%, 최대 20명 (최소 1명은 해석).
        private const float WearerFraction = 0.05f;
        private const int MaxPackWearers = 20;

        // 배낭은 인간형만 입을 수 있어 인간형 세력만 습격 세력으로 고릅니다.
        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate)
        {
            return base.FactionCanBeGroupSource(f, parms, desperate) && f.def.humanlikeFaction;
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            ThingDef packDef = DefDatabase<ThingDef>.GetNamedSilentFail("Apparel_PackTurret");
            if (packDef == null)
            {
                return;
            }

            int count = Mathf.Clamp(Mathf.RoundToInt(pawns.Count * WearerFraction), 1, MaxPackWearers);
            List<Pawn> wearers = pawns
                .Where(p => !p.Dead && p.RaceProps.Humanlike && p.apparel != null && packDef.apparel.PawnCanWear(p))
                .InRandomOrder()
                .Take(count)
                .ToList();

            foreach (Pawn pawn in wearers)
            {
                Apparel pack = (Apparel)ThingMaker.MakeThing(packDef);
                pawn.apparel.Wear(pack, dropReplacedApparel: false);
                FrontierRaidUtility.RaidComp(map).AddTask(new RaidPawnTask_DeployTurretPack
                {
                    pawn = pawn,
                    pack = pack
                });
            }
        }
    }
}
