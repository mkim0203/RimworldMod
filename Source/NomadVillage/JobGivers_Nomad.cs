using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace NomadVillage
{
    // 근처 적과 교전. 가축과 전투를 못 하는 사람은 빠집니다.
    public class JobGiver_NomadFight : JobGiver_AIDefendPoint
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            return pawn.RaceProps.Animal || pawn.WorkTagIsDisabled(WorkTags.Violent) ? null : base.TryGiveJob(pawn);
        }
    }

    // 가장 먼저: 동료나 가축을 문 동물을 함께 공격하고, 적이 가까이 오면 하던 일을 멈추고 모닥불 앞에 모입니다.
    // 누군가 적과 맞서면 모두 그 사람 곁으로 달려가 함께 싸웁니다. 피신할 짐을 싸는 중에는 모이지 않습니다.
    public class JobGiver_NomadRally : ThinkNode_JobGiver
    {
        private const float HelpRadius = 40f;
        public const float EngageRadius = 30f;
        private const float SupportRadius = 8f;
        private const float GatherRadius = 10f;

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null || camp.Rushed)
            {
                return null;
            }

            if (pawn.WorkTagIsDisabled(WorkTags.Violent))
            {
                return camp.Alarm ? RunTo(pawn, camp.Yard, GatherRadius, 6, 240) : null;
            }

            Pawn beast = camp.Beast;
            if (beast != null && beast.Position.InHorDistOf(pawn.Position, HelpRadius) && pawn.CanReach(beast, PathEndMode.Touch, Danger.Deadly))
            {
                return JobMaker.MakeJob(NomadDefOf.NomadVillage_Hunt, beast);
            }

            // 적이 이미 가까우면 다음 순서(JobGiver_NomadFight)가 싸우게 합니다.
            if (!camp.Alarm || camp.EnemyNear(pawn.Position, EngageRadius))
            {
                return null;
            }

            Pawn front = camp.Front;
            return front == null ? RunTo(pawn, camp.Yard, GatherRadius, 6, 240) : RunTo(pawn, front.Position, SupportRadius, 6, 120);
        }

        // 이미 near칸 안에 있으면 null.
        private static Job RunTo(Pawn pawn, IntVec3 goal, float near, int spread, int recheckTicks)
        {
            if (pawn.Position.InHorDistOf(goal, near))
            {
                return null;
            }

            IntVec3 spot = CellFinder.RandomClosewalkCellNear(goal, pawn.Map, spread);
            if (!pawn.CanReach(spot, PathEndMode.OnCell, Danger.Deadly))
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Goto, spot);
            job.locomotionUrgency = LocomotionUrgency.Sprint;
            job.expiryInterval = recheckTicks;
            job.checkOverrideOnExpire = true;
            return job;
        }
    }

    // 마을 터로 가기와 짐 싸기: 식사·잠보다 먼저.
    public class JobGiver_NomadUrgent : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null)
            {
                return null;
            }

            if (camp.Phase == NomadPhase.Arrive)
            {
                return ArriveJob(pawn, camp);
            }

            if (camp.Phase != NomadPhase.Pack)
            {
                return null;
            }

            Pawn carrier = camp.Rushed ? null : camp.PackCarrier(pawn);
            Thing thing = camp.ThingToPack(pawn);
            if (thing != null)
            {
                Job pack = JobMaker.MakeJob(NomadDefOf.NomadVillage_Pack, thing, carrier);
                pack.count = thing.stackCount;
                return pack;
            }

            return carrier != null && LordJob_NomadVillage.HasCargo(pawn)
                ? JobMaker.MakeJob(NomadDefOf.NomadVillage_Pack, LocalTargetInfo.Invalid, carrier) : null;
        }

        public static Job ArriveJob(Pawn pawn, LordJob_NomadVillage camp)
        {
            if (pawn.Position.InHorDistOf(camp.Yard, 10f))
            {
                return null;
            }

            IntVec3 spot = CellFinder.RandomClosewalkCellNear(camp.Yard, pawn.Map, 6);
            if (!pawn.CanReach(spot, PathEndMode.OnCell, Danger.Deadly))
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Goto, spot);
            job.locomotionUrgency = LocomotionUrgency.Walk;
            job.expiryInterval = 1000;
            job.checkOverrideOnExpire = true;
            return job;
        }
    }

    // 맵 밖으로 나가기. 쓰러진 동료가 있으면 업고 갑니다.
    public class JobGiver_NomadExit : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null)
            {
                return null;
            }

            if (!camp.ExitCell.IsValid || !pawn.CanReach(camp.ExitCell, PathEndMode.OnCell, Danger.Deadly))
            {
                camp.RefreshExit();
            }

            Map map = pawn.Map;
            if ((!camp.ExitCell.IsValid || !CellFinder.TryFindRandomEdgeCellNearWith(camp.ExitCell, 6f, map,
                    c => c.Standable(map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly), out IntVec3 cell))
                && !RCellFinder.TryFindBestExitSpot(pawn, out cell, TraverseMode.ByPawn, false))
            {
                return null;
            }

            LocomotionUrgency urgency = camp.Rushed || camp.Hurrying ? LocomotionUrgency.Jog : LocomotionUrgency.Walk;
            Pawn fallen = pawn.RaceProps.Humanlike ? camp.FallenFor(pawn) : null;
            if (fallen != null)
            {
                Job carry = JobMaker.MakeJob(JobDefOf.Kidnap, fallen, cell); // 같은 편이면 게임이 구조로 다룹니다.
                carry.count = 1;
                carry.locomotionUrgency = LocomotionUrgency.Jog;
                return carry;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Goto, cell);
            job.exitMapOnArrival = true;
            job.locomotionUrgency = urgency;
            job.expiryInterval = 500;
            job.checkOverrideOnExpire = true;
            return job;
        }
    }

    // 식사(자기 것 → 창고 것 → 동료 것) → 요리 → 재료가 모자라거나 급하면 날것. 정착지 음식은 찾지 않습니다.
    public class JobGiver_NomadEat : ThinkNode_JobGiver
    {
        private const float HungryPercent = 0.35f;
        private const float StarvingPercent = 0.08f;
        public const int PantrySharers = 10; // 창고의 음식 더미 하나에서 동시에 챙길 수 있는 사람 수

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            Need_Food need = pawn.needs?.food;
            if (camp == null || need == null || need.CurLevelPercentage > HungryPercent)
            {
                return null;
            }

            Thing meal = Best(pawn, pawn, t => NomadUtility.IsReadyFood(pawn, t));
            if (meal != null)
            {
                return Ingest(pawn, meal);
            }

            Job take = TakeMealJob(pawn, camp);
            if (take != null)
            {
                return take;
            }

            meal = Shared(pawn, camp, t => NomadUtility.IsReadyFood(pawn, t));
            if (meal != null)
            {
                return Ingest(pawn, meal);
            }

            // 곧 식사가 나오면 기다리고, 굶주렸으면 기다리지 않습니다.
            if (need.CurLevelPercentage > StarvingPercent && !camp.Alarm)
            {
                Job cook = CookJob(pawn, camp);
                if (cook != null || camp.Cooking)
                {
                    return cook;
                }
            }

            Thing raw = Best(pawn, pawn, t => NomadUtility.IsEdible(pawn, t));
            if (raw != null)
            {
                return Ingest(pawn, raw);
            }

            Thing stored = camp.Pantry(pawn).FirstOrDefault(t => pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some, PantrySharers, 1) && Unclaimed(pawn, t) > 0);
            if (stored != null)
            {
                return PickUpJob(stored, Mathf.Min(Unclaimed(pawn, stored), FoodUtility.WillIngestStackCountOf(pawn, stored.def, stored.GetStatValue(StatDefOf.Nutrition))));
            }

            raw = Shared(pawn, camp, t => NomadUtility.IsEdible(pawn, t));
            if (raw != null)
            {
                return Ingest(pawn, raw);
            }

            Thing dropped = camp.Alarm ? null : camp.FoodOnGround(pawn);
            return dropped == null ? null : PickUpJob(dropped, 0);
        }

        // count가 0이면 더미째 줍습니다.
        public static Job PickUpJob(Thing food, int count)
        {
            Job job = JobMaker.MakeJob(NomadDefOf.NomadVillage_PickUp, food);
            job.count = count;
            return job;
        }

        public static Job TakeMealJob(Pawn pawn, LordJob_NomadVillage camp)
        {
            // 페미컨처럼 작은 음식은 한 끼만큼 챙깁니다. 같은 음식이면 한 끼가 다 남은 더미를 먼저 고릅니다.
            Thing meal = camp.Pantry(pawn).Where(t => !NomadUtility.IsRaw(t)).OrderByDescending(t => t.def.ingestible.preferability)
                .ThenByDescending(t => Mathf.Min(Portion(t), Unclaimed(pawn, t)))
                .FirstOrDefault(t => pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some, PantrySharers, 1) && Unclaimed(pawn, t) > 0);
            return meal == null ? null : PickUpJob(meal, Mathf.Min(Portion(meal), Unclaimed(pawn, meal)));
        }

        private static int Portion(Thing meal)
        {
            return Mathf.Max(1, Mathf.FloorToInt(0.9f / meal.GetStatValue(StatDefOf.Nutrition)));
        }

        // 더미에서 다른 사람이 챙기려고 예약한 몫을 뺀 개수. 이보다 많이 예약하면 오류가 납니다.
        public static int Unclaimed(Pawn pawn, Thing food)
        {
            return Mathf.Min(food.stackCount, pawn.Map.reservationManager.CanReserveStack(pawn, food, PantrySharers));
        }

        // 식사가 넉넉할 때 남는 재료는 오래가는 페미컨으로 만듭니다.
        public static Job PreserveJob(Pawn pawn, LordJob_NomadVillage camp)
        {
            Job job = camp.PantryNutrition(pawn, NomadUtility.IsRaw) < 2f || camp.EnoughPemmican ? null : CookJob(pawn, camp);
            if (job != null)
            {
                job.def = NomadDefOf.NomadVillage_Preserve;
            }

            return job;
        }

        // 요리는 한 번에 한 명만 합니다. 재료는 창고에 둔 것과 자기가 가진 것을 씁니다.
        public static Job CookJob(Pawn pawn, LordJob_NomadVillage camp)
        {
            Thing fire = camp.Campfire();
            if (fire == null || camp.Alarm || camp.Cooking || !camp.CanDo(pawn, NomadDefOf.Cooking) || !pawn.CanReserveAndReach(fire, PathEndMode.Touch, Danger.Some)
                || camp.PantryNutrition(pawn, NomadUtility.IsRaw) + NomadUtility.Nutrition(pawn, NomadUtility.IsRaw) < JobDriver_NomadCook.NutritionPerMeal)
            {
                return null;
            }

            Thing first = camp.Pantry(pawn).FirstOrDefault(NomadUtility.IsRaw);
            if (first != null && !pawn.CanReach(first, PathEndMode.Touch, Danger.Some))
            {
                return null;
            }

            return JobMaker.MakeJob(NomadDefOf.NomadVillage_Cook, fire, (first ?? fire).Position);
        }

        private static Job Ingest(Pawn pawn, Thing food)
        {
            Job job = JobMaker.MakeJob(JobDefOf.Ingest, food);
            job.count = FoodUtility.WillIngestStackCountOf(pawn, food.def, food.GetStatValue(StatDefOf.Nutrition));
            return job;
        }

        // 다른 사람이 먹으려고 예약한 음식은 뺍니다. 먹는 중인 사람의 남은 음식을 가져가면 예약이 겹쳐 오류가 납니다.
        private static Thing Best(Pawn holder, Pawn eater, System.Func<Thing, bool> filter)
        {
            return holder.inventory.innerContainer.Where(t => filter(t) && eater.CanReserve(t, 10, t.stackCount))
                .OrderByDescending(t => t.def.ingestible.preferability).ThenByDescending(t => t.stackCount).FirstOrDefault();
        }

        private static Thing Shared(Pawn pawn, LordJob_NomadVillage camp, System.Func<Thing, bool> filter)
        {
            Pawn giver = camp.People.Where(p => p != pawn && p.Position.InHorDistOf(pawn.Position, 30f))
                .OrderByDescending(p => NomadUtility.Nutrition(p, filter)).FirstOrDefault();
            Thing food = giver == null ? null : Best(giver, pawn, filter);
            if (food != null)
            {
                giver.inventory.innerContainer.TryTransferToContainer(food, pawn.inventory.innerContainer, Mathf.CeilToInt(food.stackCount / 2f), true);
            }

            return Best(pawn, pawn, filter);
        }
    }

    public class JobGiver_NomadSleep : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            Need_Rest rest = pawn.needs?.rest;
            if (camp == null || rest == null)
            {
                return null;
            }

            int hour = GenLocalDate.HourOfDay(pawn);
            bool night = hour >= 22 || hour < 5;
            if (rest.CurLevelPercentage > (night ? 0.8f : 0.28f))
            {
                return null;
            }

            Building_Bed bed = RestUtility.FindBedFor(pawn);
            if (bed != null)
            {
                return JobMaker.MakeJob(JobDefOf.LayDown, bed);
            }

            IntVec3 floor = camp.FloorSpot(pawn);
            if (floor.IsValid)
            {
                return JobMaker.MakeJob(JobDefOf.LayDown, floor);
            }

            IntVec3 spot = CellFinder.RandomClosewalkCellNear(camp.Yard, pawn.Map, 6, c => pawn.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Some));
            return JobMaker.MakeJob(JobDefOf.LayDown, spot);
        }
    }

    // 젖을 짜고 털을 깎습니다.
    public class JobGiver_NomadTendHerd : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null || camp.Alarm || camp.Phase != NomadPhase.Live || !camp.CanDo(pawn, WorkTypeDefOf.Handling))
            {
                return null;
            }

            Pawn animal = camp.Animals.Where(a => JobDriver_NomadTendHerd.FullComp(a) != null).OrderBy(a => a.Position.DistanceToSquared(pawn.Position))
                .FirstOrDefault(a => pawn.CanReserveAndReach(a, PathEndMode.Touch, Danger.Some));
            return animal == null ? null : JobMaker.MakeJob(NomadDefOf.NomadVillage_TendHerd, animal);
        }
    }

    // 가축이 많으면 도축하고, 건초를 만들고, 건초로 주변 동물을 길들입니다.
    public class JobGiver_NomadHusbandry : ThinkNode_JobGiver
    {
        private const float SearchRadius = 120f;
        private const float GrassRadius = 45f;
        private const int GrassPerTrip = 15;
        private const float MaxWildness = 0.8f;
        private const float MaxAngerChance = 0.05f;

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null || camp.Alarm || camp.Burning || camp.Phase != NomadPhase.Live)
            {
                return null;
            }

            if (camp.CanDo(pawn, WorkTypeDefOf.Handling))
            {
                Pawn surplus = pawn.WorkTagIsDisabled(WorkTags.Violent) ? null : camp.ToSlaughter(pawn);
                if (surplus != null)
                {
                    return JobMaker.MakeJob(NomadDefOf.NomadVillage_Slaughter, surplus);
                }

                Job tame = (camp.CanTame ? TameJob(pawn, camp, false) : null) ?? (camp.CanTameSmall ? TameJob(pawn, camp, true) : null);
                if (tame != null)
                {
                    return tame;
                }
            }

            return camp.NeedsHay && camp.CanDo(pawn, WorkTypeDefOf.PlantCutting) ? HayJob(pawn, camp) : null;
        }

        private static bool Allowed(IntVec3 cell, Map map)
        {
            return !cell.Fogged(map) && !map.areaManager.Home[cell] && map.zoneManager.ZoneAt(cell) == null;
        }

        private static Job TameJob(Pawn pawn, LordJob_NomadVillage camp, bool small)
        {
            Thing hay = camp.StoredHay();
            if (hay == null || hay.stackCount < LordJob_NomadVillage.HayFor(small) || !pawn.CanReach(hay, PathEndMode.Touch, Danger.Some))
            {
                return null;
            }

            Map map = pawn.Map;
            Pawn animal = map.mapPawns.AllPawnsSpawned
                .Where(p => p.RaceProps.Animal && p.Faction == null && !p.Downed && !p.InMentalState && !p.RaceProps.predator && !p.RaceProps.Insect
                    && NomadUtility.IsSmall(p) == small && (!small || p.RaceProps.meatDef != null) && p.RaceProps.manhunterOnTameFailChance <= MaxAngerChance
                    && p.RaceProps.CanEverEat(ThingDefOf.Hay) && p.Position.InHorDistOf(camp.Center, SearchRadius) && Allowed(p.Position, map)
                    && p.GetStatValue(StatDefOf.Wildness) <= MaxWildness && !map.designationManager.AllDesignationsOn(p).Any())
                .OrderBy(p => p.Position.DistanceToSquared(camp.Center)).Take(10)
                .FirstOrDefault(p => pawn.CanReserveAndReach(p, PathEndMode.Touch, Danger.Some));
            if (animal == null)
            {
                camp.DelayTaming(small);
                return null;
            }

            return JobMaker.MakeJob(NomadDefOf.NomadVillage_Tame, animal, hay);
        }

        private static Job HayJob(Pawn pawn, LordJob_NomadVillage camp)
        {
            Map map = pawn.Map;
            List<LocalTargetInfo> grass = map.listerThings.ThingsOfDef(ThingDefOf.Plant_Grass).Concat(map.listerThings.ThingsOfDef(NomadDefOf.Plant_TallGrass))
                .OfType<Plant>().Where(p => !p.sown && p.Growth >= 0.5f && !p.LeaflessNow && p.Position.InHorDistOf(camp.Center, GrassRadius)
                    && Allowed(p.Position, map) && !camp.Village.Contains(p.Position))
                .OrderBy(p => p.Position.DistanceToSquared(pawn.Position)).Take(GrassPerTrip * 2)
                .Where(p => pawn.CanReserveAndReach(p, PathEndMode.Touch, Danger.Some)).Take(GrassPerTrip)
                .Select(p => new LocalTargetInfo(p)).ToList();
            if (grass.Count < 5)
            {
                return null;
            }

            Job job = JobMaker.MakeJob(NomadDefOf.NomadVillage_MakeHay, grass[0], camp.Yard);
            job.targetQueueA = grass;
            return job;
        }
    }

    // 가진 물건을 창고에 넣기 → 떨어진 음식 줍기 → 식사 챙기기 → 요리 → 도축. 무리의 식량이 모자랄 때만 몇 명이 채집을 나갑니다. 사냥은 하지 않습니다.
    public class JobGiver_NomadGather : ThinkNode_JobGiver
    {
        private const float EnoughNutrition = 1.6f; // 1인당. 하루치 조금 넘게
        private const float UrgentNutrition = 0.4f; // 이보다 적으면 인원 제한 없이 모두 구하러 갑니다.
        private const float FullLoad = 1.5f;        // 이만큼 모으면 마을로 돌아갑니다(산딸기 30개).
        private const float NextPlantRadius = 20f;
        public const float SearchRadius = 120f;

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null || camp.Alarm || camp.Phase == NomadPhase.Arrive || camp.Phase == NomadPhase.Pack)
            {
                return null;
            }

            float supply = camp.NutritionPerPerson(pawn, false);
            float load = NomadUtility.Nutrition(pawn, NomadUtility.IsRaw);
            Thing carried = camp.Phase == NomadPhase.Live ? LordJob_NomadVillage.ToStore(pawn) : null;
            IntVec3 cell = carried != null ? camp.StoreCell(carried.def) : IntVec3.Invalid;
            if (cell.IsValid && pawn.CanReach(cell, PathEndMode.Touch, Danger.Some))
            {
                // 가까이에 더 딸 것이 있으면 마저 따고 돌아갑니다.
                Thing more = NomadUtility.IsRaw(carried) && load < FullLoad && supply < EnoughNutrition
                    ? FindPlant(pawn, camp, NextPlantRadius) ?? FindBush(pawn, camp, 0.999f, NextPlantRadius) : null;
                return more != null ? JobMaker.MakeJob(NomadDefOf.NomadVillage_Forage, more) : JobMaker.MakeJob(NomadDefOf.NomadVillage_Store, cell);
            }

            Pawn loaded = camp.Phase == NomadPhase.Live && !cell.IsValid && carried == null ? camp.CarrierWithGoods(pawn) : null;
            if (loaded != null)
            {
                return JobMaker.MakeJob(NomadDefOf.NomadVillage_TakeCargo, loaded);
            }

            Thing dropped = camp.FoodOnGround(pawn);
            if (dropped != null)
            {
                return JobGiver_NomadEat.PickUpJob(dropped, 0);
            }

            Job take = pawn.inventory.innerContainer.Any(t => NomadUtility.IsReadyFood(pawn, t)) ? null : JobGiver_NomadEat.TakeMealJob(pawn, camp);
            if (take != null)
            {
                return take;
            }

            // 치료에 쓸 약초가 떨어졌으면 창고에서 챙깁니다.
            Thing herbs = pawn.inventory.innerContainer.Any(t => t.def.IsMedicine) ? null : camp.StoredHerbs(pawn);
            if (herbs != null)
            {
                return JobGiver_NomadEat.PickUpJob(herbs, Mathf.Min(LordJob_NomadVillage.OwnHerbs, JobGiver_NomadEat.Unclaimed(pawn, herbs)));
            }

            Job cook = camp.NutritionPerPerson(pawn, true) < EnoughNutrition ? JobGiver_NomadEat.CookJob(pawn, camp)
                : camp.Phase == NomadPhase.Live ? JobGiver_NomadEat.PreserveJob(pawn, camp) : null;
            if (cook != null)
            {
                return cook;
            }

            Corpse game = camp.CanDo(pawn, NomadDefOf.Cooking) ? camp.GameToButcher(pawn) : null;
            if (game != null)
            {
                return JobMaker.MakeJob(NomadDefOf.NomadVillage_Butcher, game);
            }

            if (supply >= EnoughNutrition || Find.TickManager.TicksGame < camp.nextGatherSearchTick)
            {
                return null;
            }

            // 구하러 나가는 사람은 세 명에 한 명꼴.
            int foragers = camp.People.Count(p => p.CurJobDef == NomadDefOf.NomadVillage_Forage);
            if (supply >= UrgentNutrition && foragers >= Mathf.Max(1, camp.People.Count() / 3))
            {
                return null;
            }

            Plant plant = FindPlant(pawn, camp, 999f);
            if (plant != null)
            {
                return JobMaker.MakeJob(NomadDefOf.NomadVillage_Forage, plant);
            }

            // 열매가 없으면 야생 덤불에서 먹을 것을 조금씩 모읍니다. 덜 자란 덤불은 다 자란 것이 없을 때만(겨울).
            Thing bush = FindBush(pawn, camp, 0.999f, SearchRadius) ?? FindBush(pawn, camp, 0.5f, SearchRadius);
            if (bush != null)
            {
                return JobMaker.MakeJob(NomadDefOf.NomadVillage_Forage, bush);
            }

            // 채집을 못 하는 사람이 못 찾은 것은 무리 전체의 다음 찾기를 늦추지 않습니다.
            if (camp.CanDo(pawn, WorkTypeDefOf.PlantCutting))
            {
                camp.nextGatherSearchTick = Find.TickManager.TicksGame + 600;
            }

            return null;
        }

        private static bool Allowed(IntVec3 cell, Map map, LordJob_NomadVillage camp)
        {
            return cell.InHorDistOf(camp.Center, SearchRadius) && !cell.Fogged(map) && !map.areaManager.Home[cell] && map.zoneManager.ZoneAt(cell) == null;
        }

        private static Plant FindPlant(Pawn pawn, LordJob_NomadVillage camp, float radius)
        {
            Map map = pawn.Map;
            if (!camp.CanDo(pawn, WorkTypeDefOf.PlantCutting))
            {
                return null;
            }

            return map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant).OfType<Plant>()
                .Where(p => !p.sown && p.HarvestableNow && p.def.plant.harvestedThingDef?.IsNutritionGivingIngestible == true
                    && !p.def.plant.harvestedThingDef.IsDrug && pawn.WillEat(p.def.plant.harvestedThingDef)
                    && p.Position.InHorDistOf(pawn.Position, radius) && Allowed(p.Position, map, camp))
                .OrderBy(p => p.Position.DistanceToSquared(pawn.Position)).Take(15)
                .FirstOrDefault(p => pawn.CanReserveAndReach(p, PathEndMode.Touch, Danger.Some));
        }

        private static Thing FindBush(Pawn pawn, LordJob_NomadVillage camp, float minGrowth, float radius)
        {
            Map map = pawn.Map;
            return !camp.CanDo(pawn, WorkTypeDefOf.PlantCutting) ? null : GenClosest.ClosestThingReachable(pawn.Position, map,
                ThingRequest.ForDef(NomadDefOf.Plant_Bush), PathEndMode.Touch, TraverseParms.For(pawn, Danger.Some), radius,
                t => t is Plant p && NomadUtility.IsForageBush(p, minGrowth) && Allowed(p.Position, map, camp) && pawn.CanReserve(p));
        }
    }

    // 짐 풀기, 건물 짓기, 침낭 펴기, 머무는 동안 수리·재건설과 청소.
    public class JobGiver_NomadCamp : ThinkNode_JobGiver
    {
        private const int MaxCleaners = 2;
        private const int MaxCutters = 2;
        private const int DirtyEnough = 5; // 이만큼 더러울 때만 청소하러 갑니다.

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null || camp.Alarm)
            {
                return null;
            }

            switch (camp.Phase)
            {
                case NomadPhase.Unload:
                    Pawn carrier = camp.CarrierWithWood(pawn);
                    return carrier == null ? null : JobMaker.MakeJob(NomadDefOf.NomadVillage_Unload, carrier);
                case NomadPhase.Build:
                    return (camp.CanDo(pawn, WorkTypeDefOf.Construction) ? BuildJob(pawn, camp) : null) ?? CutTreeJob(pawn, camp);
                case NomadPhase.Furnish:
                    return BedJob(pawn, camp);
                case NomadPhase.Live:
                    return BedJob(pawn, camp) ?? CutTreeJob(pawn, camp) ?? RepairJob(pawn, camp) ?? CleanJob(pawn, camp);
                default:
                    return null;
            }
        }

        private static Job BuildJob(Pawn pawn, LordJob_NomadVillage camp)
        {
            int tooMuch = int.MaxValue; // 나무가 모자라면 더 싼 것만 살펴봅니다.
            foreach (PlanItem item in camp.Missing().ToList())
            {
                int cost = item.WoodCost;
                if (cost >= tooMuch || !pawn.CanReserveAndReach(item.cell, PathEndMode.Touch, Danger.Some))
                {
                    continue;
                }

                Thing wood = camp.WoodFor(pawn, cost);
                if (wood != null)
                {
                    return MaterialJob(item.cell, wood, cost);
                }

                tooMuch = cost;
            }

            return null;
        }

        // 수리 → 부서진 것 다시 짓기(나무) → 없어진 침낭 만들기(가죽). 세 명에 한 명까지만 합니다. 마을 근처에 나무가 있어야 합니다.
        private static Job RepairJob(Pawn pawn, LordJob_NomadVillage camp)
        {
            if (camp.Burning || !camp.CanDo(pawn, WorkTypeDefOf.Construction))
            {
                return null;
            }

            int workers = camp.People.Count(p => p != pawn && (p.CurJobDef == JobDefOf.Repair || p.CurJobDef == NomadDefOf.NomadVillage_Build));
            if (workers >= Mathf.Max(1, camp.People.Count() / 3))
            {
                return null;
            }

            if (camp.HasRepairWood(pawn))
            {
                Thing part = StatDefOf.ConstructionSpeed.Worker.IsDisabledFor(pawn) ? null
                    : camp.DamagedParts(pawn).FirstOrDefault(t => pawn.CanReserveAndReach(t, PathEndMode.Touch, Danger.Some));
                Job job = part != null ? JobMaker.MakeJob(JobDefOf.Repair, part) : BuildJob(pawn, camp);
                if (job != null)
                {
                    return job;
                }
            }

            IntVec3 cell = camp.MissingBeds().Where(c => pawn.CanReserveAndReach(c, PathEndMode.Touch, Danger.Some)).DefaultIfEmpty(IntVec3.Invalid).First();
            Thing leather = cell.IsValid ? camp.LeatherFor(pawn, ThingDefOf.Bedroll.CostStuffCount) : null;
            return leather == null ? null : MaterialJob(cell, leather, ThingDefOf.Bedroll.CostStuffCount);
        }

        // 울타리 안의 나무와, 목재가 모자랄 때 마을 둘레의 나무 베기. 한 번에 두 명까지.
        private static Job CutTreeJob(Pawn pawn, LordJob_NomadVillage camp)
        {
            if (camp.Burning || !camp.CanDo(pawn, WorkTypeDefOf.PlantCutting)
                || camp.People.Count(p => p != pawn && p.CurJobDef == NomadDefOf.NomadVillage_CutTree) >= MaxCutters)
            {
                return null;
            }

            Plant tree = camp.TreesToCut().OrderBy(t => t.Position.DistanceToSquared(pawn.Position))
                .FirstOrDefault(t => pawn.CanReserveAndReach(t, PathEndMode.Touch, Danger.Some));
            return tree == null ? null : JobMaker.MakeJob(NomadDefOf.NomadVillage_CutTree, tree);
        }

        private static Job CleanJob(Pawn pawn, LordJob_NomadVillage camp)
        {
            if (camp.Burning || !camp.CanDo(pawn, WorkTypeDefOf.Cleaning)
                || camp.People.Count(p => p != pawn && p.CurJobDef == NomadDefOf.NomadVillage_Clean) >= MaxCleaners)
            {
                return null;
            }

            List<Thing> dirt = camp.Dirt();
            if (dirt.Count < DirtyEnough && camp.Village.LotAt(pawn.Position)?.Roofed != true)
            {
                return null;
            }

            Thing target = dirt.OrderBy(t => t.Position.DistanceToSquared(pawn.Position))
                .FirstOrDefault(t => pawn.CanReserveAndReach(t, PathEndMode.Touch, Danger.Some));
            return target == null ? null : JobMaker.MakeJob(NomadDefOf.NomadVillage_Clean, target);
        }

        private static Job MaterialJob(IntVec3 cell, Thing material, int count)
        {
            Job job = JobMaker.MakeJob(NomadDefOf.NomadVillage_Build, cell, material);
            job.count = count;
            return job;
        }

        private static Job BedJob(Pawn pawn, LordJob_NomadVillage camp)
        {
            bool carrying = LordJob_NomadVillage.PackedBedIn(pawn) != null;
            Thing source = carrying ? null : camp.PackedBedSource();
            if (!carrying && (source == null || !pawn.CanReach(source, PathEndMode.Touch, Danger.Some)))
            {
                return null;
            }

            IntVec3 cell = camp.MissingBeds().Where(c => pawn.CanReserveAndReach(c, PathEndMode.Touch, Danger.Some)).DefaultIfEmpty(IntVec3.Invalid).First();
            if (!cell.IsValid)
            {
                return null;
            }

            return carrying ? JobMaker.MakeJob(NomadDefOf.NomadVillage_PlaceBed, cell) : JobMaker.MakeJob(NomadDefOf.NomadVillage_PlaceBed, cell, source);
        }
    }

    // ---- 가축 ----

    // 마을 터로 따라가고, 낮에는 울타리 밖으로 나가 풀을 뜯고, 밤에는 울타리 안으로 들어갑니다.
    public class JobGiver_HerdMove : ThinkNode_JobGiver
    {
        private const float StrayDistance = 25f; // 방목이 끝나고 울타리에서 이보다 멀면 돌아옵니다.

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null)
            {
                return null;
            }

            if (camp.Phase == NomadPhase.Arrive)
            {
                return JobGiver_NomadUrgent.ArriveJob(pawn, camp);
            }

            Lot here = camp.Village.LotAt(pawn.Position);
            IntVec3 spot;
            if (camp.IsCatch(pawn))
            {
                // 잡아 온 작은 동물은 마을로 와서 도축을 기다립니다.
                if (pawn.Position.InHorDistOf(camp.Yard, 8f))
                {
                    Job wait = JobMaker.MakeJob(JobDefOf.Wait);
                    wait.expiryInterval = 300;
                    return wait;
                }

                spot = CellFinder.RandomClosewalkCellNear(camp.Yard, pawn.Map, 5);
                if (!pawn.CanReach(spot, PathEndMode.OnCell, Danger.Deadly))
                {
                    return null;
                }
            }
            else if (camp.PenTime)
            {
                CellRect inside = camp.Village.Pen.rect.ContractedBy(1);
                if (inside.Contains(pawn.Position) || !inside.Cells.Where(c => c.Standable(pawn.Map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly))
                        .TryRandomElement(out spot))
                {
                    return null;
                }
            }
            else if (camp.HerdSpot.IsValid)
            {
                // 목동을 따라 풀밭으로 갑니다.
                IntVec3 pasture = camp.HerdSpot;
                if (pawn.Position.InHorDistOf(pasture, 14f) || !CellFinder.TryFindRandomCellNear(pasture, pawn.Map, 10,
                        c => CellAllowed(pawn, c) && c.Standable(pawn.Map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly), out spot))
                {
                    return null;
                }
            }
            else if (!pawn.Position.InHorDistOf(camp.Village.Pen.rect.CenterCell, StrayDistance))
            {
                if (!camp.TryFindPasture(pawn, out spot))
                {
                    return null;
                }
            }
            else if (here == null || here.kind == LotKind.Plaza || !camp.TryFindPasture(pawn, out spot))
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Goto, spot);
            job.locomotionUrgency = LocomotionUrgency.Walk;
            return job;
        }

        // 지금 가축이 있어도 되는 칸: 밤에는 울타리 안, 낮에는 마을 건물 밖.
        public static bool CellAllowed(Pawn pawn, IntVec3 cell)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null)
            {
                return true;
            }

            CellRect inside = camp.Village.Pen.rect.ContractedBy(1);
            return camp.PenTime && inside.Contains(pawn.Position) ? inside.Contains(cell) : !camp.Village.Contains(cell);
        }
    }

    // 가축은 야생 풀만 뜯습니다(심은 작물·구역·생활 구역 제외).
    public class JobGiver_HerdGraze : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            Need_Food need = pawn.needs?.food;
            if (need == null || need.CurLevelPercentage > 0.6f)
            {
                return null;
            }

            Map map = pawn.Map;
            IntVec3 pasture = NomadUtility.JobOf(pawn)?.HerdSpot ?? IntVec3.Invalid;
            Thing grass = GenClosest.ClosestThingReachable(pawn.Position, map, ThingRequest.ForGroup(ThingRequestGroup.Plant), PathEndMode.Touch,
                TraverseParms.For(pawn), 25f, t => t is Plant p && Grazeable(p) && (!pasture.IsValid || p.Position.InHorDistOf(pasture, 14f))
                    && JobGiver_HerdMove.CellAllowed(pawn, p.Position) && !map.areaManager.Home[p.Position]
                    && map.zoneManager.ZoneAt(p.Position) == null && pawn.WillEat(p) && pawn.CanReserve(p));
            if (grass == null)
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Ingest, grass);
            job.count = 1;
            return job;
        }

        public static bool Grazeable(Plant p)
        {
            return !p.sown && p.IngestibleNow && p.def != ThingDefOf.Plant_GrassAnima && !p.def.plant.IsTree;
        }
    }

    public class JobGiver_HerdWander : JobGiver_WanderNearDutyLocation
    {
        protected override IntVec3 GetWanderRoot(Pawn pawn)
        {
            IntVec3 pasture = NomadUtility.JobOf(pawn)?.HerdSpot ?? IntVec3.Invalid;
            return pasture.IsValid ? pasture : base.GetWanderRoot(pawn);
        }

        public JobGiver_HerdWander()
        {
            wanderDestValidator = (pawn, cell, root) => JobGiver_HerdMove.CellAllowed(pawn, cell);
        }
    }

    // 잘 자리가 집이나 창고 안이면 지금 있는 곳에서 잡니다.
    public class JobGiver_HerdRest : JobGiver_GetRest
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            // 게임 기본 행동은 피곤하지 않아도 자므로, 밤이거나 졸릴 때만 재웁니다.
            int hour = GenLocalDate.HourOfDay(pawn);
            Need_Rest rest = pawn.needs?.rest;
            if (rest == null || rest.CurLevelPercentage > (hour >= 20 || hour < 6 ? 0.8f : 0.28f))
            {
                return null;
            }

            Job job = base.TryGiveJob(pawn);
            return job == null || JobGiver_HerdMove.CellAllowed(pawn, job.targetA.Cell) ? job : JobMaker.MakeJob(JobDefOf.LayDown, pawn.Position);
        }
    }
}
