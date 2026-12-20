using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 10: 플레이어와 적대이면서 서로도 적대인 두 세력의 게임 기본 습격을 포인트 절반씩 2회 발생시킵니다.
    // 교전 전용 AI는 없고, 두 세력이 마주치면 싸우는 것은 게임 기본 룰에 맡깁니다.
    // 조건에 맞는 쌍이 없으면 게임 기본 습격 1회(전체 포인트)로 대신합니다.
    public class IncidentWorker_RaidTwoFactions : IncidentWorker_FrontierRaid
    {
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            IncidentDef raidDef = IncidentDefOf.RaidEnemy;
            IncidentWorker_RaidEnemy raidWorker = (IncidentWorker_RaidEnemy)raidDef.Worker;
            float points = parms.points > 0f ? parms.points : StorytellerUtility.DefaultThreatPointsNow(parms.target);

            if (!TryFindHostilePair(parms, raidWorker, out Faction first, out Faction second))
            {
                IncidentParms fallback = MakeRaidParms(parms, points, null);
                return raidWorker.TryExecute(fallback);
            }

            bool firstOk = raidWorker.TryExecute(MakeRaidParms(parms, points / 2f, first));
            bool secondOk = raidWorker.TryExecute(MakeRaidParms(parms, points / 2f, second));
            if (firstOk && secondOk)
            {
                Messages.Message(def.LabelCap + ": " + first.Name + " / " + second.Name, MessageTypeDefOf.ThreatBig, false);
            }

            return firstOk || secondOk;
        }

        private static bool TryFindHostilePair(IncidentParms parms, IncidentWorker_RaidEnemy raidWorker, out Faction first, out Faction second)
        {
            List<Faction> candidates = Find.FactionManager.AllFactions
                .Where(f => f.HostileTo(Faction.OfPlayer) && raidWorker.FactionCanBeGroupSource(f, parms, false))
                .ToList();

            List<(Faction, Faction)> pairs = new List<(Faction, Faction)>();
            for (int i = 0; i < candidates.Count; i++)
            {
                for (int j = i + 1; j < candidates.Count; j++)
                {
                    if (candidates[i].HostileTo(candidates[j]))
                    {
                        pairs.Add((candidates[i], candidates[j]));
                    }
                }
            }

            if (pairs.TryRandomElement(out (Faction, Faction) pair))
            {
                first = pair.Item1;
                second = pair.Item2;
                return true;
            }

            first = null;
            second = null;
            return false;
        }

        private static IncidentParms MakeRaidParms(IncidentParms source, float points, Faction faction)
        {
            return new IncidentParms
            {
                target = source.target,
                points = points,
                faction = faction,
                forced = true
            };
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
        }
    }
}
