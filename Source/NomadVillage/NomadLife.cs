using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace NomadVillage
{
    // 급한 일이 없을 때의 생활: 약초와 암브로시아 모으기, 가축 방목, 저녁 모닥불 모임.
    // 지도자는 거래할 수 있게 마을에 남습니다.

    // 야생 약초와 암브로시아를 모읍니다. 종류마다 LordJob_NomadVillage.HerbLimit개가 모이면 그만둡니다. 한 번에 한 명.
    public class JobGiver_NomadHerbs : ThinkNode_JobGiver
    {
        private const float SearchRadius = 120f;
        private const int PlantsPerTrip = 12;

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null || !camp.AtLeisure || pawn.mindState.wantsToTradeWithColony || !camp.CanDo(pawn, WorkTypeDefOf.PlantCutting)
                || Find.TickManager.TicksGame < camp.nextHerbSearchTick || camp.People.Any(p => p != pawn && p.CurJobDef == NomadDefOf.NomadVillage_Herbs))
            {
                return null;
            }

            int hour = GenLocalDate.HourOfDay(pawn);
            if (hour < 6 || hour >= 18)
            {
                return null;
            }

            Map map = pawn.Map;
            List<ThingDef> wanted = LordJob_NomadVillage.Herbs.Where(camp.WantsHerb).ToList();
            List<LocalTargetInfo> plants = wanted.Count == 0 ? new List<LocalTargetInfo>()
                : map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant).OfType<Plant>()
                    .Where(p => !p.sown && p.HarvestableNow && wanted.Contains(p.def.plant.harvestedThingDef) && p.Position.InHorDistOf(camp.Center, SearchRadius)
                        && !p.Position.Fogged(map) && !map.areaManager.Home[p.Position] && map.zoneManager.ZoneAt(p.Position) == null
                        && !map.designationManager.AllDesignationsOn(p).Any())
                    .OrderBy(p => p.Position.DistanceToSquared(pawn.Position)).Take(PlantsPerTrip * 2)
                    .Where(p => pawn.CanReserveAndReach(p, PathEndMode.Touch, Danger.Some)).Take(PlantsPerTrip)
                    .Select(p => new LocalTargetInfo(p)).ToList();
            if (plants.Count == 0)
            {
                camp.nextHerbSearchTick = Find.TickManager.TicksGame + 2500;
                return null;
            }

            Job job = JobMaker.MakeJob(NomadDefOf.NomadVillage_Herbs, plants[0]);
            job.targetQueueA = plants;
            return job;
        }
    }

    // A = 지금 캘 식물(대기열에 나머지). 캔 것은 JobGiver_NomadGather가 창고에 넣게 합니다.
    public class JobDriver_NomadHerbs : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return true; // 하나씩 예약합니다.
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            Toil pick = Toils_General.Do(() =>
            {
                while (job.targetQueueA != null && job.targetQueueA.Count > 0)
                {
                    LocalTargetInfo next = job.targetQueueA[0];
                    job.targetQueueA.RemoveAt(0);
                    if (next.Thing is Plant plant && plant.Spawned && plant.HarvestableNow && Camp.WantsHerb(plant.def.plant.harvestedThingDef)
                        && pawn.CanReserveAndReach(next, PathEndMode.Touch, Danger.Some))
                    {
                        job.SetTarget(TargetIndex.A, next);
                        pawn.Reserve(next, job);
                        return;
                    }
                }

                EndJobWith(JobCondition.Succeeded);
            });
            yield return pick;
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch).JumpIfDespawnedOrNull(TargetIndex.A, pick);
            yield return Work(300, TargetIndex.A).JumpIfDespawnedOrNull(TargetIndex.A, pick);
            yield return Toils_General.Do(() =>
            {
                Plant plant = (Plant)TargetThingA;
                if (!plant.HarvestableNow)
                {
                    return;
                }

                int count = plant.YieldNow();
                if (count > 0)
                {
                    Thing herb = ThingMaker.MakeThing(plant.def.plant.harvestedThingDef);
                    herb.stackCount = count;
                    pawn.inventory.innerContainer.TryAdd(herb);
                }

                plant.PlantCollected(pawn, PlantDestructionMode.Cut);
            });
            yield return Toils_Jump.Jump(pick);
        }
    }

    // 낮에 몇 명이 가축을 풀밭으로 데려가 지킵니다. 가축은 LordJob_NomadVillage.HerdSpot을 따라갑니다.
    public class JobGiver_NomadHerding : ThinkNode_JobGiver
    {
        private const int MaxHerders = 3;

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null || !camp.AtLeisure || !camp.HerdingTime || pawn.mindState.wantsToTradeWithColony || !camp.CanDo(pawn, WorkTypeDefOf.Handling)
                || camp.People.Count(p => p != pawn && p.CurJobDef == NomadDefOf.NomadVillage_Herding) >= Mathf.Clamp(camp.People.Count() / 3, 1, MaxHerders)
                || !camp.TryGetPasture(out IntVec3 pasture)
                || !CellFinder.TryFindRandomCellNear(pasture, pawn.Map, 9, c => c.Standable(pawn.Map) && pawn.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Some), out IntVec3 spot))
            {
                return null;
            }

            camp.Notify_Herding();
            Job job = JobMaker.MakeJob(NomadDefOf.NomadVillage_Herding, spot);
            job.locomotionUrgency = LocomotionUrgency.Walk;
            return job;
        }
    }

    // A = 풀밭에서 서 있을 곳.
    public class JobDriver_NomadHerding : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOn(() => !Camp.AtLeisure || !Camp.HerdingTime);
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
            yield return Toils_General.Do(() => Camp.Notify_Herding());
            yield return Toils_General.Wait(1200);
        }
    }

    // 저녁이면 화로 둘레에 모여 앉아 이야기합니다. 의자를 먼저 씁니다.
    public class JobGiver_NomadFireside : ThinkNode_JobGiver
    {
        private const float Radius = 4.5f;

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            int hour = GenLocalDate.HourOfDay(pawn);
            Thing fire = camp == null || !camp.AtLeisure || hour < 18 || hour >= 22 ? null : camp.Campfire();
            if (fire == null)
            {
                return null;
            }

            // 이미 앉아 있으면 자리를 옮기지 않습니다.
            IntVec3 spot = GenRadial.RadialCellsAround(fire.Position, Radius, false)
                .Where(c => c.InBounds(pawn.Map) && c.DistanceToSquared(fire.Position) > 2 && Free(c, pawn.Map) && !camp.Village.beds.Contains(c))
                .OrderByDescending(c => c == pawn.Position).ThenByDescending(c => c.GetEdifice(pawn.Map) != null).ThenBy(_ => Rand.Value)
                .Where(c => pawn.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Some)).DefaultIfEmpty(IntVec3.Invalid).First();
            return spot.IsValid ? JobMaker.MakeJob(NomadDefOf.NomadVillage_Fireside, spot, fire) : null;
        }

        private static bool Free(IntVec3 c, Map map)
        {
            Building building = c.GetEdifice(map);
            return building == null ? c.Standable(map) : building.def == ThingDefOf.Stool;
        }
    }

    // A = 앉을 자리, B = 화로.
    public class JobDriver_NomadFireside : JobDriver_Nomad
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.B);
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
            Toil sit = Toils_General.Wait(1500, TargetIndex.B);
            sit.AddPreTickAction(() =>
            {
                if (pawn.IsHashIntervalTick(500))
                {
                    Chat();
                }
            });
            yield return sit;
        }

        private void Chat()
        {
            if (pawn.interactions == null || pawn.interactions.InteractedTooRecentlyToInteract())
            {
                return;
            }

            Pawn friend = Camp.People.Where(p => p != pawn && p.CurJobDef == NomadDefOf.NomadVillage_Fireside
                && pawn.interactions.CanInteractNowWith(p, InteractionDefOf.Chitchat)).RandomElementWithFallback();
            if (friend != null)
            {
                pawn.interactions.TryInteractWith(friend, InteractionDefOf.Chitchat);
            }
        }
    }
}