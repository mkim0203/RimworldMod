using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;

namespace FrontierRaids
{
    // 습격 24 (2026-12-31 사용자 요청, docs/tasks/RAID24.md): 굶주린 포식자(요청 이름 "자연 거부자").
    //   부족민 무리가 중립으로 걸어 들어와 2일 동안 맵의 풀과 나무를 먹어 없애고 떠납니다.
    //   첫 1일은 야생 풀·나무만, 2일째부터는 재배 작물을 먼저 먹습니다(닫힌 문도 열고 들어감).
    //   공격받으면 무리 전체가 2배 속도로 먹습니다. 반격하거나 도망가지 않습니다.
    //   그때부터 날짜와 상관없이 정착지의 음식과 요리 재료를 먼저 훔쳐 먹고, 없으면 재배 작물, 그다음 야생 식물을 먹습니다.
    //   유전자는 주지 않고 같은 효과를 상태 FrontierRaids_DevouringFrenzy로 줍니다. 종족은 세력 Def의 xenotypeSet에서 무작위.
    public class IncidentWorker_RaidFloraDevourers : IncidentWorker_FrontierRaid
    {
        public const string FactionDefName = "FrontierRaids_FloraDevourers";
        private const float PointsPerPawn = 100f;
        private const int MinPawns = 3;
        private const int MaxPawns = 20;
        private const int MinPlants = 30;

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return base.CanFireNowSub(parms) && parms.target is Map map && CanHappenOn(map);
        }

        public override string ManualFailReason(Map map)
        {
            if (AlreadyHere(map))
            {
                return "FrontierRaids_FloraDevourersFailActive".Translate();
            }

            return CanHappenOn(map) ? null : "FrontierRaids_FloraDevourersFailNoPlants".Translate().ToString();
        }

        private static bool AlreadyHere(Map map)
        {
            return map.lordManager.lords.Any(l => l.LordJob is LordJob_FloraDevourers);
        }

        private static bool CanHappenOn(Map map)
        {
            if (map.Biome.inVacuum || AlreadyHere(map))
            {
                return false;
            }

            int count = 0;
            foreach (Thing thing in map.listerThings.ThingsInGroup(ThingRequestGroup.Plant))
            {
                if (FloraDevourerUtility.IsEdible(thing as Plant) && ++count >= MinPlants)
                {
                    return true;
                }
            }

            return false;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null || !CanHappenOn(map))
            {
                return false;
            }

