using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace AnimaPilgrims
{
    // 마지막 의식을 이끄는 장로: 싸움보다도 먼저.
    public class JobGiver_PilgrimFinale : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobOf(pawn);
            return camp != null && camp.FinaleLeader == pawn && camp.TreeAlive && pawn.CanReach(camp.tree, PathEndMode.Touch, Danger.Deadly)
                ? JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Finale, camp.tree, PilgrimCeremony.SpeakerSpot(pawn, camp.tree)) : null;
        }
    }

    // 의식과 짐 싸기: 식사·잠보다 먼저.
    public class JobGiver_PilgrimUrgent : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobOf(pawn);
            if (camp == null)
            {
                return null;
            }

            if (camp.Phase == PilgrimPhase.Ritual || camp.Mourning)
            {
                if (camp.Alarm || (camp.Doubts(pawn) && pawn != camp.ritualist))
                {
                    return null;
                }

                if (camp.Phase == PilgrimPhase.Ritual && pawn == camp.ritualist && camp.TreeAlive && pawn.CanReach(camp.tree, PathEndMode.Touch, Danger.Some))
                {
                    return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Ritual, camp.tree, PilgrimCeremony.SpeakerSpot(pawn, camp.tree));
                }

                return PilgrimCeremony.AttendJob(pawn, camp);
            }

            if (camp.Phase == PilgrimPhase.Pack)
            {
                Pawn carrier = camp.Carriers.FirstOrDefault(c => pawn.CanReach(c, PathEndMode.Touch, Danger.Some));
                Thing bed = carrier == null || LordJob_AnimaPilgrims.PackedBedIn(pawn) == null ? camp.BedToPack(pawn) : null;
                if (bed != null)
                {
                    return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_PackBed, bed, carrier);
                }

                if (carrier != null && LordJob_AnimaPilgrims.PackedBedIn(pawn) != null)
                {
                    return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_PackBed, LocalTargetInfo.Invalid, carrier);
                }

                return camp.Graves.BuryJob(pawn); // 아직 묻지 못한 동료를 묻고 떠납니다.
            }

            return camp.Graves.PrayJob(pawn);
        }
    }

    // 식사(자기 것 → 집 안에 둔 것 → 동료 것) → 요리 → 재료가 모자라거나 급하면 날것. 정착지 음식은 찾지 않습니다.
    public class JobGiver_PilgrimEat : ThinkNode_JobGiver
    {
        private const float HungryPercent = 0.35f;
        private const float StarvingPercent = 0.08f;

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobOf(pawn);
            Need_Food need = pawn.needs?.food;
            if (camp == null || need == null || need.CurLevelPercentage > HungryPercent)
            {
                return null;
            }

            Thing meal = Best(pawn, t => PilgrimUtility.IsReadyFood(pawn, t));
            if (meal != null)
            {
                return Ingest(pawn, meal);
            }

            Job take = TakeMealJob(pawn, camp);
            if (take != null)
            {
                return take;
            }

            meal = Shared(pawn, camp, t => PilgrimUtility.IsReadyFood(pawn, t));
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

            Thing raw = Best(pawn, t => PilgrimUtility.IsEdible(pawn, t));
            if (raw != null)
            {
                return Ingest(pawn, raw);
            }

            Thing stored = camp.Pantry(pawn).FirstOrDefault(t => pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some, PantrySharers, 1));
            if (stored != null)
            {
                return PickUpJob(stored, Mathf.Min(stored.stackCount, FoodUtility.WillIngestStackCountOf(pawn, stored.def, stored.GetStatValue(StatDefOf.Nutrition))));
            }

            raw = Shared(pawn, camp, t => PilgrimUtility.IsEdible(pawn, t));
            if (raw != null)
            {
                return Ingest(pawn, raw);
            }

            Thing dropped = camp.Alarm ? null : camp.FoodOnGround(pawn);
            return dropped == null ? null : PickUpJob(dropped, 0);
        }

        // 집 안 음식 더미 하나에서 동시에 챙길 수 있는 사람 수.
        public const int PantrySharers = 10;

        // count가 0이면 더미째 줍습니다.
        public static Job PickUpJob(Thing food, int count)
        {
            Job job = JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_PickUp, food);
            job.count = count;
            return job;
        }

        // 집 안에 둔 식사를 하나 챙깁니다.
        public static Job TakeMealJob(Pawn pawn, LordJob_AnimaPilgrims camp)
        {
            Thing meal = camp.Pantry(pawn).Where(t => !PilgrimUtility.IsRaw(t)).OrderByDescending(t => t.def.ingestible.preferability)
                .FirstOrDefault(t => pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some, PantrySharers, 1));
            return meal == null ? null : PickUpJob(meal, 1);
        }

        // 요리는 한 번에 한 명만 합니다. 재료는 집 안에 둔 것과 자기가 가진 것을 씁니다.
        public static Job CookJob(Pawn pawn, LordJob_AnimaPilgrims camp)
        {
            Thing fire = camp.Campfire();
            if (fire == null || camp.Alarm || camp.Cooking || !camp.CanDo(pawn, PilgrimDefOf.Cooking) || !pawn.CanReserveAndReach(fire, PathEndMode.Touch, Danger.Some)
                || camp.PantryNutrition(pawn, PilgrimUtility.IsRaw) + PilgrimUtility.Nutrition(pawn, PilgrimUtility.IsRaw) < JobDriver_PilgrimCook.NutritionPerMeal)
            {
                return null;
            }

            Thing first = camp.Pantry(pawn).FirstOrDefault(PilgrimUtility.IsRaw);
            return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Cook, fire, (first ?? fire).Position);
        }

        private static Job Ingest(Pawn pawn, Thing food)
        {
            Job job = JobMaker.MakeJob(JobDefOf.Ingest, food);
            job.count = FoodUtility.WillIngestStackCountOf(pawn, food.def, food.GetStatValue(StatDefOf.Nutrition));
            return job;
        }

        private static Thing Best(Pawn holder, System.Func<Thing, bool> filter)
        {
            return holder.inventory.innerContainer.Where(filter).OrderByDescending(t => t.def.ingestible.preferability).FirstOrDefault();
        }

        private static Thing Shared(Pawn pawn, LordJob_AnimaPilgrims camp, System.Func<Thing, bool> filter)
        {
            Pawn giver = camp.People.Where(p => p != pawn && p.Position.InHorDistOf(pawn.Position, 30f))
                .OrderByDescending(p => PilgrimUtility.Nutrition(p, filter)).FirstOrDefault();
            Thing food = giver == null ? null : Best(giver, filter);
            if (food != null)
            {
                giver.inventory.innerContainer.TryTransferToContainer(food, pawn.inventory.innerContainer, Mathf.CeilToInt(food.stackCount / 2f), true);
            }

            return Best(pawn, filter);
        }
    }
    public class JobGiver_PilgrimSleep : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobOf(pawn);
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

    // 재료를 집에 모으기 → 떨어진 음식 줍기 → 식사 챙기기 → 요리 → 도축. 무리의 식량이 모자랄 때만 몇 명이 사냥·채집을 나갑니다.
    public class JobGiver_PilgrimGather : ThinkNode_JobGiver
    {
        private const float EnoughNutrition = 1.2f; // 1인당. 약 하루치
        private const float UrgentNutrition = 0.4f; // 이보다 적으면 인원 제한 없이 모두 구하러 갑니다.
        private const float FullLoad = 1.5f;        // 이만큼 모으면 집으로 돌아갑니다(산딸기 30개).
        private const float NextPlantRadius = 20f;
        private const float SearchRadius = 120f;
        private const float MaxPreyCombatPower = 70f;

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobOf(pawn);
            if (camp == null || camp.Alarm)
            {
                return null;
            }

            float supply = camp.NutritionPerPerson(pawn, false);
            float load = PilgrimUtility.Nutrition(pawn, PilgrimUtility.IsRaw);
            Thing carried = pawn.inventory.innerContainer.FirstOrDefault(PilgrimUtility.IsRaw);
            IntVec3 cell = carried != null ? camp.PantryCell(carried.def) : IntVec3.Invalid;
            if (cell.IsValid && pawn.CanReach(cell, PathEndMode.Touch, Danger.Some))
            {
                // 가까이에 더 딸 것이 있으면 마저 따고 돌아갑니다.
                Thing more = load < FullLoad && supply < EnoughNutrition
                    ? FindPlant(pawn, camp, NextPlantRadius) ?? FindBush(pawn, camp, 0.999f, NextPlantRadius) : null;
                return more != null ? JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Forage, more) : JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Store, cell);
            }

            Thing dropped = camp.FoodOnGround(pawn);
            if (dropped != null)
            {
                return JobGiver_PilgrimEat.PickUpJob(dropped, 0);
            }

            Job take = pawn.inventory.innerContainer.Any(t => PilgrimUtility.IsReadyFood(pawn, t)) ? null : JobGiver_PilgrimEat.TakeMealJob(pawn, camp);
            if (take != null)
            {
                return take;
            }

            Job cook = camp.NutritionPerPerson(pawn, true) < EnoughNutrition ? JobGiver_PilgrimEat.CookJob(pawn, camp) : null;
            if (cook != null)
            {
                return cook;
            }

            Corpse game = camp.CanDo(pawn, PilgrimDefOf.Cooking) ? camp.GameToButcher(pawn) : null;
            if (game != null)
            {
                return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Butcher, game);
            }

            if (supply >= EnoughNutrition || Find.TickManager.TicksGame < camp.nextGatherSearchTick)
            {
                return null;
            }

            // 구하러 나가는 사람은 세 명에 한 명, 그중 사냥꾼은 다섯 명에 한 명꼴.
            int people = camp.People.Count();
            int hunters = camp.People.Count(p => p.CurJobDef == PilgrimDefOf.AnimaPilgrims_Hunt);
            int foragers = camp.People.Count(p => p.CurJobDef == PilgrimDefOf.AnimaPilgrims_Forage);
            if (supply >= UrgentNutrition && hunters + foragers >= Mathf.Max(1, people / 3))
            {
                return null;
            }

            Pawn prey = hunters < Mathf.Max(1, people / 5) ? FindPrey(pawn, camp) : null;
            if (prey != null)
            {
                return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Hunt, prey);
            }

            Plant plant = FindPlant(pawn, camp, 999f);
            if (plant != null)
            {
                return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Forage, plant);
            }

            prey = FindPrey(pawn, camp);
            if (prey != null)
            {
                return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Hunt, prey);
            }

            // 열매도 사냥감도 없으면 야생 덤불에서 먹을 것을 조금씩 모읍니다. 덜 자란 덤불은 다 자란 것이 없을 때만(겨울).
            Thing bush = FindBush(pawn, camp, 0.999f, SearchRadius) ?? FindBush(pawn, camp, 0.5f, SearchRadius);
            if (bush != null)
            {
                return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Forage, bush);
            }

            // 채집을 못 하는 사람이 못 찾은 것은 무리 전체의 다음 찾기를 늦추지 않습니다.
            if (camp.CanDo(pawn, WorkTypeDefOf.PlantCutting))
            {
                camp.nextGatherSearchTick = Find.TickManager.TicksGame + 600;
            }

            return null;
        }

        // 이 무리가 사냥하거나 채집하거나 주울 것이 하나라도 있는지. 이미 구하러 나간 사람이 있으면 있는 것으로 봅니다.
        public static bool AnyFoodAround(LordJob_AnimaPilgrims camp)
        {
            return camp.People.Any(p => p.CurJobDef == PilgrimDefOf.AnimaPilgrims_Hunt || p.CurJobDef == PilgrimDefOf.AnimaPilgrims_Forage)
                || camp.People.Where(p => !p.Downed).Any(p => camp.FoodOnGround(p) != null || camp.GameToButcher(p) != null
                    || FindPlant(p, camp, 999f) != null || FindPrey(p, camp) != null || FindBush(p, camp, 0.5f, SearchRadius) != null);
        }

        private static bool Allowed(IntVec3 cell, Map map, LordJob_AnimaPilgrims camp)
        {
            bool near = cell.InHorDistOf(camp.Center, SearchRadius) || (camp.TreeAlive && cell.InHorDistOf(camp.tree.Position, SearchRadius));
            return near && !cell.Fogged(map) && !map.areaManager.Home[cell] && map.zoneManager.ZoneAt(cell) == null;
        }

        private static Plant FindPlant(Pawn pawn, LordJob_AnimaPilgrims camp, float radius)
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

        private static Thing FindBush(Pawn pawn, LordJob_AnimaPilgrims camp, float minGrowth, float radius)
        {
            Map map = pawn.Map;
            return !camp.CanDo(pawn, WorkTypeDefOf.PlantCutting) ? null : GenClosest.ClosestThingReachable(pawn.Position, map, ThingRequest.ForDef(PilgrimDefOf.Plant_Bush), PathEndMode.Touch,
                TraverseParms.For(pawn, Danger.Some), radius, t => t is Plant p && PilgrimUtility.IsForageBush(p, minGrowth) && Allowed(p.Position, map, camp)
                    && pawn.CanReserve(p));
        }

        private static Pawn FindPrey(Pawn pawn, LordJob_AnimaPilgrims camp)
        {
            // 다칠 일이 적도록 활을 든 순례자만, 순하고 약한 동물만 사냥합니다.
            if (!camp.CanDo(pawn, WorkTypeDefOf.Hunting) || pawn.equipment?.Primary?.def.IsRangedWeapon != true)
            {
                return null;
            }

            Map map = pawn.Map;
            return map.mapPawns.AllPawnsSpawned
                .Where(p => p.RaceProps.Animal && p.Faction == null && !p.InMentalState && p.RaceProps.meatDef != null && !p.RaceProps.predator
                    && p.RaceProps.manhunterOnDamageChance <= 0.02f && p.kindDef.combatPower <= MaxPreyCombatPower && Allowed(p.Position, map, camp))
                .OrderBy(p => p.Position.DistanceToSquared(pawn.Position)).Take(10)
                .FirstOrDefault(p => pawn.CanReserveAndReach(p, PathEndMode.Touch, Danger.Some));
        }
    }

    // 짐 풀기, 집 짓기, 침낭 펴기, 머무는 동안 집 수리·재건설.
    public class JobGiver_PilgrimCamp : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobOf(pawn);
            if (camp == null || camp.Alarm)
            {
                return null;
            }

            switch (camp.Phase)
            {
                case PilgrimPhase.Unload:
                    Pawn carrier = camp.CarrierWithWood(pawn);
                    return carrier == null ? null : JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Unload, carrier);
                case PilgrimPhase.Build:
                    return BuildJob(pawn, camp);
                case PilgrimPhase.Furnish:
                    return BedJob(pawn, camp);
                case PilgrimPhase.Worship:
                    // 침낭을 펴던 사람이 쓰러지거나 시간이 다 되어 남은 침낭도 마저 폅니다.
                    return camp.Graves.BuryJob(pawn) ?? (camp.AnyBedLeftToPlace() ? BedJob(pawn, camp) : null) ?? RepairJob(pawn, camp) ?? CleanJob(pawn, camp);
                default:
                    return null;
            }
        }

        private static Job BuildJob(Pawn pawn, LordJob_AnimaPilgrims camp)
        {
            if (!camp.CanDo(pawn, WorkTypeDefOf.Construction))
            {
                return null;
            }

            bool clearing = camp.plan.Any(p => p.remove && !p.done); // 치울 것부터 끝낸 뒤 짓습니다.
            PlanItem item = camp.plan.FirstOrDefault(p => !p.done && p.remove == clearing && pawn.CanReserveAndReach(p.cell, PathEndMode.Touch, Danger.Some));
            if (item == null)
            {
                return null;
            }

            if (item.remove)
            {
                return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Build, item.cell);
            }

            int cost = item.WoodCost;
            Thing wood = camp.WoodFor(pawn, cost);
            if (wood == null)
            {
                return null;
            }

            return MaterialJob(item.cell, wood, cost);
        }

        // 수리 → 부서진 부분 다시 짓기(나무) → 없어진 침낭 만들기(가죽). 세 명에 한 명까지만 하고 나머지는 계속 기도합니다.
        private static Job RepairJob(Pawn pawn, LordJob_AnimaPilgrims camp)
        {
            if (camp.Burning || !camp.CanDo(pawn, WorkTypeDefOf.Construction))
            {
                return null;
            }

            int workers = camp.People.Count(p => p != pawn && (p.CurJobDef == JobDefOf.Repair || p.CurJobDef == PilgrimDefOf.AnimaPilgrims_Build));
            if (workers >= Mathf.Max(1, camp.People.Count() / 3))
            {
                return null;
            }

            List<Thing> damaged = StatDefOf.ConstructionSpeed.Worker.IsDisabledFor(pawn) ? new List<Thing>() : camp.DamagedParts(pawn);
            List<PlanItem> missing = camp.plan.Where(p => !p.remove && !p.done && camp.SpotFree(p.def, p.cell)).ToList();
            List<IntVec3> beds = camp.MissingBeds();
            if ((damaged.Count == 0 && missing.Count == 0 && beds.Count == 0) || !camp.HasRepairMaterials(pawn))
            {
                return null;
            }

            Thing part = damaged.FirstOrDefault(t => pawn.CanReserveAndReach(t, PathEndMode.Touch, Danger.Some));
            if (part != null)
            {
                return JobMaker.MakeJob(JobDefOf.Repair, part);
            }

            int tooMuch = int.MaxValue; // 나무가 모자라면 더 싼 부분만 살펴봅니다.
            foreach (PlanItem item in missing)
            {
                int cost = item.WoodCost;
                if (cost >= tooMuch || !pawn.CanReserveAndReach(item.cell, PathEndMode.Touch, Danger.Some))
                {
                    continue;
                }

                Thing wood = camp.RepairWoodFor(pawn, cost);
                if (wood != null)
                {
                    return MaterialJob(item.cell, wood, cost);
                }

                tooMuch = cost;
            }

            foreach (IntVec3 cell in beds)
            {
                if (pawn.CanReserveAndReach(cell, PathEndMode.Touch, Danger.Some))
                {
                    int cost = ThingDefOf.Bedroll.CostStuffCount;
                    Thing leather = camp.LeatherFor(pawn, cost);
                    return leather == null ? null : MaterialJob(cell, leather, cost);
                }
            }

            return null;
        }

        private const int MaxCleaners = 2;
        private const int DirtyEnough = 5; // 집 밖에 있던 사람은 이만큼 더러울 때만 청소하러 갑니다.

        private static Job CleanJob(Pawn pawn, LordJob_AnimaPilgrims camp)
        {
            if (camp.Burning || !camp.CanDo(pawn, WorkTypeDefOf.Cleaning)
                || camp.People.Count(p => p != pawn && p.CurJobDef == PilgrimDefOf.AnimaPilgrims_Clean) >= MaxCleaners)
            {
                return null;
            }

            List<Thing> dirt = camp.Dirt();
            if (dirt.Count < DirtyEnough && !camp.house.Contains(pawn.Position))
            {
                return null;
            }

            Thing target = dirt.OrderBy(t => t.Position.DistanceToSquared(pawn.Position))
                .FirstOrDefault(t => pawn.CanReserveAndReach(t, PathEndMode.Touch, Danger.Some));
            return target == null ? null : JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Clean, target);
        }

        private static Job MaterialJob(IntVec3 cell, Thing material, int count)
        {
            Job job = JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Build, cell, material);
            job.count = count;
            return job;
        }

        private static Job BedJob(Pawn pawn, LordJob_AnimaPilgrims camp)
        {
            foreach (IntVec3 cell in camp.beds)
            {
                if (!camp.NeedsBed(cell) || !pawn.CanReserveAndReach(cell, PathEndMode.Touch, Danger.Some))
                {
                    continue;
                }

                if (LordJob_AnimaPilgrims.PackedBedIn(pawn) != null)
                {
                    return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_PlaceBed, cell);
                }

                Thing source = camp.PackedBedSource();
                return source != null && pawn.CanReach(source, PathEndMode.Touch, Danger.Some)
                    ? JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_PlaceBed, cell, source)
                    : null;
            }

            return null;
        }
    }

    public class JobGiver_PilgrimPray : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobOf(pawn);
            return camp == null || camp.Alarm || camp.Doubts(pawn) || camp.Phase == PilgrimPhase.Pack
                || camp.Graves.Pending ? null : LightJob(pawn, camp) ?? PrayJob(pawn, camp);
        }

        // 장로의 첫 기도 전: 나무에서 두세 칸 떨어진 빈칸에 빛을 띄웁니다.
        private static Job LightJob(Pawn pawn, LordJob_AnimaPilgrims camp)
        {
            Job pray = camp.NeedsLight(pawn) ? PrayJob(pawn, camp) : null;
            if (pray == null)
            {
                return null;
            }

            IntVec3 root = camp.tree.Position;
            IntVec3 light = GenRadial.RadialCellsAround(root, 4.9f, false)
                .FirstOrDefault(c => c.InBounds(pawn.Map) && !c.InHorDistOf(root, 1.9f) && c.Standable(pawn.Map));
            return light == default ? null : JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Light, pray.targetA, light);
        }

        public static Job PrayJob(Pawn pawn, LordJob_AnimaPilgrims camp)
        {
            if (!camp.TreeAlive)
            {
                return null;
            }

            IntVec3 root = camp.tree.Position;
            IntVec3 spot = GenRadial.RadialCellsAround(root, 6.9f, false).InRandomOrder()
                .FirstOrDefault(c => c.InBounds(pawn.Map) && !c.InHorDistOf(root, 1.9f) && c.Standable(pawn.Map)
                    && pawn.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Some));
            return spot == default ? null : JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Pray, spot, camp.tree);
        }
    }

    // 짐 동물은 야생 풀만 뜯습니다(심은 작물·구역·생활 구역 제외).
    public class JobGiver_CarrierGraze : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            Need_Food need = pawn.needs?.food;
            if (need == null || need.CurLevelPercentage > 0.5f)
            {
                return null;
            }

            Map map = pawn.Map;
            CellRect house = PilgrimUtility.JobOf(pawn)?.house ?? CellRect.Empty;
            Thing grass = GenClosest.ClosestThingReachable(pawn.Position, map, ThingRequest.ForGroup(ThingRequestGroup.Plant), PathEndMode.Touch,
                TraverseParms.For(pawn), 25f, t => t is Plant p && !p.sown && p.IngestibleNow && p.def != ThingDefOf.Plant_GrassAnima
                    && !house.Contains(p.Position) && !p.def.plant.IsTree && !map.areaManager.Home[p.Position] && map.zoneManager.ZoneAt(p.Position) == null
                    && pawn.WillEat(p) && pawn.CanReserve(p));
            if (grass == null)
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Ingest, grass);
            job.count = 1;
            return job;
        }
    }

    // 짐 동물은 집 안으로 들어가지 않고 마당 근처만 돌아다닙니다.
    public class JobGiver_CarrierWander : JobGiver_WanderNearDutyLocation
    {
        public JobGiver_CarrierWander()
        {
            wanderDestValidator = (pawn, cell, root) => PilgrimUtility.JobOf(pawn)?.house.Contains(cell) != true;
        }
    }

    // 짐 동물은 집 안에서 자지 않습니다.
    public class JobGiver_CarrierRest : JobGiver_GetRest
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            Job job = base.TryGiveJob(pawn);
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobOf(pawn);
            if (job == null || camp == null || !camp.house.Contains(job.targetA.Cell))
            {
                return job;
            }

            return camp.TryFindSpotOutside(pawn, out IntVec3 spot) ? JobMaker.MakeJob(JobDefOf.LayDown, spot) : null;
        }
    }
}
