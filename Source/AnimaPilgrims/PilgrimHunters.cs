using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace AnimaPilgrims
{
    // 쫓기는 순례자: 순례자를 쫓아온 해적. 무리마다 같은 해적 세력이 옵니다(PilgrimStory.Hunters).
    public static class PilgrimHunters
    {
        private const float PointsFactor = 0.7f; // 순례자가 함께 싸우므로 정착지 습격보다 약하게
        private const float FinalePointsFactor = 1f; // 마지막 의식을 막으러 올 때

        public static bool TryArrive(LordJob_AnimaPilgrims camp, bool finale = false)
        {
            Map map = camp.Map;
            Faction faction = PilgrimStory.Current?.Hunters();
            Faction prey = PilgrimUtility.GetFaction();
            if (faction == null)
            {
                return false;
            }

            TraverseParms walk = TraverseParms.For(TraverseMode.PassDoors);
            if (!RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, CellFinder.EdgeRoadChance_Hostile, false,
                    c => map.reachability.CanReach(c, camp.Yard, PathEndMode.OnCell, walk)))
            {
                return false;
            }

            float least = faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null);
            PawnGroupMakerParms parms = new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                tile = map.Tile,
                faction = faction,
                points = Mathf.Max(StorytellerUtility.DefaultThreatPointsNow(map) * (finale ? FinalePointsFactor : PointsFactor), least * 1.05f),
                raidStrategy = RaidStrategyDefOf.ImmediateAttack
            };
            List<Pawn> hunters = PawnGroupMakerUtility.GeneratePawns(parms, true).ToList();
            if (hunters.Count == 0)
            {
                return false;
            }

            if (!faction.HostileTo(prey))
            {
                faction.SetRelationDirect(prey, FactionRelationKind.Hostile, false, null, null);
            }

            foreach (Pawn pawn in hunters)
            {
                GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(entry, map, 8), map, WipeMode.Vanish);
            }

            LordMaker.MakeNewLord(faction, new LordJob_PilgrimHunters(prey, camp.tree, camp.Yard), map, hunters);
            string key = finale ? "AnimaPilgrims_FinaleRaid" : "AnimaPilgrims_Hunters";
            Find.LetterStack.ReceiveLetter((key + "Label").Translate(), (key + "Text").Translate(faction.Name, camp.ritualist?.LabelShort ?? ""),
                LetterDefOf.ThreatBig, new LookTargets(hunters), faction);
            return true;
        }
    }

    // 순례자 쫓기 → 모두 쓰러지면 영혼나무 태우기 → 떠남. 절반을 잃으면 도망갑니다.
    public class LordJob_PilgrimHunters : LordJob
    {
        private const string BurnMemo = "AnimaPilgrims_Burn";
        private const string LeaveMemo = "AnimaPilgrims_HuntersLeave";
        private const int GiveUpTicks = GenDate.TicksPerDay * 2;
        private const int BurnInterval = 250;
        private const int BurnSteps = 30; // 나무가 다 타기까지 약 3시간

        private Faction prey;
        public Thing tree;
        private IntVec3 camp;
        private int startTick = -1;
        private bool preyLeaving;

        public bool Burning => lord.CurLordToil is LordToil_HuntersBurn;
        public bool TreeAlive => tree != null && tree.Spawned;
        public IntVec3 Focus => Burning && TreeAlive ? tree.Position : camp;
        // 태우는 중에 회복해 일어난 순례자도 포함합니다.
        public IEnumerable<Pawn> Prey => Map.mapPawns.SpawnedPawnsInFaction(prey).Where(p => p.RaceProps.Humanlike && !p.Dead && !p.Downed && p.HostFaction == null);

        // 도망은 아래 전환에서 직접 정합니다(절반을 잃었을 때).
        public override bool AddFleeToil => false;

        public LordJob_PilgrimHunters()
        {
        }

        public LordJob_PilgrimHunters(Faction prey, Thing tree, IntVec3 camp)
        {
            this.prey = prey;
            this.tree = tree;
            this.camp = camp;
        }

        public bool IsPrey(Thing target)
        {
            return target.Faction == prey;
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_HuntersChase chase = new LordToil_HuntersChase();
            LordToil_HuntersBurn burn = new LordToil_HuntersBurn();
            LordToil_ExitMap leave = new LordToil_ExitMap(LocomotionUrgency.Jog, false, true);
            LordToil_PanicFlee flee = new LordToil_PanicFlee();
            graph.StartingToil = chase;
            graph.AddToil(burn);
            graph.AddToil(leave);
            graph.AddToil(flee);

            Transition panic = new Transition(chase, flee);
            panic.AddSources(burn, leave);
            panic.AddTrigger(new Trigger_FractionPawnsLost(0.5f));
            panic.AddPreAction(new TransitionAction_Message("AnimaPilgrims_HuntersFlee".Translate(), MessageTypeDefOf.PositiveEvent));
            graph.AddTransition(panic);

            Transition toTree = new Transition(chase, burn);
            toTree.AddTrigger(new Trigger_Memo(BurnMemo));
            toTree.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(toTree);

            Transition done = new Transition(chase, leave);
            done.AddSource(burn);
            done.AddTrigger(new Trigger_Memo(LeaveMemo));
            graph.AddTransition(done);
            return graph;
        }

        public void HuntTick()
        {
            int now = Find.TickManager.TicksGame;
            if (startTick < 0)
            {
                startTick = now;
            }

            if (now % 60 == 0)
            {
                if (now - startTick > GiveUpTicks || (Burning && !TreeAlive))
                {
                    lord.ReceiveMemo(LeaveMemo);
                    return;
                }

                LordJob_AnimaPilgrims visit = PilgrimUtility.JobsOn(Map).FirstOrDefault();
                if (visit != null)
                {
                    preyLeaving = visit.Leaving;
                }

                if (!Burning && !Prey.Any())
                {
                    // 순례자가 살아서 맵을 떠났거나 나무가 이미 없으면 할 일이 없습니다.
                    lord.ReceiveMemo(preyLeaving || !TreeAlive ? LeaveMemo : BurnMemo);
                    return;
                }
            }

            if (Burning && TreeAlive && now % BurnInterval == 0)
            {
                Pawn burner = lord.ownedPawns.FirstOrDefault(p => p.jobs?.curDriver is JobDriver_BurnTree driver && driver.Burning);
                if (burner != null)
                {
                    tree.TakeDamage(new DamageInfo(DamageDefOf.Flame, Mathf.CeilToInt(tree.MaxHitPoints / (float)BurnSteps), 0f, -1f, burner));
                }
            }
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref prey, "prey");
            Scribe_References.Look(ref tree, "tree");
            Scribe_Values.Look(ref camp, "camp");
            Scribe_Values.Look(ref startTick, "startTick", -1);
            Scribe_Values.Look(ref preyLeaving, "preyLeaving");
        }
    }

    public class LordToil_HuntersChase : LordToil
    {
        private LordJob_PilgrimHunters Job => (LordJob_PilgrimHunters)lord.LordJob;

        public override void UpdateAllDuties()
        {
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = new PawnDuty(PilgrimDefOf.AnimaPilgrims_Chase, Job.Focus, 100f);
            }
        }

        public override void LordToilTick()
        {
            Job.HuntTick();
        }
    }

    public class LordToil_HuntersBurn : LordToil_HuntersChase
    {
    }

    // 순례자를 먼저 노립니다. 정착민과 포탑은 가까이 있거나 자기 편을 공격할 때만 상대합니다.
    public class JobGiver_HuntersFight : JobGiver_AIFightEnemies
    {
        private const float OthersRadius = 20f;

        protected override bool ExtraTargetValidator(Pawn pawn, Thing target)
        {
            if (!base.ExtraTargetValidator(pawn, target))
            {
                return false;
            }

            return !(pawn.GetLord()?.LordJob is LordJob_PilgrimHunters job) || job.IsPrey(target)
                || target.Position.InHorDistOf(pawn.Position, OthersRadius) || Attacking(target, pawn.Faction);
        }

        private static bool Attacking(Thing target, Faction faction)
        {
            Thing aim = target is Pawn other ? (other.stances?.curStance as Stance_Busy)?.focusTarg.Thing
                : (target as Building_Turret)?.CurrentTarget.Thing;
            return aim != null && aim.Faction == faction;
        }
    }

    // 상대할 적이 가까이 없을 때: 가장 가까운 순례자에게 가거나, 나무를 태웁니다.
    public class JobGiver_HuntersAdvance : ThinkNode_JobGiver
    {
        private const int MaxBurners = 4;

        protected override Job TryGiveJob(Pawn pawn)
        {
            if (!(pawn.GetLord()?.LordJob is LordJob_PilgrimHunters job))
            {
                return null;
            }

            if (job.Burning)
            {
                bool room = pawn.GetLord().ownedPawns.Count(p => p != pawn && p.CurJobDef == PilgrimDefOf.AnimaPilgrims_BurnTree) < MaxBurners;
                return room && job.TreeAlive && pawn.CanReach(job.tree, PathEndMode.Touch, Danger.Deadly)
                    ? JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_BurnTree, job.tree) : null;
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
            go.expiryInterval = 240; // 순례자가 움직이면 따라가고, 가까워지면 싸우게 합니다.
            go.checkOverrideOnExpire = true;
            go.collideWithPawns = true;
            return go;
        }
    }

    // A = 영혼나무. 영혼나무는 불이 붙지 않는 나무라, 피해는 LordJob_PilgrimHunters가 주고 여기서는 불 효과만 냅니다. 실제 불은 놓지 않아 번지지 않습니다.
    public class JobDriver_BurnTree : JobDriver
    {
        private bool burning;

        public bool Burning => burning;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref burning, "burning");
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil burn = ToilMaker.MakeToil("AnimaPilgrims_BurnTree");
            burn.initAction = () => burning = true;
            burn.tickAction = () =>
            {
                pawn.rotationTracker.FaceTarget(TargetA);
                if (pawn.IsHashIntervalTick(30))
                {
                    Vector3 at = TargetThingA.DrawPos + new Vector3(Rand.Range(-0.8f, 0.8f), 0f, Rand.Range(-0.3f, 1.5f));
                    FleckMaker.ThrowFireGlow(at, pawn.Map, 1.2f);
                    FleckMaker.ThrowSmoke(at, pawn.Map, 1.2f);
                    FleckMaker.ThrowMicroSparks(at, pawn.Map);
                }
            };
            burn.handlingFacing = true;
            burn.defaultCompleteMode = ToilCompleteMode.Delay;
            burn.defaultDuration = 600; // 자주 끝내 가까이 온 적과 싸울 기회를 줍니다.
            yield return burn;
        }
    }
}