            Faction faction = GetOrCreateFaction();
            if (faction == null
                || !CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReachColony(c),
                    map, CellFinder.EdgeRoadChance_Neutral, out IntVec3 entry))
            {
                return false;
            }

            PawnKindDef archer = DefDatabase<PawnKindDef>.GetNamed("Tribal_Archer");
            PawnKindDef warrior = DefDatabase<PawnKindDef>.GetNamed("Tribal_Warrior");
            int count = Mathf.Clamp(Mathf.RoundToInt(parms.points / PointsPerPawn), MinPawns, MaxPawns);
            List<Pawn> pawns = new List<Pawn>();
            for (int i = 0; i < count; i++)
            {
                pawns.Add(SpawnDevourer(Rand.Bool ? archer : warrior, faction, entry, map));
            }

            LordMaker.MakeNewLord(faction, new LordJob_FloraDevourers(), map, pawns);

            Find.LetterStack.ReceiveLetter("FrontierRaids_FloraDevourersLetterLabel".Translate(),
                "FrontierRaids_FloraDevourersLetterText".Translate(), LetterDefOf.ThreatSmall, new LookTargets(pawns), faction);
            return true;
        }

        // 습격 25처럼 전에 살아서 떠난 부족민을 먼저 다시 데려오고, 모자란 만큼만 새로 만듭니다(발생 순간 멈춤과 월드 폰 누적 줄이기).
        private static Pawn SpawnDevourer(PawnKindDef kind, Faction faction, IntVec3 entry, Map map)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer,
                tile: map.Tile, canGeneratePawnRelations: false, minChanceToRedressWorldPawn: 1f,
                developmentalStages: DevelopmentalStage.Adult, dontGiveWeapon: true)
                { RedressValidator = IncidentWorker_RaidPoachers.FitToReturn });
            pawn.equipment?.DestroyAllEquipment(); // 다시 온 사람이 무기를 들고 있어도 맨손으로 오게 합니다.

            // 지난번 포식 광기가 남아 있으면 지우고 새로 줘서 항상 2일을 채웁니다.
            HediffDef frenzy = DefDatabase<HediffDef>.GetNamed("FrontierRaids_DevouringFrenzy");
            Hediff old = pawn.health.hediffSet.GetFirstHediffOfDef(frenzy);
            if (old != null)
            {
                pawn.health.RemoveHediff(old);
            }

            pawn.health.AddHediff(frenzy);
            GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(entry, map, 8), map);
            return pawn;
        }

        // 습격 18 사절 세력처럼 게임에 하나만 만들어 재사용. 올 때마다 플레이어와 중립으로 되돌립니다.
        private static Faction GetOrCreateFaction()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(FactionDefName);
            if (def == null)
            {
                return null;
            }

            Faction faction = Find.FactionManager.FirstFactionOfDef(def);
            if (faction == null)
            {
                faction = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def, default, true));
                Find.FactionManager.Add(faction);
            }

            if (faction.RelationKindWith(Faction.OfPlayer) != FactionRelationKind.Neutral || faction.GoodwillWith(Faction.OfPlayer) != 0)
            {
                faction.SetRelation(new FactionRelation(Faction.OfPlayer, FactionRelationKind.Neutral) { baseGoodwill = 0 });
            }

            return faction;
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
        }
    }

    public static class FloraDevourerUtility
    {
        private const int GrassTicks = 30;
        private const int CropTicks = 120;
        private const int TreeTicks = 360;
        private const float LocalSearchRadius = 6f;
        private const float FoodPortionNutrition = 0.9f;
        private const float FoodSpeed = 2f;
        public const int MaxFoodEaters = 10;

        // 영혼나무·가우란렌·폴룩스 같은 특수 나무(TreeCategory.Super)는 먹지 않습니다.
        public static bool IsEdible(Plant plant)
        {
            return plant != null && plant.Spawned && !plant.Destroyed && plant.def.plant.treeCategory != TreeCategory.Super;
        }

        // 재배 작물: 플레이어가 심은 식물(재배 구역, 수경 재배기, 화분)이거나 그 자리에서 기르기로 한 식물.
        public static bool IsCultivated(Plant plant)
        {
            return plant.sown || plant.IsCrop;
        }

        // 2026-12-31 사용자 결정: 풀 0.5초, 다 자란 작물 2초, 다 자란 나무 6초. 작물과 나무는 성장 비율만큼 줄어듭니다.
        public static float EatTicks(Plant plant)
        {
            if (plant.def.plant.IsTree)
            {
                return TreeTicks * plant.Growth;
            }

            return IsCultivated(plant) ? CropTicks * plant.Growth : GrassTicks;
        }

        public static Plant FindPlant(Pawn pawn, bool cultivated)
        {
            Map map = pawn.Map;

            bool Valid(Thing t)
            {
                return t is Plant plant && IsEdible(plant) && IsCultivated(plant) == cultivated
                    && !plant.Position.Fogged(map) && !plant.IsBurning() && pawn.CanReserve(plant);
            }

            // 대부분 바로 옆에 먹을 것이 있으므로 가까운 칸부터 보고, 없을 때만 맵 전체에서 찾습니다.
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(pawn.Position, LocalSearchRadius, true))
            {
                if (cell.InBounds(map) && cell.GetPlant(map) is Plant near && Valid(near)
                    && pawn.CanReach(near, PathEndMode.Touch, Danger.Some))
                {
                    return near;
                }
            }

            return GenClosest.ClosestThing_Global_Reachable(pawn.Position, map, map.listerThings.ThingsInGroup(ThingRequestGroup.Plant),
                PathEndMode.Touch, TraverseParms.For(pawn, Danger.Some), 9999f, Valid) as Plant;
        }

        // 훔쳐 먹는 음식: 사람이 먹을 수 있는 요리와 요리 재료. 술·약물, 시체, 건초는 제외합니다.
        public static bool IsStealableFood(Thing thing)
        {
            return thing.def.category == ThingCategory.Item && thing.def.IsNutritionGivingIngestible
                && thing.def.ingestible.HumanEdible && !thing.def.IsDrug && !(thing is Corpse);
        }

        // 한 번에 먹는 양: 정착민의 한 끼(요리 1개, 재료는 영양 0.9만큼).
        public static int FoodPortion(Thing food)
        {
            float nutrition = Mathf.Max(food.GetStatValue(StatDefOf.Nutrition), 0.01f);
            int count = Mathf.Clamp(Mathf.CeilToInt(FoodPortionNutrition / nutrition), 1, Mathf.Max(1, food.def.ingestible.maxNumToIngestAtOnce));
            return Mathf.Min(count, food.stackCount);
        }

        // 2027-01-01 사용자 결정: 일반 정착민보다 2배 빠르게(같은 양에 절반 시간). 공격받은 뒤에만 먹으므로 식물의 2배 속도를 또 곱하지 않습니다.
        public static float FoodTicks(Pawn pawn, Thing food)
        {
            float speed = food.def.ingestible.useEatingSpeedStat ? Mathf.Max(pawn.GetStatValue(StatDefOf.EatingSpeed), 0.1f) : 1f;
            return food.def.ingestible.baseIngestTicks / (speed * FoodSpeed);
        }

        // 정착지의 음식: 저장 구역·선반에 있거나 거주 구역 안에 놓인 것.
        public static Thing FindFood(Pawn pawn)
        {
            Map map = pawn.Map;

            bool Valid(Thing t)
            {
                return IsStealableFood(t) && !t.Position.Fogged(map) && !t.IsBurning()
                    && (t.IsInAnyStorage() || map.areaManager.Home[t.Position])
                    && pawn.CanReserve(t, MaxFoodEaters, FoodPortion(t));
            }

            return GenClosest.ClosestThing_Global_Reachable(pawn.Position, map,
                map.listerThings.ThingsInGroup(ThingRequestGroup.FoodSourceNotPlantOrTree),
                PathEndMode.Touch, TraverseParms.For(pawn, Danger.Some), 9999f, Valid);
        }    }

    public class LordJob_FloraDevourers : LordJob
    {
        public const int CropsAfterTicks = GenDate.TicksPerDay;
        public const int StayTicks = GenDate.TicksPerDay * 2;
        private const int NeedsInterval = 1000;
        private const int SearchCooldownTicks = 600;
        private const int LeaveWhenEmptyTicks = 2500;

        private int startTick = -1;
        private int lastFoundTick;
        private bool cropsOpen;
        private bool provoked;
        private bool indoorWarned;

        // 찾지 못한 종류는 잠시 다시 찾지 않습니다(맵 전체 검색 반복 방지). 저장할 필요 없음.
        private int nextCropSearchTick;
        private int nextWildSearchTick;
        private int nextFoodSearchTick;

        public bool Provoked => provoked;
        public override bool AddFleeToil => false;
        public override bool GuiltyOnDowned => false;

        // 2일째부터, 또는 공격받은 뒤에는 정착지의 닫힌 문도 열고 들어갑니다.
        public override bool CanOpenAnyDoor(Pawn p)
        {
            return cropsOpen;
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_FloraDevourers eat = new LordToil_FloraDevourers();
            graph.StartingToil = eat;
            LordToil_ExitMap leave = new LordToil_ExitMap(LocomotionUrgency.Walk, false, true);
            graph.AddToil(leave);

            Transition done = new Transition(eat, leave);
            done.AddTrigger(new Trigger_TicksPassed(StayTicks));
            done.AddTrigger(new Trigger_Custom(_ => NothingLeft));
            done.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(done);
            return graph;
        }

        // 2일째에도 먹을 것을 한동안 못 찾으면 일찍 떠납니다. 첫날은 작물을 기다리며 배회합니다.
        private bool NothingLeft => cropsOpen && Find.TickManager.TicksGame - lastFoundTick > LeaveWhenEmptyTicks;

        public override void LordJobTick()
        {
            int now = Find.TickManager.TicksGame;
            if (startTick < 0)
            {
                startTick = now;
                lastFoundTick = now;
            }

            if (!cropsOpen && now - startTick >= CropsAfterTicks)
            {
                OpenSettlement();
            }

            bool fillNeeds = now % NeedsInterval == 0;
            foreach (Pawn pawn in lord.ownedPawns)
            {
                // 근접 공격을 받아도 반격하지 않고 계속 먹게 합니다(JobGiver_ReactToCloseMeleeThreat가 이 값을 봄).
                pawn.mindState.meleeThreat = null;
                if (fillNeeds)
                {
                    // 먹기만 하도록 배고픔과 졸음을 채웁니다.
                    if (pawn.needs?.food != null)
                    {
                        pawn.needs.food.CurLevelPercentage = 1f;
                    }

                    if (pawn.needs?.rest != null)
                    {
                        pawn.needs.rest.CurLevelPercentage = 1f;
                    }
                }
            }
        }

        private void OpenSettlement()
        {
            cropsOpen = true;
            lastFoundTick = Find.TickManager.TicksGame;
            foreach (Pawn pawn in lord.ownedPawns)
            {
                Map.reachability.ClearCacheFor(pawn); // 문을 못 연다고 기억한 경로 결과를 지웁니다.
            }
        }

        // 음식은 먹는 데 오래 걸리므로, 먹는 동안 먹을 것이 없다고 보고 떠나지 않게 합니다.
        public void Notify_EatingFood()
        {
            lastFoundTick = Find.TickManager.TicksGame;
        }

        // 공격받은 뒤에만 정착지의 음식을 노립니다.
        public Thing NextFood(Pawn pawn)
        {
            int now = Find.TickManager.TicksGame;
            if (!provoked || now < nextFoodSearchTick)
            {
                return null;
            }

            Thing food = FloraDevourerUtility.FindFood(pawn);
            if (food == null)
            {
                nextFoodSearchTick = now + SearchCooldownTicks;
            }
            else
            {
                lastFoundTick = now;
            }

            return food;
        }

        public Plant NextPlant(Pawn pawn)
        {
            int now = Find.TickManager.TicksGame;
            Plant plant = null;
            if (cropsOpen && now >= nextCropSearchTick)
            {
                plant = FloraDevourerUtility.FindPlant(pawn, true);
                if (plant == null)
                {
                    nextCropSearchTick = now + SearchCooldownTicks;
                }
                else
                {
                    WarnIfIndoor(plant);
                }
            }

            if (plant == null && now >= nextWildSearchTick)
            {
                plant = FloraDevourerUtility.FindPlant(pawn, false);
                if (plant == null)
                {
                    nextWildSearchTick = now + SearchCooldownTicks;
                }
            }

            if (plant != null)
            {
                lastFoundTick = now;
            }

            return plant;
        }

        // 실내 작물을 처음 노릴 때 한 번만 알립니다.
        private void WarnIfIndoor(Plant plant)
        {
            Room room = plant.GetRoom();
            if (indoorWarned || room == null || room.PsychologicallyOutdoors)
            {
                return;
            }

            indoorWarned = true;
            Messages.Message("FrontierRaids_FloraDevourersIndoor".Translate(), new LookTargets(plant), MessageTypeDefOf.NegativeEvent, false);
        }

        public void Notify_Attacked(DamageInfo dinfo)
        {
            if (dinfo.Instigator == null || dinfo.Instigator.Faction == lord.faction)
            {
                return;
            }

            provoked = true;
            if (!cropsOpen)
            {
                OpenSettlement();
            }

            // [해석] 플레이어가 공격하면 적대로 바뀌어 정착민과 포탑이 알아서 공격합니다. 이들은 계속 먹기만 합니다.
            if (dinfo.Instigator.Faction == Faction.OfPlayer && !lord.faction.HostileTo(Faction.OfPlayer))
            {
                lord.faction.SetRelationDirect(Faction.OfPlayer, FactionRelationKind.Hostile, false, null, null);
                Messages.Message("FrontierRaids_FloraDevourersProvoked".Translate(), new LookTargets(lord.ownedPawns),
                    MessageTypeDefOf.NegativeEvent, false);
            }
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref startTick, "startTick", -1);
            Scribe_Values.Look(ref lastFoundTick, "lastFoundTick");
            Scribe_Values.Look(ref cropsOpen, "cropsOpen");
            Scribe_Values.Look(ref provoked, "provoked");
            Scribe_Values.Look(ref indoorWarned, "indoorWarned");
        }
    }

    // 2일짜리 상태. 효과 수치는 HediffDef에 있고, 폰의 종족과 유전자는 건드리지 않습니다.
    // 정착지가 이 능력을 얻지 못하게 하는 것이 목적이므로(2027-01-01 사용자), 쓰러지거나 수감·노예·영입되면 2일을 기다리지 않고 바로 사라집니다.
    public class Hediff_DevouringFrenzy : HediffWithComps
    {
        public override bool ShouldRemove => base.ShouldRemove || pawn.Downed || pawn.IsPrisonerOfColony || pawn.IsSlaveOfColony
            || pawn.Faction == Faction.OfPlayer;
    }

    public class LordToil_FloraDevourers : LordToil
    {
        public override bool AllowSatisfyLongNeeds => false;

        public override void UpdateAllDuties()
        {
            DutyDef duty = DefDatabase<DutyDef>.GetNamed("FrontierRaids_DevourFlora");
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = new PawnDuty(duty);
            }
        }

        public override void Notify_PawnDamaged(Pawn victim, DamageInfo dinfo)
        {
            base.Notify_PawnDamaged(victim, dinfo);
            (lord.LordJob as LordJob_FloraDevourers)?.Notify_Attacked(dinfo);
        }
    }

    public class JobGiver_DevourFlora : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (!(pawn.lord?.LordJob is LordJob_FloraDevourers lordJob))
            {
                return null;
            }

            Thing food = lordJob.NextFood(pawn);
            if (food != null)
            {
                Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("FrontierRaids_DevourFood"), food);
                job.count = FloraDevourerUtility.FoodPortion(food);
                return job;
            }

            Plant plant = lordJob.NextPlant(pawn);            return plant == null ? null : JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("FrontierRaids_DevourPlant"), plant);
        }
    }

    // 식물 하나를 통째로 먹어 없앱니다. 사람은 원래 풀·나무를 먹지 못해 게임의 먹기 작업(Ingest)을 쓰지 않습니다.
    public class JobDriver_DevourPlant : JobDriver
    {
        private const float ProvokedSpeed = 2f;

        private float eaten;

        private Plant Plant => job.targetA.Thing as Plant;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil eat = ToilMaker.MakeToil("DevourPlant");
            eat.defaultCompleteMode = ToilCompleteMode.Never;
            eat.tickIntervalAction = delta =>
            {
                Plant plant = Plant;
                pawn.rotationTracker.FaceTarget(plant);
                bool provoked = (pawn.lord?.LordJob as LordJob_FloraDevourers)?.Provoked == true;
                eaten += delta * (provoked ? ProvokedSpeed : 1f);
                if (eaten >= FloraDevourerUtility.EatTicks(plant))
                {
                    plant.Destroy();
                    ReadyForNextToil();
                }
            };
            eat.WithEffect(DefDatabase<EffecterDef>.GetNamed("EatVegetarian"), TargetIndex.A);
            eat.PlaySustainerOrSound(DefDatabase<SoundDef>.GetNamed("RawVegetable_Eat"));
            yield return eat;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref eaten, "eaten");
        }
    }

    // 정착지의 음식을 그 자리에서 한 끼만큼 먹어 없앱니다. 배고픔은 무리가 따로 채우므로 게임의 먹기 작업(Ingest)을 쓰지 않습니다.
    public class JobDriver_DevourFood : JobDriver
    {
        private float eaten;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, FloraDevourerUtility.MaxFoodEaters, job.count, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil eat = ToilMaker.MakeToil("DevourFood");
            eat.defaultCompleteMode = ToilCompleteMode.Never;
            eat.tickIntervalAction = delta =>
            {
                Thing food = TargetThingA;
                pawn.rotationTracker.FaceTarget(food);
                (pawn.lord?.LordJob as LordJob_FloraDevourers)?.Notify_EatingFood();
                eaten += delta;
                if (eaten >= FloraDevourerUtility.FoodTicks(pawn, food))
                {
                    food.SplitOff(Mathf.Min(job.count, food.stackCount)).Destroy();
                    ReadyForNextToil();
                }
            };
            eat.WithEffect(() => TargetThingA?.def.ingestible?.ingestEffect, TargetIndex.A);
            eat.PlaySustainerOrSound(() => TargetThingA?.def.ingestible?.ingestSound);
            yield return eat;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref eaten, "eaten");
        }
    }}
