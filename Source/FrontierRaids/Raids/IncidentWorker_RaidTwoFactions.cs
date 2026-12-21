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

            // 2026-12-21 게임 테스트: 포인트가 낮으면 절반 포인트로는 습격 전략·편성을 못 찾아 오류(No raid strategy found,
            // Entities has no usable PawnGroupMakers). 후보 세력을 "절반 포인트로 습격 가능"한 세력으로만 고르고,
            // 쌍이 없으면 9번과 같은 규칙으로 전체 포인트의 게임 기본 습격을 보냅니다.
            IncidentParms halfParms = MakeRaidParms(parms, points / 2f, null);
            if (!TryFindHostilePair(halfParms, raidWorker, out Faction first, out Faction second))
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
                .Where(f => f.HostileTo(Faction.OfPlayer) && CanRaidWithPoints(f, parms.points)
                    && raidWorker.FactionCanBeGroupSource(f, parms, false))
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

        // 일반 전투(Combat) 편성이 있고, 그 최소 편성 포인트를 주어진 포인트로 채울 수 있는 세력인지.
        // 최소 포인트는 parms 없이 구합니다(parms를 넘기면 낮은 포인트에서 float.MaxValue가 나올 수 있음, 9번 수정 참고).
        private static bool CanRaidWithPoints(Faction faction, float points)
        {
            if (faction.def.pawnGroupMakers.NullOrEmpty() || !faction.def.pawnGroupMakers.Any(m => m.kindDef == PawnGroupKindDefOf.Combat))
            {
                return false;
            }

            float min = faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null);
            return !float.IsNaN(min) && !float.IsInfinity(min) && min <= points;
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
