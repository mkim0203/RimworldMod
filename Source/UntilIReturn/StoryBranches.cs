// 스포일러 주의: 갈래마다 다른 2년 차 중반의 사건, 그리고 이야기가 멈추지 않게 하는 장치.
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace UntilIReturn
{
    public partial class Story
    {
        private const int Patience = Day * 4;
        private const int FeverTicks = Day * 5;
        private const int FeverNeed = 75000; // 곁을 지킨 시간 30시간
        private const int SproutTicks = Day * 6;
        private const int SproutCount = 9;

        private bool branchPlanned;
        private bool traced;
        private Route branchRoute = Route.None;
        private int branchCount;
        private int branchDay = -1;
        private int strayTicks;
        private int traceTick = -1;

        public bool Feverish => act == Act.Lesson && lesson == Lesson.Branch && branchRoute == Route.Home;

        // 위협이 계속 남아 있어도 나흘이 지나면 이야기를 이어 갑니다.
        private static bool Ready(Map map, int due, int now)
        {
            return !Threatened(map) || now > due + Patience;
        }

        private void PlanBranch()
        {
            branchPlanned = true;
            lessons.Insert(Mathf.Min(2, lessons.Count), Lesson.Branch);
        }

        // ---- 정착지를 오래 떠난 상자 ----

        // 닷새마다 신호를 주고, 열이틀이 지나면 상자가 스스로 집 앞에 나타납니다. 집이 없으면 기다립니다.
        private void StrayTick(BoxPlace place)
        {
            bool stray = place == BoxPlace.WithPlayer || place == BoxPlace.OnMap && !box.MapHeld.IsPlayerHome;
            if (!stray)
            {
                strayTicks = 0;
                return;
            }

            strayTicks += 60;
            if (strayTicks % (5 * Day) == 0)
            {
                Messages.Message("UntilIReturn_BoxLeans".Translate(), MessageTypeDefOf.SilentInput, false);
            }

            if (strayTicks < 12 * Day)
            {
                return;
            }

            Map map = owner != null && owner.Spawned && owner.Map.IsPlayerHome ? owner.Map
                : Find.Maps.Where(m => m.IsPlayerHome && m.mapPawns.FreeColonistsSpawnedCount > 0).RandomElementWithFallback();
            if (map == null)
            {
                return;
            }

            strayTicks = 0;
            if (box.Spawned)
            {
                box.DeSpawn();
            }

            box.holdingOwner?.Remove(box);
            GenPlace.TryPlaceThing(box, map.mapPawns.FreeColonistsSpawned.RandomElement().Position, map, ThingPlaceMode.Near);
            box.SetForbidden(false, false);
            Send("CameBack", LetterDefOf.NeutralEvent, box);
        }

        // ---- 조용한 기간의 작은 흔적 ----

        private void TraceTick(Map map, int now)
        {
            if (traced || traceTick < 0 || now < traceTick || Threatened(map))
            {
                return;
            }

            int count = map.mapPawns.FreeColonistsSpawnedCount;
            Thing stones = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("BlocksMarble"));
            stones.stackCount = Mathf.Clamp(count, 1, stones.def.stackLimit);
            traced = SendPorter(map, stones, "Trace");
        }

        // ---- 갈래마다 다른 사건 ----

        private bool StartBranch(Map map)
        {
            branchRoute = route;
            branchCount = 0;
            branchDay = -1;
            switch (route)
            {
                case Route.Home:
                    if (box == null || box.MapHeld != map)
                    {
                        return false;
                    }

                    Send("Fever", LetterDefOf.NegativeEvent, box);
                    return true;
                case Route.Away:
                    return StartPlea(map);
                case Route.Tree:
                    return StartSprouts(map);
                default:
                    Send("Spoon", LetterDefOf.NeutralEvent, LookTargets.Invalid);
                    return true;
            }
        }

        private void BranchTick(int now)
        {
            switch (branchRoute)
            {
                case Route.Home:
                    FeverTick(now);
                    break;
                case Route.Away:
                    // LordJob_Plea가 Notify_Plea로 끝냅니다. 쓰러지거나 사라진 경우만 여기서 처리합니다.
                    if (!(stranger?.GetLord()?.LordJob is LordJob_Plea))
                    {
                        Notify_Plea(false);
                    }

                    break;
                case Route.Tree:
                    SproutTick(now);
                    break;
                default:
                    SpoonTick(now);
                    break;
            }
        }

        // 상자가 앓습니다. 누군가 곁에 있어 주면 낫습니다.
        private void FeverTick(int now)
        {
            if (box == null || box.Destroyed || route != Route.Home)
            {
                Judge(0);
                return;
            }

            Map map = box.MapHeld;
            if (map != null && map.mapPawns.FreeColonistsSpawned.Any(p => p.Awake() && !p.Downed && p.Position.InHorDistOf(box.PositionHeld, 4.9f)))
            {
                branchCount += 60;
            }

            if (branchCount >= FeverNeed)
            {
                Send("FeverGone", LetterDefOf.PositiveEvent, box);
                Judge(1);
            }
            else if (now - lateStart > FeverTicks)
            {
                if (map != null)
                {
                    BoxEffects.Distant(cry, map);
                }

                Send("FeverAlone", LetterDefOf.NegativeEvent, box);
                Judge(-1);
            }
        }

        // 먼 곳에서 약을 구하러 온 사람.
        private bool StartPlea(Map map)
        {
            Faction travelers = StrangerMaker.GetFaction(StoryDefOf.UntilIReturn_Travelers);
            Pawn pawn = StrangerMaker.Generate("Tribal_Hunter", AnimaPilgrims.PilgrimUtility.GetFaction(), travelers, map);
            if (!Place(pawn, map, out IntVec3 _, out IntVec3 spot))
            {
                return false;
            }

            int amount = Mathf.Clamp(Mathf.RoundToInt(StorytellerUtility.DefaultThreatPointsNow(map) / 60f), 8, 25);
            LordMaker.MakeNewLord(travelers, new LordJob_Plea(pawn, spot, amount), map, new List<Pawn> { pawn });
            stranger = pawn;
            Send("Plea", LetterDefOf.NeutralEvent, pawn, pawn.LabelShort, amount.ToString());
            return true;
        }

        public void Notify_Plea(bool given)
        {
            if (act != Act.Lesson || lesson != Lesson.Branch || branchRoute != Route.Away)
            {
                return;
            }

            Send(given ? "PleaGiven" : "PleaEmpty", given ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent, LookTargets.Invalid,
                stranger?.LabelShort ?? "");
            Judge(given ? 1 : -1);
        }

        // 뽑으면 약이 되는 새싹. 그냥 두는지 봅니다.
        private bool StartSprouts(Map map)
        {
            List<IntVec3> cells = map.areaManager.Home.ActiveCells.Where(c => c.Standable(map) && !c.Roofed(map) && c.GetFirstItem(map) == null
                && c.GetEdifice(map) == null && map.zoneManager.ZoneAt(c) == null && map.reachability.CanReachColony(c)).InRandomOrder().Take(SproutCount).ToList();
            if (cells.Count == 0)
            {
                cells = CellRect.CenteredOn(map.mapPawns.FreeColonistsSpawned.RandomElement().Position, 12).Cells
                    .Where(c => c.InBounds(map) && c.Standable(map) && c.GetFirstItem(map) == null).InRandomOrder().Take(SproutCount).ToList();
            }

            if (cells.Count == 0)
            {
                return false;
            }

            foreach (IntVec3 cell in cells)
            {
                GenSpawn.Spawn(StoryDefOf.UntilIReturn_Sprout, cell, map);
            }

            Send("Sprouts", LetterDefOf.NeutralEvent, new TargetInfo(cells[0], map));
            return true;
        }

        public void PullSprout(Thing sprout)
        {
            if (sprout == null || !sprout.Spawned)
            {
                return;
            }

            Map map = sprout.Map;
            IntVec3 at = sprout.Position;
            sprout.Destroy();
            branchCount++;
            Thing medicine = ThingMaker.MakeThing(ThingDefOf.MedicineIndustrial);
            medicine.stackCount = 4;
            GenPlace.TryPlaceThing(medicine, at, map, ThingPlaceMode.Near);
        }

        private void SproutTick(int now)
        {
            if (now - lateStart < SproutTicks)
            {
                return;
            }

            TargetInfo look = TargetInfo.Invalid;
            foreach (Map map in Find.Maps)
            {
                foreach (Thing sprout in map.listerThings.ThingsOfDef(StoryDefOf.UntilIReturn_Sprout).ToList())
                {
                    IntVec3 at = sprout.Position;
                    look = new TargetInfo(at, map);
                    sprout.Destroy();
                    if (branchCount == 0)
                    {
                        Thing gift = ThingMaker.MakeThing(ThingDefOf.MedicineIndustrial);
                        gift.stackCount = 2;
                        GenPlace.TryPlaceThing(gift, at, map, ThingPlaceMode.Near);
                    }
                }
            }

            bool kept = branchCount == 0;
            Send(kept ? "SproutsBloom" : "SproutsGone", kept ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent,
                look.IsValid ? new LookTargets(look) : LookTargets.Invalid);
            Judge(kept ? 1 : -1);
        }

        // 창밖의 아이. 밤에 지붕 없는 곳에 음식을 내놓으면 먹고 갑니다.
        private void SpoonTick(int now)
        {
            if (now - lateStart > 7 * Day)
            {
                Send("SpoonCold", LetterDefOf.NegativeEvent, LookTargets.Invalid);
                Judge(-1);
                return;
            }

            Map map = StoryMap();
            if (map == null || GenLocalDate.HourOfDay(map) != 2)
            {
                return;
            }

            int day = GenLocalDate.DayOfYear(map);
            if (day == branchDay)
            {
                return;
            }

            branchDay = day;
            Thing food = map.listerThings.ThingsInGroup(ThingRequestGroup.FoodSource).Where(t => t.Spawned && t.def.category == ThingCategory.Item
                && !(t is Corpse) && t.def.IsNutritionGivingIngestible && !t.Position.Roofed(map) && map.areaManager.Home[t.Position])
                .RandomElementWithFallback();
            if (food == null)
            {
                return;
            }

            IntVec3 at = food.Position;
            food.SplitOff(1).Destroy();
            branchCount++;
            if (branchCount >= 2)
            {
                Send("SpoonFed", LetterDefOf.PositiveEvent, new TargetInfo(at, map));
                Judge(2);
            }
            else
            {
                Messages.Message("UntilIReturn_SpoonTaken".Translate(), new TargetInfo(at, map), MessageTypeDefOf.SilentInput, false);
            }
        }

        private void ResetBranches()
        {
            branchPlanned = traced = false;
            branchRoute = Route.None;
            branchCount = strayTicks = 0;
            branchDay = traceTick = -1;
        }

        private void ExposeBranches()
        {
            Scribe_Values.Look(ref branchPlanned, "branchPlanned");
            Scribe_Values.Look(ref traced, "traced");
            Scribe_Values.Look(ref branchRoute, "branchRoute");
            Scribe_Values.Look(ref branchCount, "branchCount");
            Scribe_Values.Look(ref branchDay, "branchDay", -1);
            Scribe_Values.Look(ref strayTicks, "strayTicks");
            Scribe_Values.Look(ref traceTick, "traceTick", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && !branchPlanned && lessons != null && lessons.Count > 0
                && (act == Act.Waiting || act == Act.Lesson))
            {
                PlanBranch(); // 이 사건이 없던 저장파일
            }
        }
    }

    // 약을 받을 때까지 기다리는 사람. 게임의 '물건 기다리기'를 그대로 씁니다(우클릭으로 건네기).
    public class LordJob_Plea : LordJob
    {
        private Pawn pawn;
        private IntVec3 spot;
        private int amount;

        public LordJob_Plea()
        {
        }

        public LordJob_Plea(Pawn pawn, IntVec3 spot, int amount)
        {
            this.pawn = pawn;
            this.spot = spot;
            this.amount = amount;
        }

        public override bool AddFleeToil => false;

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_WaitForItems wait = new LordToil_WaitForItems(pawn, ThingDefOf.MedicineIndustrial, amount, spot);
            LordToil_ExitMap leave = new LordToil_ExitMap(LocomotionUrgency.Jog, false, true);
            LordToil_ExitMapAndDefendSelf flee = new LordToil_ExitMapAndDefendSelf();
            graph.AddToil(wait);
            graph.StartingToil = wait;
            graph.AddToil(leave);
            graph.AddToil(flee);

            Transition paid = new Transition(wait, leave);
            paid.AddTrigger(new Trigger_Custom(_ => wait.HasAllRequestedItems));
            paid.AddPostAction(new TransitionAction_EndAllJobs());
            paid.AddPostAction(new TransitionAction_Custom(() => Story.Current.Notify_Plea(true)));
            graph.AddTransition(paid);

            Transition timeout = new Transition(wait, leave);
            timeout.AddTrigger(new Trigger_TicksPassed(GenDate.TicksPerDay * 3));
            timeout.AddPostAction(new TransitionAction_EndAllJobs());
            timeout.AddPostAction(new TransitionAction_Custom(() => Story.Current.Notify_Plea(false)));
            graph.AddTransition(timeout);

            Transition attacked = new Transition(wait, flee);
            attacked.AddTrigger(new Trigger_PawnHarmed(1f, false, Faction.OfPlayer));
            attacked.AddTrigger(new Trigger_BecamePlayerEnemy());
            attacked.AddPostAction(new TransitionAction_EndAllJobs());
            attacked.AddPostAction(new TransitionAction_Custom(() => Story.Current.Notify_Plea(false)));
            graph.AddTransition(attacked);
            return graph;
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref spot, "spot");
            Scribe_Values.Look(ref amount, "amount");
        }
    }

    public class PaleSprout : ThingWithComps
    {
        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.GetFloatMenuOptions(selPawn))
            {
                yield return option;
            }

            if (selPawn.CanReach(this, PathEndMode.Touch, Danger.Deadly))
            {
                yield return new FloatMenuOption("UntilIReturn_PullSprout".Translate(), () =>
                    selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(StoryDefOf.UntilIReturn_PullSprout, this), JobTag.Misc));
            }
        }
    }
}
