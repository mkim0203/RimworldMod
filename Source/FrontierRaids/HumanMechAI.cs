using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace FrontierRaids
{
    // 습격 23의 행동. 보스와 외부 세력 모두 도망가지 않으며, 단계 전환은 MapComponent_HumanMech이 합니다.
    public abstract class LordJob_HumanMechBase : LordJob
    {
        protected IntVec3 center;

        public override bool AddFleeToil => false;

        protected abstract string DutyDefName { get; }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            graph.StartingToil = new LordToil_HumanMechDuty(center, DutyDefName);
            return graph;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref center, "center");
        }
    }

    public class LordJob_HumanMech : LordJob_HumanMechBase
    {
        public LordJob_HumanMech()
        {
        }

        public LordJob_HumanMech(IntVec3 center)
        {
            this.center = center;
        }

        protected override string DutyDefName => "FrontierRaids_HumanMechFight";
    }

    public class LordJob_HumanMechHunters : LordJob_HumanMechBase
    {
        public LordJob_HumanMechHunters()
        {
        }

        public LordJob_HumanMechHunters(IntVec3 center)
        {
            this.center = center;
        }

        protected override string DutyDefName => "FrontierRaids_HuntHumanMech";
    }

    public class LordToil_HumanMechDuty : LordToil
    {
        private readonly IntVec3 center;
        private readonly string dutyDefName;

        public LordToil_HumanMechDuty(IntVec3 center, string dutyDefName)
        {
            this.center = center;
            this.dutyDefName = dutyDefName;
        }

        public override IntVec3 FlagLoc => center;
        public override bool AllowSatisfyLongNeeds => false;

        public override void UpdateAllDuties()
        {
            DutyDef duty = DefDatabase<DutyDef>.GetNamed(dutyDefName);
            foreach (Pawn p in lord.ownedPawns)
            {
                p.mindState.duty = new PawnDuty(duty, center);
            }
        }
    }

    // 보스: 잠듦·과부하면 가만히, 공격 중이면 순간이동 > 기술 > 거리 유지 순서.
    public class JobGiver_HumanMech : ThinkNode_JobGiver
    {
        private const float TooClose = 5.9f;
        private const float AbilityRange = 24.9f; // 세 공격 기술의 사거리
        private const float IdealDistance = 14f;
        private const float SkipSearchRadius = 19.9f;
        private const float SkipMinDistance = 10f;
        private const float BoltMinDistance = 4f; // 폭발탄(반경 2.49)에 스스로 휘말리지 않게

        protected override Job TryGiveJob(Pawn pawn)
        {
            MapComponent_HumanMech comp = pawn.Map?.GetComponent<MapComponent_HumanMech>();
            if (comp == null || comp.Boss != pawn || comp.Phase != HumanMechPhase.Assault)
            {
                return Hold(120);
            }

            List<Thing> targets = Targets(pawn, comp.Anchor);
            if (targets.Count == 0)
            {
                return Wander(pawn, comp.Anchor);
            }

            Thing nearest = targets[0];
            float distance = nearest.Position.DistanceTo(pawn.Position);
            if (distance < TooClose || distance > AbilityRange)
            {
                Job skip = SkipJob(pawn, targets.Where(t => t is Pawn).RandomElementWithFallback(nearest), comp.Anchor);
                if (skip != null)
                {
                    return skip;
                }
            }

            if (distance < TooClose)
            {
                Job fire = FireJob(pawn);
                if (fire != null)
                {
                    return fire;
                }
            }

            return AttackJob(pawn, targets) ?? KeepDistance(pawn, nearest, comp.Anchor) ?? Hold(30);
        }

        // 맞았을 때(2026-12-28 사용자 요청): 도약(EntitySkip)이 되면 도약, 안 되면 화염 뿌리기. 둘 다 대기 중이면 null.
        public static Job HitReaction(Pawn pawn, IntVec3 anchor)
        {
            Thing nearest = Targets(pawn, anchor).FirstOrDefault();
            return (nearest == null ? null : SkipJob(pawn, nearest, anchor)) ?? EscapeSkipJob(pawn, anchor) ?? FireJob(pawn);
        }

        // 활동 범위 밖에서 맞았거나 적을 볼 자리가 없을 때: 활동 범위 안의 떨어진 칸으로.
        private static Job EscapeSkipJob(Pawn pawn, IntVec3 anchor)
        {
            Ability skip = Ready(pawn, HumanMechUtility.SkipAbility);
            if (skip == null)
            {
                return null;
            }

            bool found = CellFinder.TryFindRandomCellNear(anchor, pawn.Map, Mathf.RoundToInt(MapComponent_HumanMech.ActivityRadius), c =>
                CanStand(pawn, c, anchor) && !c.InHorDistOf(pawn.Position, SkipMinDistance) && c.GetFirstPawn(pawn.Map) == null, out IntVec3 dest);
            return found ? skip.GetJob(pawn, dest) : null;
        }

        // 디아볼루스의 화염 뿌리기(Biotech). 자기 주변 5.9칸.
        private static Job FireJob(Pawn pawn)
        {
            return Ready(pawn, HumanMechUtility.FireAbility)?.GetJob(pawn, pawn);
        }

        // 활동 범위 안의 적(정착민·외부 세력·포탑), 가까운 순.
        private static List<Thing> Targets(Pawn pawn, IntVec3 anchor)
        {
            return pawn.Map.attackTargetsCache.GetPotentialTargetsFor(pawn)
                .Where(t => t.Thing != null && t.Thing.Spawned && !t.ThreatDisabled(pawn)
                    && t.Thing.Position.InHorDistOf(anchor, MapComponent_HumanMech.ActivityRadius)
                    && !t.Thing.Position.Fogged(pawn.Map))
                .Select(t => t.Thing)
                .OrderBy(t => t.Position.DistanceToSquared(pawn.Position))
                .ToList();
        }

        private static Ability Ready(Pawn pawn, string defName)
        {
            AbilityDef def = DefDatabase<AbilityDef>.GetNamedSilentFail(defName);
            Ability ability = def == null ? null : pawn.abilities?.GetAbility(def);
            if (def != null && ability == null && pawn.abilities != null)
            {
                // 기술이 추가되기 전에 저장된 보스.
                pawn.abilities.GainAbility(def);
                ability = pawn.abilities.GetAbility(def);
            }

            return ability != null && ability.CanCast ? ability : null;
        }

        private static Job AttackJob(Pawn pawn, List<Thing> targets)
        {
            foreach (string name in HumanMechUtility.AttackAbilities.InRandomOrder())
            {
                Ability ability = Ready(pawn, name);
                if (ability == null)
                {
                    continue;
                }

                bool bolt = name == "FleshmelterBolt";
                bool pawnsOnly = name == "AgonyPulse"; // 정신 공격이라 포탑에는 소용없음
                Thing target = targets
                    .Where(t => t.Position.InHorDistOf(pawn.Position, AbilityRange)
                        && (!bolt || !t.Position.InHorDistOf(pawn.Position, BoltMinDistance))
                        && (!pawnsOnly || t is Pawn)
                        && ability.verb.CanHitTarget(t))
                    .RandomElementWithFallback();
                if (target != null)
                {
                    return ability.GetJob(target, target);
                }
            }

            return null;
        }

        private static Job SkipJob(Pawn pawn, Thing target, IntVec3 anchor)
        {
            Ability skip = Ready(pawn, HumanMechUtility.SkipAbility);
            if (skip == null)
            {
                return null;
            }

            Map map = pawn.Map;
            bool found = CellFinder.TryFindRandomCellNear(target.Position, map, Mathf.RoundToInt(SkipSearchRadius), c =>
                CanStand(pawn, c, anchor)
                && !c.InHorDistOf(target.Position, SkipMinDistance)
                && c.InHorDistOf(target.Position, SkipSearchRadius)
                && c.GetFirstPawn(map) == null
                && GenSight.LineOfSight(c, target.Position, map, true), out IntVec3 dest);
            return found ? skip.GetJob(pawn, dest) : null;
        }

        private static bool CanStand(Pawn pawn, IntVec3 c, IntVec3 anchor)
        {
            return c.InBounds(pawn.Map) && c.Standable(pawn.Map) && !c.Fogged(pawn.Map)
                && c.InHorDistOf(anchor, MapComponent_HumanMech.ActivityRadius);
        }

        private static Job KeepDistance(Pawn pawn, Thing target, IntVec3 anchor)
        {
            float now = Mathf.Abs(pawn.Position.DistanceTo(target.Position) - IdealDistance);
            if (now <= 3f && GenSight.LineOfSight(pawn.Position, target.Position, pawn.Map, true))
            {
                return null;
            }

            IntVec3 best = IntVec3.Invalid;
            float bestScore = float.MaxValue;
            for (int i = 0; i < 20; i++)
            {
                IntVec3 c = pawn.Position + GenRadial.RadialPattern[Rand.Range(1, GenRadial.NumCellsInRadius(9f))];
                if (!CanStand(pawn, c, anchor))
                {
                    continue;
                }

                float score = Mathf.Abs(c.DistanceTo(target.Position) - IdealDistance)
                    + (GenSight.LineOfSight(c, target.Position, pawn.Map, true) ? 0f : 8f);
                if (score < bestScore && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly))
                {
                    best = c;
                    bestScore = score;
                }
            }

            return best.IsValid ? Move(best, LocomotionUrgency.Jog, 90) : null;
        }

        private static Job Wander(Pawn pawn, IntVec3 anchor)
        {
            if (Rand.Chance(0.5f)
                || !CellFinder.TryFindRandomCellNear(anchor, pawn.Map, 12, c => CanStand(pawn, c, anchor)
                    && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly), out IntVec3 dest))
            {
                return Hold(90);
            }

            return Move(dest, LocomotionUrgency.Walk, 240);
        }

        private static Job Move(IntVec3 cell, LocomotionUrgency urgency, int expiry)
        {
            Job job = JobMaker.MakeJob(JobDefOf.Goto, cell);
            job.locomotionUrgency = urgency;
            job.expiryInterval = expiry;
            job.checkOverrideOnExpire = true;
            return job;
        }

        private static Job Hold(int ticks)
        {
            Job job = JobMaker.MakeJob(JobDefOf.Wait);
            job.expiryInterval = ticks;
            return job;
        }
    }

    // 외부 세력 1순위: 떨어진 상자를 들고 맵 밖으로 나갑니다. 든 사람이 쓰러지면 다음 사람이 줍습니다.
    public class JobGiver_SeizeHumanMechCrate : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            MapComponent_HumanMech comp = pawn.Map?.GetComponent<MapComponent_HumanMech>();
            if (comp == null || !comp.ShouldSeize(pawn)
                || !RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 exit, TraverseMode.ByPawn))
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Steal, comp.Crate, exit);
            job.count = 1;
            job.canBashDoors = true;
            job.locomotionUrgency = LocomotionUrgency.Jog;
            return job;
        }
    }

    // 외부 세력 2순위: 가까이(targetAcquireRadius) 있는 적과 싸우고, 없으면 보스를 노립니다.
    public class JobGiver_HuntHumanMech : JobGiver_AIFightEnemies
    {
        protected override Thing FindAttackTarget(Pawn pawn)
        {
            Thing near = base.FindAttackTarget(pawn);
            Pawn boss = pawn.Map?.GetComponent<MapComponent_HumanMech>()?.Boss;
            if (boss == null || (near != null && near != boss))
            {
                return near;
            }

            return pawn.CanReach(boss, PathEndMode.Touch, Danger.Deadly) ? boss : near;
        }
    }

    // 외부 세력 3순위: 보스 쪽으로 이동하거나, 상자를 든 동료를 호위합니다.
    public class JobGiver_FollowHumanMech : ThinkNode_JobGiver
    {
        private const float EscortRadius = 6f;

        protected override Job TryGiveJob(Pawn pawn)
        {
            MapComponent_HumanMech comp = pawn.Map?.GetComponent<MapComponent_HumanMech>();
            Thing goal = comp?.Boss ?? CarrierOrCrate(comp?.Crate);
            if (goal == null || goal == pawn || pawn.Position.InHorDistOf(goal.Position, EscortRadius)
                || !CellFinder.TryFindRandomCellNear(goal.Position, pawn.Map, Mathf.RoundToInt(EscortRadius),
                    c => c.Standable(pawn.Map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly), out IntVec3 dest))
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Goto, dest);
            job.locomotionUrgency = LocomotionUrgency.Jog;
            job.expiryInterval = 150;
            job.checkOverrideOnExpire = true;
            return job;
        }

        private static Thing CarrierOrCrate(HumanMechCrate crate)
        {
            if (crate == null)
            {
                return null;
            }

            return crate.Spawned ? crate : (crate.ParentHolder as Pawn_CarryTracker)?.pawn;
        }
    }
}
