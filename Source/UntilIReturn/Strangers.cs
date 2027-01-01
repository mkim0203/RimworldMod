// 스포일러 주의
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace UntilIReturn
{
    public enum Role
    {
        Mourner,
        Collector,
        Buyer,
        Owner,
        // 아래는 2~3년 차(StoryYears.cs)
        Fugitive,
        Bearer,
        Envoy,
        Child
    }

    // 찾아오는 사람 만들기.
    public static class StrangerMaker
    {
        // 상자의 쪽지와 심부름꾼의 말에 나오는 특징 후보(번역 키 UntilIReturn_Trait_<이름>).
        public static readonly (string name, int degree)[] Traits =
        {
            ("DrugDesire", -1), ("Kind", 0), ("Ascetic", 0), ("GreatMemory", 0), ("Undergrounder", 0)
        };

        private static readonly string[] PartNames = { "Eye", "Ear", "Finger" };

        public static List<BodyPartRecord> HumanParts => ThingDefOf.Human.race.body.AllParts;

        public static int RandomPart()
        {
            return Enumerable.Range(0, HumanParts.Count).Where(i => PartNames.Contains(HumanParts[i].def.defName)).RandomElement();
        }

        public static Faction GetFaction(FactionDef def)
        {
            Faction faction = Find.FactionManager.FirstFactionOfDef(def);
            if (faction == null)
            {
                faction = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def, default, true));
                Find.FactionManager.Add(faction);
            }

            return faction;
        }

        public static void SetRelation(Faction faction, FactionRelationKind kind)
        {
            if (faction.RelationKindWith(Faction.OfPlayer) != kind)
            {
                faction.SetRelation(new FactionRelation(Faction.OfPlayer, kind) { baseGoodwill = kind == FactionRelationKind.Hostile ? -100 : 0 });
            }
        }

        // origin: 외모와 배경을 가져올 세력. 만든 뒤 숨은 세력으로 옮깁니다.
        public static Pawn Generate(string kindName, Faction origin, Faction faction, Map map)
        {
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamed(kindName);
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, origin ?? faction, PawnGenerationContext.NonPlayer,
                tile: map.Tile, forceGenerateNewPawn: true, forceAddFreeWarmLayerIfNeeded: true,
                forcedXenotype: ModsConfig.BiotechActive ? XenotypeDefOf.Baseliner : null, developmentalStages: DevelopmentalStage.Adult));
            if (pawn.Faction != faction)
            {
                pawn.SetFaction(faction);
            }

            return pawn;
        }

        // 글에 적힌 대로 값비싼 옷을 입힙니다. worn: 험한 길을 지나온 옷.
        public static void DressWell(Pawn pawn, bool worn)
        {
            pawn.apparel.DestroyAll();
            foreach ((string name, string stuff) in new[] { ("Apparel_Pants", "Synthread"), ("Apparel_CollarShirt", "Synthread"), ("Apparel_Duster", "DevilstrandCloth"), ("Apparel_BowlerHat", "DevilstrandCloth") })
            {
                Apparel apparel = (Apparel)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(name), DefDatabase<ThingDef>.GetNamed(stuff));
                apparel.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Excellent, ArtGenerationContext.Outsider);
                if (worn)
                {
                    apparel.HitPoints = Mathf.RoundToInt(apparel.MaxHitPoints * 0.6f);
                }

                pawn.apparel.Wear(apparel, false);
            }
        }

        // 쪽지의 특징을 맞추거나(주인) 일부만 흉내 냅니다.
        public static void Shape(Pawn pawn, Role role, int partIndex, int traitIndex)
        {
            (string name, int degree) = Traits[traitIndex];
            TraitDef trait = DefDatabase<TraitDef>.GetNamed(name);
            TraitSet traits = pawn.story.traits;
            foreach (Trait old in traits.allTraits.Where(t => t.def == trait || (role == Role.Owner && t.def.ConflictsWith(trait))).ToList())
            {
                traits.RemoveTrait(old);
            }

            if (role == Role.Owner)
            {
                traits.GainTrait(new Trait(trait, degree, true));
            }

            BodyPartRecord part = HumanParts[partIndex];
            pawn.health.RestorePart(pawn.RaceProps.body.corePart); // 우연히 생긴 흉터와 결손을 모두 지워 단서가 섞이지 않게 합니다.
            if (role == Role.Owner || role == Role.Collector)
            {
                Hediff_MissingPart missing = (Hediff_MissingPart)HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, pawn, part);
                missing.lastInjury = DefDatabase<HediffDef>.GetNamed("Cut");
                missing.IsFresh = false;
                pawn.health.AddHediff(missing, part);
            }

            if (role == Role.Collector)
            {
                pawn.health.AddHediff(StoryDefOf.UntilIReturn_Dressing, part.parent);
            }
        }
    }

    // 찾아온 한 사람의 행동. 대화 결과에 따라 메모로 상태를 바꿉니다.
    public class LordJob_Stranger : LordJob
    {
        public const string ApproachMemo = "UntilIReturn_Approach";
        public const string ReturnMemo = "UntilIReturn_Return";
        public const string LeaveMemo = "UntilIReturn_Leave";
        public const string ProwlMemo = "UntilIReturn_Prowl";
        public const string StealMemo = "UntilIReturn_Steal";
        public const string VigilMemo = "UntilIReturn_Vigil";
        public const string HideMemo = "UntilIReturn_Hide";
        private const int WaitTicks = 75000;

        public Role role;
        public IntVec3 spot;
        public IntVec3 edge;
        private bool startVigil;

        public LordJob_Stranger()
        {
        }

        public LordJob_Stranger(Role role, IntVec3 spot, IntVec3 edge, bool startVigil = false)
        {
            this.role = role;
            this.spot = spot;
            this.edge = edge;
            this.startVigil = startVigil;
        }

        // 숨어들 때와 상자 곁으로 안내받았을 때만 문을 열 수 있습니다.
        public override bool CanOpenAnyDoor(Pawn p)
        {
            return lord.CurLordToil is LordToil_StrangerSteal || lord.CurLordToil is LordToil_StrangerApproach
                || lord.CurLordToil is LordToil_StrangerVigil || lord.CurLordToil is LordToil_StrangerHide;
        }

        public override bool AddFleeToil => false;

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil wait = new LordToil_StrangerWait();
            LordToil approach = new LordToil_StrangerApproach();
            LordToil prowl = new LordToil_StrangerProwl();
            LordToil steal = new LordToil_StrangerSteal();
            LordToil vigil = new LordToil_StrangerVigil();
            LordToil hide = new LordToil_StrangerHide();
            LordToil leave = new LordToil_ExitMap(LocomotionUrgency.Walk, false, true);
            LordToil flee = new LordToil_ExitMapAndDefendSelf();
            foreach (LordToil toil in new[] { wait, approach, prowl, steal, vigil, leave, flee, hide })
            {
                graph.AddToil(toil);
            }

            graph.StartingToil = role == Role.Child ? hide : startVigil ? vigil : wait;
            // 저장파일이 행동과 전환을 순서 번호로 기억하므로, 새로 넣을 때는 항상 맨 뒤에 둡니다.
            if (role == Role.Child)
            {
                AddMemo(graph, LeaveMemo, leave, hide, wait);
                return graph; // 전투 중에 맞아도 떠나지 않습니다.
            }

            Transition attacked = new Transition(wait, flee);
            attacked.AddSources(approach, prowl, leave);
            attacked.AddTrigger(new Trigger_PawnHarmed(1f, false, Faction.OfPlayer));
            attacked.AddTrigger(new Trigger_BecamePlayerEnemy());
            attacked.AddPostAction(new TransitionAction_EndAllJobs());
            attacked.AddPostAction(new TransitionAction_Custom(() => Story.Current.Notify_Attacked(role)));
            graph.AddTransition(attacked);

            Transition timeout = new Transition(wait, wait, true);
            timeout.AddTrigger(new Trigger_TicksPassed(WaitTicks));
            timeout.AddPostAction(new TransitionAction_Custom(() => Story.Current.Refuse(lord.ownedPawns.FirstOrDefault(), true)));
            graph.AddTransition(timeout);

            AddMemo(graph, ApproachMemo, approach, wait);
            AddMemo(graph, ReturnMemo, wait, approach);
            AddMemo(graph, ProwlMemo, prowl, wait, approach);
            AddMemo(graph, StealMemo, steal, approach, prowl);
            AddMemo(graph, VigilMemo, vigil, wait, approach);
            AddMemo(graph, LeaveMemo, leave, wait, approach, prowl, steal, vigil, hide);
            AddMemo(graph, HideMemo, hide, wait);
            return graph;
        }

        private static void AddMemo(StateGraph graph, string memo, LordToil target, params LordToil[] sources)
        {
            Transition transition = new Transition(sources[0], target);
            foreach (LordToil source in sources.Skip(1))
            {
                transition.AddSource(source);
            }

            transition.AddTrigger(new Trigger_Memo(memo));
            transition.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(transition);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref role, "role");
            Scribe_Values.Look(ref spot, "spot");
            Scribe_Values.Look(ref edge, "edge");
            Scribe_Values.Look(ref startVigil, "startVigil");
        }
    }

    public abstract class LordToil_Stranger : LordToil
    {
        protected LordJob_Stranger Job => (LordJob_Stranger)lord.LordJob;
        protected virtual IntVec3 Focus => Job.spot;
        protected virtual bool Talks => false;
        protected virtual DutyDef Duty => DefDatabase<DutyDef>.GetNamed("WanderClose");

        public override void UpdateAllDuties()
        {
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = new PawnDuty(Duty, Focus);
            }
        }

        public override void DrawPawnGUIOverlay(Pawn pawn)
        {
            if (Talks && pawn == Story.Current?.stranger)
            {
                pawn.Map.overlayDrawer.DrawOverlay(pawn, OverlayTypes.QuestionMark);
            }
        }

        public override IEnumerable<FloatMenuOption> ExtraFloatMenuOptions(Pawn target, Pawn forPawn)
        {
            if (!Talks || !forPawn.IsColonistPlayerControlled || target != Story.Current?.stranger)
            {
                yield break;
            }

            string label = "UntilIReturn_Talk".Translate(target.LabelShort);
            if (!forPawn.CanReach(target, PathEndMode.Touch, Danger.Deadly))
            {
                yield return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
            }
            else if (!forPawn.health.capacities.CapableOf(PawnCapacityDefOf.Talking))
            {
                yield return new FloatMenuOption(label + ": " + "UntilIReturn_CannotTalk".Translate(), null);
            }
            else
            {
                yield return new FloatMenuOption(label, () =>
                    forPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(StoryDefOf.UntilIReturn_Talk, target), JobTag.Misc));
            }
        }
    }

    public class LordToil_StrangerWait : LordToil_Stranger
    {
        protected override bool Talks => true;
    }

    // 상자 곁으로 다가갑니다. 진짜 주인만 얌전히 돌아옵니다.
    public class LordToil_StrangerApproach : LordToil_Stranger
    {
        protected override DutyDef Duty => StoryDefOf.UntilIReturn_NearBox;
        private const int StayTicks = 2500;
        private const int GiveUpTicks = 15000;

        private int startTick = -1;
        private int nearTick = -1;

        protected override bool Talks => Job.role == Role.Owner;
        protected override IntVec3 Focus => Story.Current.box?.PositionHeld ?? Job.spot;

        public override void Init()
        {
            base.Init();
            startTick = Find.TickManager.TicksGame;
            nearTick = -1;
        }

        public override void LordToilTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % 60 != 0)
            {
                return;
            }

            if (startTick < 0)
            {
                startTick = now; // 불러온 뒤
            }

            Pawn pawn = lord.ownedPawns.FirstOrDefault();
            SealedBox box = Story.Current.box;
            if (pawn == null || box == null || !box.Spawned || box.Map != Map || now - startTick > GiveUpTicks)
            {
                lord.ReceiveMemo(LordJob_Stranger.ReturnMemo);
                return;
            }

            UpdateAllDuties();
            if (!pawn.Position.InHorDistOf(box.Position, 5f))
            {
                return;
            }

            if (Job.role != Role.Owner)
            {
                Story.Current.Refused(Job.role);
                lord.ReceiveMemo(LordJob_Stranger.StealMemo);
            }
            else if (nearTick < 0)
            {
                nearTick = now;
            }
            else if (now - nearTick > StayTicks)
            {
                lord.ReceiveMemo(LordJob_Stranger.ReturnMemo);
            }
        }
    }

    // 떠나는 척하고 맵 가장자리에서 밤을 기다립니다.
    public class LordToil_StrangerProwl : LordToil_Stranger
    {
        protected override IntVec3 Focus => Job.edge;

        public override void LordToilTick()
        {
            if (Find.TickManager.TicksGame % 250 != 0)
            {
                return;
            }

            Pawn pawn = lord.ownedPawns.FirstOrDefault();
            int hour = GenLocalDate.HourOfDay(Map);
            if (pawn != null && hour >= 1 && hour <= 3 && pawn.Position.InHorDistOf(Job.edge, 15f))
            {
                lord.ReceiveMemo(LordJob_Stranger.StealMemo);
            }
        }
    }

    public class LordToil_StrangerSteal : LordToil_Stranger
    {
        protected override DutyDef Duty => StoryDefOf.UntilIReturn_TakeBox;
        public override bool AllowSatisfyLongNeeds => false;
    }

    // 정착지 안에서 지냅니다.
    public class LordToil_StrangerHide : LordToil_Stranger
    {
        protected override bool Talks => Job.role == Role.Child;

        // 손님 신분이어야 정착지의 빈 침대에서 잘 수 있습니다. 불러온 저장파일에서도 맞춰지도록 계속 확인합니다.
        public override void LordToilTick()
        {
            if (Find.TickManager.TicksGame % 250 != 0)
            {
                return;
            }

            foreach (Pawn pawn in lord.ownedPawns)
            {
                if (pawn.HostFaction == null && pawn.Faction != Faction.OfPlayer && !pawn.HostileTo(Faction.OfPlayer))
                {
                    pawn.guest.SetGuestStatus(Faction.OfPlayer);
                }
            }
        }

        public override void Cleanup()
        {
            base.Cleanup();
            foreach (Pawn pawn in lord.ownedPawns)
            {
                if (pawn.HostFaction == Faction.OfPlayer && pawn.guest.GuestStatus == GuestStatus.Guest)
                {
                    pawn.guest.SetGuestStatus(null);
                }
            }
        }
    }

    public class LordToil_StrangerVigil : LordToil_Stranger
    {
        protected override DutyDef Duty => StoryDefOf.UntilIReturn_NearBox;
        protected override IntVec3 Focus => Story.Current.box?.PositionHeld ?? Job.spot;

        public override void LordToilTick()
        {
            if (Find.TickManager.TicksGame % 250 == 0)
            {
                UpdateAllDuties(); // 상자를 옮기면 따라갑니다.
            }
        }
    }

    // 상자 곁으로 갑니다. 상자 때문에 춥거나 위험한 방이어도 들어갑니다.
    public class JobGiver_GoNearBox : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            SealedBox box = Story.Current?.box;
            if (box == null || !box.Spawned || box.Map != pawn.Map || pawn.Position.InHorDistOf(box.Position, 3.5f)
                || !pawn.CanReach(box, PathEndMode.ClosestTouch, Danger.Deadly))
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Goto, CellFinder.RandomClosewalkCellNear(box.Position, pawn.Map, 2));
            job.locomotionUrgency = LocomotionUrgency.Walk;
            job.expiryInterval = 600;
            job.checkOverrideOnExpire = true;
            return job;
        }
    }

    // 상자를 집어 맵 밖으로 나갑니다. 상자에 닿을 수 없으면 null이라 다음 노드(나가기)로 넘어갑니다.
    public class JobGiver_TakeBox : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            SealedBox box = Story.Current?.box;
            if (box == null || !box.Spawned || box.Map != pawn.Map || !pawn.CanReserveAndReach(box, PathEndMode.ClosestTouch, Danger.Deadly)
                || !RCellFinder.TryFindBestExitSpot(pawn, out IntVec3 exit, TraverseMode.ByPawn))
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Steal, box, exit);
            job.count = 1;
            job.locomotionUrgency = LocomotionUrgency.Jog;
            return job;
        }
    }
}
