using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace FrontierRaids
{
    // 습격 26 (2026-12-31 사용자 요청, docs/tasks/RAID26.md): 트럼보 부족.
    //   부족민과 트럼보가 중립으로 걸어 들어와 정착지에서 떨어진 곳에 모닥불을 피우고 2일 머문 뒤 함께 떠납니다.
    //   습격 포인트를 부족민과 트럼보에 반씩 나눕니다. 플레이어가 공격하면 함께 정착지를 공격합니다.
    //   1일 뒤 적대 세력이 트럼보를 사냥하러 들어옵니다(ThrumboHunters.cs).
    //   트럼보도 부족 세력 소속이라, 맞아도 게임 기본 식인 상태가 되지 않고 무리의 임무를 따릅니다.
    public class IncidentWorker_RaidThrumboTribe : IncidentWorker_FrontierRaid
    {
        public const string FactionDefName = "FrontierRaids_ThrumboTribe";
        private const float PeopleShare = 0.5f;
        private const float PointsPerThrumbo = 1000f; // 2026-12-31 사용자 결정, 상한 없음
        private const float AlphaChance = 0.1f;
        private const int AlphaWorth = 3; // 2026-12-31 사용자 결정: 알파 1마리 = 트럼보 3마리
        private const int CampDistance = 40; // 거주 구역·정착민 건물에서 떨어진 칸 수. 야영 중 활동 범위(최대 28칸)보다 넓게
        private const int CampEdgeDistance = 10;
        private const float CampSpaceRadius = 6f; // 모닥불 곁을 서성이는 범위
        private const float CampSpaceShare = 0.7f;
        private const int PemmicanPerPerson = 96; // 0.05 × 32개 = 하루치 1.6, 3일치

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return base.CanFireNowSub(parms) && parms.target is Map map && !AlreadyHere() && PlaceIsLivable(map);
        }

        public override string ManualFailReason(Map map)
        {
            if (AlreadyHere())
            {
                return "FrontierRaids_ThrumboTribeFailActive".Translate();
            }

            return PlaceIsLivable(map) ? null : "FrontierRaids_ThrumboTribeFailPlace".Translate().ToString();
        }

        // 세력 하나를 재사용하며 올 때마다 중립으로 되돌리므로, 다른 맵에 있어도 새로 오지 않습니다.
        private static bool AlreadyHere()
        {
            return Find.Maps.Any(m => m.lordManager.lords.Any(l => l.LordJob is LordJob_ThrumboTribe));
        }

        private static bool PlaceIsLivable(Map map)
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(FactionDefName);
            return def != null && !map.Biome.inVacuum && def.allowedArrivalTemperatureRange.Includes(map.mapTemperature.OutdoorTemp);
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null || AlreadyHere() || !PlaceIsLivable(map))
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

            List<Pawn> people = MakePeople(faction, map, parms.points * PeopleShare);
            if (people.Count == 0)
            {
                return false;
            }

            List<Pawn> pawns = people.Concat(MakeThrumbos(faction, map, parms.points)).ToList();
            foreach (Pawn pawn in pawns)
            {
                GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(entry, map, 8), map);
            }

            LordMaker.MakeNewLord(faction, new LordJob_ThrumboTribe(FindCamp(map, people[0], entry), parms.points), map, pawns);
            Find.LetterStack.ReceiveLetter("FrontierRaids_ThrumboTribeLetterLabel".Translate(),
                "FrontierRaids_ThrumboTribeLetterText".Translate(), LetterDefOf.ThreatSmall, new LookTargets(pawns), faction);
            return true;
        }

        // 정착지에서 CampDistance칸 넘게 떨어진 곳 중 랜덤. 없으면 가능한 곳 중 가장 먼 곳, 그것도 없으면 들어온 자리.
        private static IntVec3 FindCamp(Map map, Pawn walker, IntVec3 entry)
        {
            int[] distance = DistanceFromColony(map);
            List<IntVec3> cells = map.AllCells.InRandomOrder()
                .OrderByDescending(c => Mathf.Min(distance[map.cellIndices.CellToIndex(c)], CampDistance)).ToList();
            bool Usable(IntVec3 c) => CanLightFireAt(c, map) && walker.CanReach(c, PathEndMode.Touch, Danger.Some);
            foreach (IntVec3 c in cells)
            {
                if (Usable(c) && HasCampSpace(c, map))
                {
                    return c;
                }
            }

            foreach (IntVec3 c in cells)
            {
                if (Usable(c))
                {
                    return c;
                }
            }

            return entry;
        }

        private static bool HasCampSpace(IntVec3 center, Map map)
        {
            if (center.DistanceToEdge(map) < CampEdgeDistance)
            {
                return false;
            }

            int open = GenRadial.RadialCellsAround(center, CampSpaceRadius, true)
                .Count(c => c.InBounds(map) && c.Standable(map) && !c.Fogged(map) && !c.Roofed(map));
            return open >= GenRadial.NumCellsInRadius(CampSpaceRadius) * CampSpaceShare;
        }

        // 칸마다 가장 가까운 거주 구역·정착민 건물까지의 칸 수(대각선도 1칸이라 실제 거리보다 길게 나오지 않음).
        private static int[] DistanceFromColony(Map map)
        {
            int[] distance = Enumerable.Repeat(int.MaxValue, map.cellIndices.NumGridCells).ToArray();
            Queue<IntVec3> open = new Queue<IntVec3>();
            void Visit(IntVec3 c, int value)
            {
                if (c.InBounds(map) && distance[map.cellIndices.CellToIndex(c)] == int.MaxValue)
                {
                    distance[map.cellIndices.CellToIndex(c)] = value;
                    open.Enqueue(c);
                }
            }

            foreach (IntVec3 c in map.areaManager.Home.ActiveCells)
            {
                Visit(c, 0);
            }

            foreach (Building building in map.listerBuildings.allBuildingsColonist)
            {
                foreach (IntVec3 c in building.OccupiedRect())
                {
                    Visit(c, 0);
                }
            }

            while (open.Count > 0)
            {
                IntVec3 from = open.Dequeue();
                int next = distance[map.cellIndices.CellToIndex(from)] + 1;
                foreach (IntVec3 step in GenAdj.AdjacentCells)
                {
                    Visit(from + step, next);
                }
            }

            return distance;
        }

        public static bool CanLightFireAt(IntVec3 c, Map map)
        {
            return c.InBounds(map) && c.Standable(map) && !c.Fogged(map) && !c.Roofed(map) && c.GetEdifice(map) == null
                && c.GetFirstItem(map) == null && GenConstruct.CanBuildOnTerrain(ThingDefOf.Campfire, c, map, Rot4.North);
        }

        private static List<Pawn> MakePeople(Faction faction, Map map, float points)
        {
            float least = faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null);
            List<Pawn> people = PawnGroupMakerUtility.GeneratePawns(new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                tile = map.Tile,
                faction = faction,
                points = Mathf.Max(points, least * 1.05f),
                generateFightersOnly = true
            }).ToList();

            foreach (Pawn pawn in people)
            {
                GivePemmican(pawn);
            }

            return people;
        }

        // 트럼보와 알파 트럼보는 게임에서 짐을 나르는 동물(packAnimal)이 아니라서 부족민이 각자 3일치를 듭니다.
        // 동물 사상은 고기를 꺼리므로 산딸기로만 만든 페미컨으로 합니다.
        private static void GivePemmican(Pawn pawn)
        {
            ThingDef berries = DefDatabase<ThingDef>.GetNamedSilentFail("RawBerries");
            int left = PemmicanPerPerson;
            while (left > 0)
            {
                Thing pemmican = ThingMaker.MakeThing(ThingDefOf.Pemmican);
                pemmican.stackCount = Mathf.Min(left, pemmican.def.stackLimit);
                left -= pemmican.stackCount;
                if (berries != null)
                {
                    pemmican.TryGetComp<CompIngredients>()?.RegisterIngredient(berries);
                }

                pawn.inventory.innerContainer.TryAdd(pemmican);
            }
        }

        // 습격 포인트 1,000당 1마리(반올림), 최소 1마리. 10% 확률로 알파 한 마리가 그중 3마리를 대신함(Odyssey, 3마리 이상일 때만).
        private static IEnumerable<Pawn> MakeThrumbos(Faction faction, Map map, float points)
        {
            PawnKindDef normal = DefDatabase<PawnKindDef>.GetNamed("Thrumbo");
            PawnKindDef alpha = DefDatabase<PawnKindDef>.GetNamedSilentFail("AlphaThrumbo");
            int count = Mathf.Max(1, Mathf.RoundToInt(points / PointsPerThrumbo));
            if (alpha != null && count >= AlphaWorth && Rand.Chance(AlphaChance))
            {
                count -= AlphaWorth;
                yield return MakeAnimal(alpha, faction, map);
            }

            for (int i = 0; i < count; i++)
            {
                yield return MakeAnimal(normal, faction, map);
            }
        }

        private static Pawn MakeAnimal(PawnKindDef kind, Faction faction, Map map)
        {
            return PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer,
                tile: map.Tile, forceGenerateNewPawn: true, developmentalStages: DevelopmentalStage.Adult));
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

    // 야영(모닥불, 2일) → 함께 떠남. 플레이어가 공격하면 함께 정착지 공격 → 시간이 지나면 떠남.
    public class LordJob_ThrumboTribe : LordJob
    {
        private const int StayTicks = GenDate.TicksPerDay * 2;
        private const int HuntersAfterTicks = GenDate.TicksPerDay;
        private const int HunterRetryTicks = 2500;
        private const int AssaultTicks = GenDate.TicksPerDay / 2;
        private const int TickInterval = 250;
        private const int RoarCheckTicks = 60;
        private const float RoarDistance = 20f; // 포효 반경 23.9칸보다 조금 안쪽
        private static readonly string[] RoarAbilities = { "ThrumboRoar", "TerrorRoar" }; // 트럼보, 알파 트럼보(Odyssey)

        private IntVec3 camp;
        private float points;
        private int startTick = -1;
        private int nextHunterTick;
        private bool huntersDone;
        private bool campLit;
        private Thing campfire;

        public IntVec3 Camp => camp;
        public bool CampLit => campLit;
        public IEnumerable<Pawn> Thrumbos => lord.ownedPawns.Where(p => p.IsAnimal && p.Spawned && !p.Downed);

        public LordJob_ThrumboTribe()
        {
        }

        public LordJob_ThrumboTribe(IntVec3 camp, float points)
        {
            this.camp = camp;
            this.points = points;
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_ThrumboCamp stay = new LordToil_ThrumboCamp();
            graph.StartingToil = stay;
            LordToil_ThrumboAssault assault = new LordToil_ThrumboAssault();
            graph.AddToil(assault);
            // 떠나는 길에 사냥꾼을 만나면 맞서 싸웁니다.
            LordToil_ThrumboLeave leave = new LordToil_ThrumboLeave();
            graph.AddToil(leave);

            Transition done = new Transition(stay, leave);
            done.AddTrigger(new Trigger_TicksPassed(StayTicks));
            done.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(done);

            Transition provoked = new Transition(stay, assault);
            provoked.AddSource(leave);
            provoked.AddTrigger(new Trigger_BecamePlayerEnemy());
            provoked.AddPreAction(new TransitionAction_Custom(() => Messages.Message("FrontierRaids_ThrumboTribeProvoked".Translate(),
                new LookTargets(lord.ownedPawns), MessageTypeDefOf.ThreatBig)));
            provoked.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(provoked);

            Transition retreat = new Transition(assault, leave);
            retreat.AddTrigger(new Trigger_TicksPassed(AssaultTicks));
            retreat.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(retreat);
            return graph;
        }

        public override void LordJobTick()
        {
            int now = Find.TickManager.TicksGame;
            if (startTick < 0)
            {
                startTick = now;
            }

            if (now % RoarCheckTicks == 0)
            {
                TryRoar();
            }

            if (now % TickInterval != 0 || !(lord.CurLordToil is LordToil_ThrumboCamp))
            {
                return;
            }

            // 비에 빨리 타므로 머무는 동안 불을 살려 둡니다.
            CompRefuelable fuel = campfire != null && campfire.Spawned ? campfire.TryGetComp<CompRefuelable>() : null;
            if (fuel != null && fuel.Fuel < fuel.Props.fuelCapacity / 2f)
            {
                fuel.Refuel(fuel.Props.fuelCapacity - fuel.Fuel);
            }

            if (!huntersDone && now - startTick >= HuntersAfterTicks && now >= nextHunterTick && Thrumbos.Any())
            {
                huntersDone = ThrumboHunters.TryArrive(Map, lord.faction, camp, points);
                nextHunterTick = now + HunterRetryTicks;
            }
        }

        // 일반 트럼보의 포효는 게임 AI가 쓰지 않게 되어 있어(aiCanUse 꺼짐) 직접 시킵니다.
        // 아직 포효에 걸리지 않은 적이 가까이 있을 때 한 번에 한 마리씩. 효과는 게임이 적대 대상에게만 줍니다.
        private void TryRoar()
        {
            foreach (Pawn thrumbo in Thrumbos)
            {
                Ability roar = thrumbo.abilities?.AllAbilitiesForReading.FirstOrDefault(a => RoarAbilities.Contains(a.def.defName));
                if (roar == null || !roar.CanCast || thrumbo.InMentalState || thrumbo.stances.stunner.Stunned || thrumbo.CurJob?.ability != null
                    || !Map.attackTargetsCache.GetPotentialTargetsFor(thrumbo).Any(t => t.Thing is Pawn enemy && CanScare(enemy, thrumbo, roar)))
                {
                    continue;
                }

                thrumbo.jobs.StartJob(roar.GetJob(thrumbo, thrumbo), JobCondition.InterruptForced);
                return;
            }
        }

        private static bool CanScare(Pawn enemy, Pawn thrumbo, Ability roar)
        {
            return enemy.Spawned && enemy.Position.InHorDistOf(thrumbo.Position, RoarDistance)
                && !((IAttackTarget)enemy).ThreatDisabled(thrumbo) && roar.verb.targetParams.CanTarget(enemy)
                && enemy.MentalStateDef?.defName != "Terror" && !enemy.health.hediffSet.hediffs.Any(h => h.def.defName == "ThrumboRoar");
        }

        public void LightCampfire(Pawn pawn)
        {
            if (campLit)
            {
                return;
            }

            campLit = true;
            if (!IncidentWorker_RaidThrumboTribe.CanLightFireAt(camp, Map)
                && !CellFinder.TryFindRandomCellNear(camp, Map, 6, c => IncidentWorker_RaidThrumboTribe.CanLightFireAt(c, Map), out camp))
            {
                camp = pawn.Position;
                lord.CurLordToil.UpdateAllDuties();
                return;
            }

            campfire = ThingMaker.MakeThing(ThingDefOf.Campfire);
            campfire.SetFaction(lord.faction);
            GenSpawn.Spawn(campfire, camp, Map);
            CompRefuelable fuel = campfire.TryGetComp<CompRefuelable>();
            fuel?.Refuel(fuel.Props.fuelCapacity);
            lord.CurLordToil.UpdateAllDuties();
        }

        // 플레이어의 공격 한 번이면 적대로 바뀌고, 그 신호(Trigger_BecamePlayerEnemy)로 모두 반격합니다.
        // 함께 사냥꾼과 싸우다 빗나간 총알은 공격으로 치지 않습니다.
        public void Notify_Attacked(DamageInfo dinfo)
        {
            if (dinfo.Instigator?.Faction == Faction.OfPlayer && !HitByCrossfire(dinfo))
            {
                BecomeHostile();
            }
        }

        private bool HitByCrossfire(DamageInfo dinfo)
        {
            Faction aimed = dinfo.IntendedTarget?.Faction;
            return aimed != null && aimed != lord.faction && aimed.HostileTo(Faction.OfPlayer) && aimed.HostileTo(lord.faction);
        }

        private void BecomeHostile()
        {
            if (!lord.faction.HostileTo(Faction.OfPlayer))
            {
                lord.faction.SetRelationDirect(Faction.OfPlayer, FactionRelationKind.Hostile, false, null, null);
            }
        }

        public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
        {
            base.Notify_PawnLost(p, condition);
            if (condition == PawnLostCondition.MadePrisoner || condition == PawnLostCondition.MadeSlave)
            {
                BecomeHostile();
            }
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref camp, "camp");
            Scribe_Values.Look(ref points, "points");
            Scribe_Values.Look(ref startTick, "startTick", -1);
            Scribe_Values.Look(ref nextHunterTick, "nextHunterTick");
            Scribe_Values.Look(ref huntersDone, "huntersDone");
            Scribe_Values.Look(ref campLit, "campLit");
            Scribe_References.Look(ref campfire, "campfire");
        }
    }

    public class LordToil_ThrumboCamp : LordToil
    {
        private const float DefendRadius = 28f;

        private LordJob_ThrumboTribe Job => (LordJob_ThrumboTribe)lord.LordJob;

        public override IntVec3 FlagLoc => Job.Camp;

        public override void UpdateAllDuties()
        {
            DutyDef people = DefDatabase<DutyDef>.GetNamed("FrontierRaids_ThrumboCampPeople");
            DutyDef animals = DefDatabase<DutyDef>.GetNamed("FrontierRaids_ThrumboCampAnimals");
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = new PawnDuty(pawn.IsAnimal ? animals : people, Job.Camp, DefendRadius) { focusSecond = Job.Camp };
            }
        }

        public override void Notify_PawnDamaged(Pawn victim, DamageInfo dinfo)
        {
            base.Notify_PawnDamaged(victim, dinfo);
            Job.Notify_Attacked(dinfo);
        }
    }

    public class LordToil_ThrumboAssault : LordToil_AssaultColony
    {
        public LordToil_ThrumboAssault() : base(false, false)
        {
        }
    }

    public class LordToil_ThrumboLeave : LordToil_ExitMapAndDefendSelf
    {
        public override void Notify_PawnDamaged(Pawn victim, DamageInfo dinfo)
        {
            base.Notify_PawnDamaged(victim, dinfo);
            (lord.LordJob as LordJob_ThrumboTribe)?.Notify_Attacked(dinfo);
        }
    }

    // 도착하면 한 명이 야영지에 모닥불을 피웁니다.
    public class JobGiver_ThrumboCampfire : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            JobDef def = DefDatabase<JobDef>.GetNamed("FrontierRaids_LightCampfire");
            Lord lord = pawn.GetLord();
            if (!(lord?.LordJob is LordJob_ThrumboTribe tribe) || tribe.CampLit
                || lord.ownedPawns.Any(p => p != pawn && p.CurJobDef == def)
                || !pawn.CanReach(tribe.Camp, PathEndMode.Touch, Danger.Deadly))
            {
                return null;
            }

            return JobMaker.MakeJob(def, tribe.Camp);
        }
    }

    public class JobDriver_LightThrumboCampfire : JobDriver
    {
        private const int WorkTicks = 400;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.WaitWith(TargetIndex.A, WorkTicks, true);
            yield return Toils_General.Do(() => (pawn.GetLord()?.LordJob as LordJob_ThrumboTribe)?.LightCampfire(pawn));
        }
    }

    // 배고프면 가져온 페미컨을 먹습니다(정착지 음식을 찾아가지 않게).
    public class JobGiver_EatCarriedPemmican : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            Need_Food need = pawn.needs?.food;
            Thing food = need == null || need.CurCategory < HungerCategory.Hungry ? null
                : pawn.inventory.innerContainer.FirstOrDefault(t => t.def == ThingDefOf.Pemmican);
            if (food == null)
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Ingest, food);
            job.count = Mathf.Min(food.stackCount,
                FoodUtility.WillIngestStackCountOf(pawn, food.def, FoodUtility.GetNutrition(pawn, food, food.def)));
            return job;
        }
    }
}
