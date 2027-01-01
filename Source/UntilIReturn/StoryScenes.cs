// 스포일러 주의: 사람이 걸어 들어와 쓰러지거나 물건을 놓고 가는 연출, 그리고 앞뒤를 잇는 짧은 소식.
using System.Collections.Generic;
using System.Linq;
using AnimaPilgrims;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace UntilIReturn
{
    public enum Scene
    {
        None,
        Courier,
        Penitent
    }

    public partial class Story
    {
        private const int WalkLimit = Day;

        private Scene scene;
        private Pawn actor;
        private IntVec3 sceneSpot;
        private int sceneTick = -1;
        private bool blanketSent;
        private bool rumorSent;
        private int newsTick = -1;

        // ---- 걸어와서 쓰러지는 사람 ----

        // 다친 채 맵 가장자리에서 걸어 들어오게 합니다. 쓰러진 뒤의 일은 Collapse가 맡습니다.
        private bool StartScene(Scene next, Pawn pawn, Map map)
        {
            if (!Place(pawn, map, out IntVec3 _, out IntVec3 spot))
            {
                return false;
            }

            pawn.equipment?.DestroyAllEquipment();
            HealthUtility.AdjustSeverity(pawn, HediffDefOf.BloodLoss, 0.3f);
            LordMaker.MakeNewLord(pawn.Faction, new LordJob_WalkIn(spot, null), map, new List<Pawn> { pawn });
            scene = next;
            actor = pawn;
            sceneSpot = spot;
            sceneTick = Now;
            return true;
        }

        private void SceneTick(int now)
        {
            if (scene == Scene.None)
            {
                return;
            }

            if (actor == null || OffMap(actor))
            {
                // 걸어오던 사람이 사라짐
                bool first = scene == Scene.Courier;
                scene = Scene.None;
                if (first)
                {
                    phase = Phase.Waiting;
                    nextTick = now + Day;
                }

                return;
            }

            bool taken = actor.Faction == Faction.OfPlayer || actor.guest?.IsPrisoner == true;
            bool fallen = actor.Dead || actor.Downed || taken;
            if (!fallen && actor.Spawned)
            {
                FilthMaker.TryMakeFilth(actor.Position, actor.Map, ThingDefOf.Filth_Blood);
            }

            if (fallen || actor.Position.InHorDistOf(sceneSpot, 4f) || now - sceneTick > WalkLimit)
            {
                Collapse();
            }
        }

        private void Collapse()
        {
            Scene done = scene;
            scene = Scene.None;
            if (!actor.Dead && !actor.Downed && actor.Faction != Faction.OfPlayer && actor.guest?.IsPrisoner != true)
            {
                actor.GetLord()?.Notify_PawnLost(actor, PawnLostCondition.Incapped);
                HealthUtility.DamageUntilDowned(actor);
            }

            if (done == Scene.Courier)
            {
                if (!box.Spawned)
                {
                    box.holdingOwner?.Remove(box);
                    GenPlace.TryPlaceThing(box, actor.PositionHeld, actor.MapHeld, ThingPlaceMode.Near);
                }

                box.SetForbidden(false, false);
                phase = Phase.Claims;
                nextTick = Now + Rand.Range(6 * Day, 9 * Day);
                Send("Arrival", LetterDefOf.NeutralEvent, new LookTargets(new Thing[] { box }), actor.LabelShort);
            }
            else
            {
                lateStart = Now;
                Send("Penitent", LetterDefOf.NeutralEvent, actor, actor.LabelShort);
            }
        }

        // ---- 걸어와서 물건을 놓고 가는 사람 ----

        // key: 물건을 내려놓을 때 보낼 편지. 없으면 들어올 때 짧은 메시지만 보냅니다.
        private bool SendPorter(Map map, Thing load, string key)
        {
            Faction travelers = StrangerMaker.GetFaction(StoryDefOf.UntilIReturn_Travelers);
            StrangerMaker.SetRelation(travelers, FactionRelationKind.Neutral);
            Pawn pawn = StrangerMaker.Generate("Tribal_Hunter", PilgrimUtility.GetFaction(), travelers, map);
            if (!Place(pawn, map, out IntVec3 _, out IntVec3 spot))
            {
                return false;
            }

            pawn.equipment?.DestroyAllEquipment();
            pawn.inventory.DestroyAll();
            pawn.inventory.innerContainer.TryAdd(load);
            LordMaker.MakeNewLord(travelers, new LordJob_WalkIn(spot, key), map, new List<Pawn> { pawn });
            if (key == LordJob_WalkIn.Silent)
            {
                Messages.Message("UntilIReturn_Porter".Translate(pawn.LabelShort, load.LabelNoCount), pawn, MessageTypeDefOf.NeutralEvent, false);
            }

            return true;
        }

        // 들고 온 사람이 내려놓음.
        public void PorterArrived(Pawn pawn, string key)
        {
            pawn.inventory.DropAllNearPawn(pawn.Position, false, true);
            if (key != LordJob_WalkIn.Silent)
            {
                Send(key, LetterDefOf.NeutralEvent, pawn, pawn.LabelShort);
            }
        }

        // ---- 앞뒤를 잇는 소식 ----

        private void NewsTick(Map map, int now)
        {
            if (newsTick < 0)
            {
                newsTick = now + Rand.Range(Day / 4, Day / 2);
            }

            if (now < newsTick || Threatened(map))
            {
                return;
            }

            // 상자를 잃은 갈래에서는 그 안에 무엇이 있었는지 들을 기회가 없으므로 담요로 일러 줍니다.
            if (!blanketSent && route == Route.Broken)
            {
                Thing blanket = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Cloth"));
                blanket.stackCount = 15;
                if (SendPorter(map, blanket, "Blanket"))
                {
                    blanketSent = true;
                    newsTick = now + 2 * Day;
                }

                return;
            }

            // 화해 사절이 오기 사흘 전, 또는 이미 다녀간 저장파일에서는 바로.
            bool soon = lessons.Count > 0 && lessons[0] == Lesson.Envoy && now >= lateTick - 3 * Day;
            bool past = !lessons.Contains(Lesson.Envoy);
            if (!rumorSent && (soon || past) && Collectors() != null)
            {
                rumorSent = true;
                Send(soon ? "Rumor" : "RumorAfter", LetterDefOf.NeutralEvent, LookTargets.Invalid, Collectors().Name);
            }
        }

        // ---- 나무까지 걸어가는 마지막 길 ----

        private void FarewellTick(int now)
        {
            if (!ChildHere(Role.Child))
            {
                return;
            }

            Map map = child.MapHeld;
            Thing tree = PilgrimUtility.FindTree(map);
            LordJob_Stranger job = JobOf(child);
            if (tree != null && job != null && job.spot != tree.Position)
            {
                job.spot = tree.Position;
                job.lord.CurLordToil.UpdateAllDuties();
            }

            if (tree == null || child.PositionHeld.InHorDistOf(tree.Position, 5f) || now - lateStart > Day)
            {
                FinishFarewell(tree, map);
            }
        }

        private void ResetScenes()
        {
            scene = Scene.None;
            actor = null;
            sceneTick = newsTick = -1;
            blanketSent = rumorSent = false;
        }

        private void ExposeScenes()
        {
            Scribe_Values.Look(ref scene, "scene");
            Scribe_References.Look(ref actor, "actor");
            Scribe_Values.Look(ref sceneSpot, "sceneSpot");
            Scribe_Values.Look(ref sceneTick, "sceneTick", -1);
            Scribe_Values.Look(ref blanketSent, "blanketSent");
            Scribe_Values.Look(ref rumorSent, "rumorSent");
            Scribe_Values.Look(ref newsTick, "newsTick", -1);
        }
    }

    // 정해진 자리까지 걸어옵니다. 들고 온 물건이 있으면 내려놓고 떠납니다.
    public class LordJob_WalkIn : LordJob
    {
        public const string Silent = "Silent";

        private IntVec3 spot;
        private string key; // null이면 물건 없이 걸어와 쓰러질 사람

        public LordJob_WalkIn()
        {
        }

        public LordJob_WalkIn(IntVec3 spot, string key)
        {
            this.spot = spot;
            this.key = key;
        }

        public override bool AddFleeToil => false;

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_Travel walk = new LordToil_Travel(spot);
            LordToil_ExitMap leave = new LordToil_ExitMap(LocomotionUrgency.Walk, false, true);
            graph.AddToil(walk);
            graph.StartingToil = walk;
            graph.AddToil(leave);

            if (key == null)
            {
                return graph;
            }

            Transition arrived = new Transition(walk, leave);
            arrived.AddTrigger(new Trigger_Custom(signal => signal.type == TriggerSignalType.Tick && Find.TickManager.TicksGame % 60 == 0
                && lord.ownedPawns.Any(p => p.Position.InHorDistOf(spot, 3f))));
            arrived.AddTrigger(new Trigger_TicksPassed(GenDate.TicksPerDay));
            arrived.AddPostAction(new TransitionAction_EndAllJobs());
            arrived.AddPostAction(new TransitionAction_Custom(() =>
            {
                Pawn pawn = lord.ownedPawns.FirstOrDefault();
                if (pawn != null)
                {
                    Story.Current.PorterArrived(pawn, key);
                }
            }));
            graph.AddTransition(arrived);

            Transition attacked = new Transition(walk, leave);
            attacked.AddTrigger(new Trigger_PawnHarmed(1f, false, Faction.OfPlayer));
            attacked.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(attacked);
            return graph;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref spot, "spot");
            Scribe_Values.Look(ref key, "key");
        }
    }
}
