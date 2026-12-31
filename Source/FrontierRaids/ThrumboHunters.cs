using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace FrontierRaids
{
    // 습격 26: 트럼보를 노리고 1일 뒤 들어오는 적대 세력.
    public static class ThrumboHunters
    {
        // true면 더 시도하지 않습니다. 들어올 자리나 세력이 없을 때만 false.
        public static bool TryArrive(Map map, Faction tribe, IntVec3 camp, float points)
        {
            IncidentParms parms = new IncidentParms { target = map, points = points };
            IncidentWorker_PawnsArrive worker = (IncidentWorker_PawnsArrive)DefDatabase<IncidentDef>.GetNamed("FrontierRaid_ThrumboTribe").Worker;
            Faction faction = FrontierRaidUtility.RandomHostileHumanlikeFaction(worker, parms);
            TraverseParms walk = TraverseParms.For(TraverseMode.PassDoors);
            if (faction == null
                || !RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, CellFinder.EdgeRoadChance_Hostile, false,
                    c => map.reachability.CanReach(c, camp, PathEndMode.Touch, walk)))
            {
                return false;
            }

            float least = faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null);
            List<Pawn> hunters = PawnGroupMakerUtility.GeneratePawns(new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                tile = map.Tile,
                faction = faction,
                points = Mathf.Max(points, least * 1.05f),
                raidStrategy = RaidStrategyDefOf.ImmediateAttack,
                generateFightersOnly = true
            }).ToList();
            if (hunters.Count == 0)
            {
                return false;
            }

            if (!faction.HostileTo(tribe))
            {
                faction.SetRelationDirect(tribe, FactionRelationKind.Hostile, false, null, null);
            }

            foreach (Pawn pawn in hunters)
            {
                GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(entry, map, 8), map);
            }

            LordMaker.MakeNewLord(faction, new LordJob_ThrumboHunters(tribe), map, hunters);
            Find.LetterStack.ReceiveLetter("FrontierRaids_ThrumboHuntersLabel".Translate(),
                "FrontierRaids_ThrumboHuntersText".Translate(faction.Name), LetterDefOf.ThreatBig, new LookTargets(hunters), faction);
            return true;
        }
    }

    // 트럼보 사냥 → 남은 트럼보가 없거나 1일이 지나면 떠남. 큰 피해를 입으면 게임 기본 규칙대로 도망갑니다.
    public class LordJob_ThrumboHunters : LordJob
    {
        private const string LeaveMemo = "FrontierRaids_ThrumboHuntersLeave";
        private const int GiveUpTicks = GenDate.TicksPerDay;

        private Faction tribe;

        public IEnumerable<Pawn> Prey => Map.mapPawns.SpawnedPawnsInFaction(tribe).Where(p => p.IsAnimal && !p.Dead && !p.Downed);

        public LordJob_ThrumboHunters()
        {
        }

        public LordJob_ThrumboHunters(Faction tribe)
        {
            this.tribe = tribe;
        }

        public bool InTribe(Thing thing)
        {
            return thing.Faction == tribe;
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_ThrumboHunt hunt = new LordToil_ThrumboHunt();
            graph.StartingToil = hunt;
            LordToil_ExitMapAndDefendSelf leave = new LordToil_ExitMapAndDefendSelf();
            graph.AddToil(leave);

            Transition done = new Transition(hunt, leave);
            done.AddTrigger(new Trigger_Memo(LeaveMemo));
            done.AddTrigger(new Trigger_TicksPassed(GiveUpTicks));
            done.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(done);
            return graph;
        }

        public override void LordJobTick()
        {
            if (Find.TickManager.TicksGame % 60 == 0 && lord.CurLordToil is LordToil_ThrumboHunt && !Prey.Any())
            {
                lord.ReceiveMemo(LeaveMemo);
            }
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref tribe, "tribe");
        }
    }

    public class LordToil_ThrumboHunt : LordToil
    {
        public override bool AllowSatisfyLongNeeds => false;

        public override void UpdateAllDuties()
        {
            DutyDef duty = DefDatabase<DutyDef>.GetNamed("FrontierRaids_HuntThrumbo");
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = new PawnDuty(duty);
            }
        }
    }

    // 트럼보와 부족민을 먼저 노립니다. 정착민과 포탑은 가까이 있거나 자기 편을 공격할 때만 상대합니다.
    public class JobGiver_ThrumboHunterFight : JobGiver_AIFightEnemies
    {
        private const float OthersRadius = 20f;

        protected override bool ExtraTargetValidator(Pawn pawn, Thing target)
        {
            if (!base.ExtraTargetValidator(pawn, target))
            {
                return false;
            }

            return !(pawn.GetLord()?.LordJob is LordJob_ThrumboHunters job) || job.InTribe(target)
                || target.Position.InHorDistOf(pawn.Position, OthersRadius) || Attacking(target, pawn.Faction);
        }

        private static bool Attacking(Thing target, Faction faction)
        {
            Thing aim = target is Pawn other ? (other.stances?.curStance as Stance_Busy)?.focusTarg.Thing
                : (target as Building_Turret)?.CurrentTarget.Thing;
            return aim != null && aim.Faction == faction;
        }
    }

    // 싸울 상대가 가까이 없으면 가장 가까운 트럼보에게 갑니다.
    public class JobGiver_ThrumboHunterAdvance : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (!(pawn.GetLord()?.LordJob is LordJob_ThrumboHunters job))
            {
                return null;
            }

            Pawn prey = job.Prey.OrderBy(p => p.Position.DistanceToSquared(pawn.Position))
                .FirstOrDefault(p => pawn.CanReach(p, PathEndMode.Touch, Danger.Deadly, true));
            if (prey == null)
            {
                return null;
            }

            Job go = JobMaker.MakeJob(JobDefOf.Goto, CellFinder.RandomClosewalkCellNear(prey.Position, pawn.Map, 3));
            go.locomotionUrgency = LocomotionUrgency.Jog;
            go.canBashDoors = true;
            go.expiryInterval = 240;
            go.checkOverrideOnExpire = true;
            go.collideWithPawns = true;
            return go;
        }
    }
}
