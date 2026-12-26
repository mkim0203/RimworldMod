using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace AnimaPilgrims
{
    public enum PilgrimPhase : byte
    {
        Unload,  // 나무 내리기
        Build,   // 집 짓기
        Furnish, // 침낭 펴기
        Worship, // 기도하며 지내기
        Ritual,  // 의식
        Pack     // 침낭 챙기기
    }

    // 이동 → 머무름(PilgrimPhase 순서) → 떠남. 어느 때든 플레이어에게 공격받으면 정착지 공격.
    public class LordJob_AnimaPilgrims : LordJob
    {
        private const string LeaveMemo = "AnimaPilgrims_Leave";
        private const string RetaliateMemo = "AnimaPilgrims_Retaliate";
        private const string AmbushMemo = "AnimaPilgrims_Ambush";
        private const string RoadClearMemo = "AnimaPilgrims_RoadClear";
        private const int RoadCalmTicks = 300;      // 적이 사라진 뒤 다시 출발하기까지
        private const int RoadTendTimeout = 5000;   // 길에서 부상자를 치료하는 최대 시간
        private const int TravelTimeout = GenDate.TicksPerDay / 2;
        private const int UnloadTimeout = GenDate.TicksPerDay / 4;
        private const int BuildTimeout = GenDate.TicksPerDay * 2;
        private const int FurnishTimeout = GenDate.TicksPerDay / 2;
        private const int RitualTimeout = GenDate.TicksPerDay;
        private const int PackTimeout = GenDate.TicksPerDay / 3;
        private const int PatientWaitTimeout = GenDate.TicksPerDay * 2; // 쓰러진 동료를 기다려 주는 시간
        private const int BeastMemoryTicks = 2500;
        private const int CrowdWaitTicks = GenDate.TicksPerHour; // 의식 전에 모두 모이기를 기다리는 최대 시간
        private const int AssaultGiveUpTicks = 30000;
        private const float WatchRadius = 12f;

        private Faction faction;
        public Thing tree;
        public CellRect house;
        public List<PlanItem> plan = new List<PlanItem>();
        public List<IntVec3> beds = new List<IntVec3>();
        public List<IntVec3> bedsPlaced = new List<IntVec3>();
        public Pawn ritualist;
        private int stayTicks;
        private int arriveTick = -1;
        private int phaseTick;
        private int grassAdded;
        private PilgrimPhase phase;
        public int nextGatherSearchTick;

        // 경계 상태. 저장하지 않고 불러온 뒤 다시 판단합니다.
        private bool alarm;
        private Pawn beast;
        private int beastTick;
        private readonly PilgrimCeremony ceremony = new PilgrimCeremony();

        private bool burning;
        private Pawn front;
        private Pawn roadVictim;
        private int roadHitTick = -9999;
        private int roadDangerTick;

        // 적과 맞선 동료. 모두 이 사람 곁으로 가서 함께 싸웁니다.
        public Pawn Front => front != null && front.Spawned && !front.Downed ? front : null;
        public bool Alarm => alarm;
        public bool Burning => burning;
        // 죽거나 쓰러진 동물은 바로 제외합니다. 아니면 같은 틱에 공격 작업을 끝없이 다시 고릅니다.
        public Pawn Beast => beast != null && beast.Spawned && !beast.Dead && !beast.Downed ? beast : null;
        public PilgrimPhase Phase => phase;
        public IntVec3 Center => house.CenterCell;
        // 문 바깥. 나무를 내리고 짐 동물이 머무는 곳.
        public IntVec3 Yard => new IntVec3(house.minX - 3, 0, house.minZ + 4);
        public bool TreeAlive => tree != null && tree.Spawned;
        public IEnumerable<Pawn> People => lord.ownedPawns.Where(p => p.RaceProps.Humanlike && p.Spawned);
        public IEnumerable<Pawn> Carriers => lord.ownedPawns.Where(p => p.RaceProps.Animal && p.Spawned && !p.Dead);
        private static int Now => Find.TickManager.TicksGame;

        public override bool AllowStartNewGatherings => false;

        public LordJob_AnimaPilgrims()
        {
        }

        public LordJob_AnimaPilgrims(Map map, Faction faction, Thing tree, CellRect house, int people, int stayTicks)
        {
            this.faction = faction;
            this.tree = tree;
            this.house = house;
            this.stayTicks = stayTicks;
            PilgrimHouse.MakePlan(house, people, plan, beds);
            PilgrimHouse.MarkExisting(map, house, plan);
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_Travel travel = new LordToil_PilgrimTravel(Yard);
            LordToil_PilgrimCamp camp = new LordToil_PilgrimCamp();
            LordToil_ExitMap leave = new LordToil_ExitMap(LocomotionUrgency.Walk, false, true);
            LordToil_PilgrimAssault assault = new LordToil_PilgrimAssault();
            LordToil_ExitMap giveUp = new LordToil_ExitMap(LocomotionUrgency.Jog, false, true);
            graph.StartingToil = travel;
            graph.AddToil(camp);
            graph.AddToil(leave);
            graph.AddToil(assault);
            graph.AddToil(giveUp);
            // 저장파일이 순서로 단계와 전환을 찾으므로 새 것은 맨 뒤에 붙입니다.
            LordToil_PilgrimDefend defend = new LordToil_PilgrimDefend();
            graph.AddToil(defend);

            Transition retaliate = new Transition(travel, assault);
            retaliate.AddSources(camp, leave, defend);
            retaliate.AddTrigger(new Trigger_PawnHarmed(1f, true, Faction.OfPlayer));
            retaliate.AddTrigger(new Trigger_PilgrimArrested());
            retaliate.AddTrigger(new Trigger_Memo(RetaliateMemo));
            retaliate.AddPreAction(new TransitionAction_Custom(BecomeHostile));
            graph.AddTransition(retaliate, true);

            Transition arrive = new Transition(travel, camp);
            arrive.AddTrigger(new Trigger_Memo("TravelArrived"));
            arrive.AddTrigger(new Trigger_TicksPassed(TravelTimeout));
            graph.AddTransition(arrive);

            Transition goHome = new Transition(camp, leave);
            goHome.AddTrigger(new Trigger_Memo(LeaveMemo));
            goHome.AddPreAction(new TransitionAction_Custom(AbandonHouse));
            graph.AddTransition(goHome);

            Transition stopFighting = new Transition(assault, giveUp);
            stopFighting.AddTrigger(new Trigger_TicksPassed(AssaultGiveUpTicks));
            graph.AddTransition(stopFighting);

            Transition ambush = new Transition(travel, defend);
            ambush.AddTrigger(new Trigger_Memo(AmbushMemo));
            ambush.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(ambush);

            Transition moveOn = new Transition(defend, travel);
            moveOn.AddTrigger(new Trigger_Memo(RoadClearMemo));
            graph.AddTransition(moveOn);

            Transition stuck = new Transition(defend, camp);
            stuck.AddTrigger(new Trigger_TicksPassed(TravelTimeout));
            graph.AddTransition(stuck);
            return graph;
        }

        public void Retaliate()
        {
            lord.ReceiveMemo(RetaliateMemo);
        }

        private void BecomeHostile()
        {
            AbandonHouse();
            PilgrimUtility.SetPlayerRelation(faction, FactionRelationKind.Hostile);
            Find.LetterStack.ReceiveLetter("AnimaPilgrims_RetaliateLabel".Translate(), "AnimaPilgrims_RetaliateText".Translate(),
                LetterDefOf.ThreatBig, new LookTargets(People), faction);
        }

        // 집과 남은 나무를 주인 없는 것으로 두어 플레이어가 쓰거나 철거할 수 있게 합니다.
        private void AbandonHouse()
        {
            foreach (IntVec3 c in house)
            {
                foreach (Thing t in c.GetThingList(Map).ToList())
                {
                    if (t is Building && t.Faction == faction)
                    {
                        t.SetFaction(null);
                    }
                    else if (t.def.category == ThingCategory.Item && t.def.IsNutritionGivingIngestible)
                    {
                        t.SetForbidden(false, false); // 남기고 간 음식
                    }
                }
            }

            foreach (Thing wood in OwnWood().ToList())
            {
                wood.SetForbidden(false, false);
            }
        }

        // 이 무리가 모두 떠나거나 쓰러지면 세력 관계를 중립으로 되돌립니다.
        public override void Cleanup()
        {
            base.Cleanup();
            if (faction != null)
            {
                // 전투로 도망치거나 전멸해도 집을 주인 없는 상태로 남겨 다음 순례자나 플레이어가 쓸 수 있게 합니다.
                if (Map != null && Find.Maps.Contains(Map))
                {
                    AbandonHouse();
                }

                PilgrimUtility.SetPlayerRelation(faction, FactionRelationKind.Neutral);
            }
        }

        // ---- 머무르는 동안 ----

        public void CampStarted()
        {
            if (arriveTick < 0)
            {
                arriveTick = Now;
                phaseTick = Now;
                ClaimHouse();
            }
        }

        // 옛 집을 다시 쓸 때: 주인 없는 집 부분과 침낭을 순례자 것으로 바꿉니다.
        private void ClaimHouse()
        {
            PilgrimHouse.MarkExisting(Map, house, plan);
            foreach (Building part in house.Cells.SelectMany(c => c.GetThingList(Map)).OfType<Building>().Distinct().ToList())
            {
                if (part.Faction == null)
                {
                    part.SetFaction(faction);
                }
            }

            bedsPlaced.AddRange(beds.Where(c => BedAt(c) != null && !bedsPlaced.Contains(c)));
            FreeOldBeds();
        }

        // 떠난 순례자가 주인으로 남은 침낭을 비웁니다. 자리가 나면 땅바닥에서 자던 사람을 깨워 침낭으로 보냅니다.
        private void FreeOldBeds()
        {
            bool freed = false;
            foreach (Building_Bed bed in bedsPlaced.Select(BedAt).OfType<Building_Bed>().ToList())
            {
                foreach (Pawn owner in bed.OwnersForReading.Where(p => !p.Spawned || p.Map != Map).ToList())
                {
                    owner.ownership?.UnclaimBed();
                    if (bed.OwnersForReading.Contains(owner))
                    {
                        bed.CompAssignableToPawn.ForceRemovePawn(owner);
                    }

                    freed = true;
                }
            }

            foreach (Pawn pawn in People.Where(p => freed && !p.Downed && p.CurJobDef == JobDefOf.LayDown && !p.InBed()).ToList())
            {
                StopJob(pawn);
            }
        }

        // ---- 집으로 가는 길 ----

        // 길에서 습격받아 멈춰 싸우는 중.
        public bool OnRoad => !(lord.CurLordToil is LordToil_PilgrimCamp);
        public IntVec3 RoadSpot => Front?.Position ?? People.Select(p => p.Position).DefaultIfEmpty(Yard).First();

        // 상단처럼, 적이 다가오거나 공격받으면 멈춰서 함께 싸우고, 조용해지면 부상자를 치료한 뒤 다시 갑니다.
        public void RoadTick(bool fighting)
        {
            if (Now % 60 != 0)
            {
                return;
            }

            if (beast != null && (!beast.Spawned || beast.Dead || beast.Downed || Now - beastTick > BeastMemoryTicks))
            {
                beast = null;
            }

            front = People.FirstOrDefault(p => !p.Downed && EnemyNear(p.Position, JobGiver_PilgrimRally.EngageRadius))
                ?? (Now - roadHitTick < RoadCalmTicks ? roadVictim : null);
            alarm = Front != null;
            if (alarm || Beast != null)
            {
                roadDangerTick = Now;
                if (!fighting)
                {
                    lord.ReceiveMemo(AmbushMemo);
                }

                return;
            }

            if (!fighting)
            {
                return;
            }

            RejoinRecovered();
            int calm = Now - roadDangerTick;
            if (calm > RoadTendTimeout || (calm > RoadCalmTicks && !Comrades().Any(p => p.RaceProps.Humanlike && p.health.HasHediffsNeedingTend())))
            {
                lord.ReceiveMemo(RoadClearMemo);
            }
        }

        public void Notify_RoadHarmed(Pawn victim, DamageInfo dinfo)
        {
            Notify_Harmed(victim, dinfo);
            Thing attacker = dinfo.Instigator;
            if (attacker != null && attacker.Faction != Faction.OfPlayer && attacker.HostileTo(faction))
            {
                roadVictim = victim;
                roadHitTick = Now;
            }
        }

        // ---- 경계와 부상자 ----

        // 이 무리의 순례자와 머팔로. 쓰러져 무리에서 빠진 동료도 포함합니다.
        public IEnumerable<Pawn> Comrades()
        {
            return Map.mapPawns.SpawnedPawnsInFaction(faction).Where(p => !p.Dead && p.HostFaction == null);
        }

        public bool EnemyNear(IntVec3 cell, float radius)
        {
            return Map.attackTargetsCache.TargetsHostileToFaction(faction).Any(t => t.Thing is Pawn p && p.Spawned
                && p.Position.InHorDistOf(cell, radius) && GenHostility.IsActiveThreatTo(t, faction));
        }

        private void UpdateAlarm()
        {
            if (beast != null && (!beast.Spawned || beast.Dead || beast.Downed || Now - beastTick > BeastMemoryTicks))
            {
                beast = null;
            }

            Pawn before = Front;
            front = People.FirstOrDefault(p => !p.Downed && EnemyNear(p.Position, JobGiver_PilgrimRally.EngageRadius));
            bool danger = front != null || EnemyNear(Center, 50f) || (TreeAlive && EnemyNear(tree.Position, 45f)) || People.ToList().Any(p => EnemyNear(p.Position, 25f));
            if ((danger && !alarm) || (front != null && before == null))
            {
                InterruptPeople(null, null, true); // 사냥 나간 사람도 불러들입니다.
            }

            alarm = danger;
        }

        // 소방 범위: 집과 영혼나무 근처.
        public bool NearCamp(IntVec3 cell)
        {
            return house.ExpandedBy(12).Contains(cell) || (TreeAlive && cell.InHorDistOf(tree.Position, 15f));
        }

        // 불이 나면 하던 일(잠·기도 등)을 멈추고 끄게 합니다. 치료·사냥 중인 사람과 의식 진행자는 그대로 둡니다.
        private void UpdateFire()
        {
            List<Thing> fires = Map.listerThings.ThingsOfDef(ThingDefOf.Fire).Where(f => NearCamp(f.Position)).ToList();
            bool started = fires.Count > 0 && !burning;
            burning = fires.Count > 0;
            if (!started && (Now % 600 != 0 || !fires.Any(f => !Map.reservationManager.IsReservedByAnyoneOf(f, faction))))
            {
                return;
            }

            foreach (Pawn pawn in People.ToList())
            {
                if (alarm || (phase == PilgrimPhase.Ritual && pawn == ritualist))
                {
                    continue;
                }

                JobDef current = pawn.CurJobDef;
                if (!pawn.Downed && current != null && !pawn.WorkTagIsDisabled(WorkTags.Firefighting) && current != JobDefOf.BeatFire
                    && current != PilgrimDefOf.AnimaPilgrims_Hunt && current != PilgrimDefOf.AnimaPilgrims_Care
                    && current != PilgrimDefOf.AnimaPilgrims_Rescue)
                {
                    StopJob(pawn);
                }
            }
        }

        // 집 앞으로 가져온 사냥감. 플레이어 물건과 구분하려고 금지 상태인 것만 봅니다.
        public Corpse GameToButcher(Pawn pawn)
        {
            return Map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>().FirstOrDefault(c => c.InnerPawn.RaceProps.Animal
                && c.InnerPawn.Faction == null && c.Position.InHorDistOf(Yard, 10f) && c.IsForbidden(Faction.OfPlayer)
                && c.GetRotStage() == RotStage.Fresh && pawn.CanReserveAndReach(c, PathEndMode.Touch, Danger.Some));
        }

        // 적이 아닌 동물(포식자, 덤벼든 사냥감)이 동료를 다치게 하면 근처 순례자가 함께 공격합니다.
        public void Notify_Harmed(Pawn victim, DamageInfo dinfo)
        {
            if (!(dinfo.Instigator is Pawn attacker) || !attacker.RaceProps.Animal || attacker.Faction != null || !attacker.Spawned)
            {
                return;
            }

            beastTick = Now;
            if (beast != attacker)
            {
                beast = attacker;
                InterruptPeople(victim, victim.Position);
            }
        }

        private void InterruptPeople(Pawn except, IntVec3? near, bool alarmHunt = false)
        {
            foreach (Pawn pawn in People.ToList())
            {
                JobDef current = pawn.CurJobDef;
                bool fighting = current == JobDefOf.AttackMelee || current == JobDefOf.AttackStatic || current == JobDefOf.Wait_Combat
                    || (current == PilgrimDefOf.AnimaPilgrims_Hunt && (!alarmHunt || pawn.CurJob.targetA.Thing == Beast));
                if (pawn != except && !pawn.Downed && current != null && !fighting
                    && (near == null || pawn.Position.InHorDistOf(near.Value, 40f)))
                {
                    StopJob(pawn);
                }
            }
        }

        // 먹던 음식은 바닥에 버리지 않고 소지품에 다시 넣습니다.
        private static void StopJob(Pawn pawn)
        {
            Thing food = pawn.CurJobDef == JobDefOf.Ingest ? pawn.carryTracker?.CarriedThing : null;
            if (food != null)
            {
                pawn.carryTracker.innerContainer.TryTransferToContainer(food, pawn.inventory.innerContainer, food.stackCount, true);
            }

            pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }

        // ---- 함께 쓰는 식량: 집 안 바닥 ----

        // 집 안에 모아 둔 재료와 식사.
        public IEnumerable<Thing> Pantry(Pawn pawn)
        {
            return house.Cells.SelectMany(c => c.GetThingList(Map)).Where(t => t.def.category == ThingCategory.Item
                && PilgrimUtility.IsEdible(pawn, t) && t.GetRotStage() == RotStage.Fresh).ToList();
        }

        public float PantryNutrition(Pawn pawn, System.Func<Thing, bool> filter)
        {
            return Pantry(pawn).Where(filter).Sum(t => t.GetStatValue(StatDefOf.Nutrition) * t.stackCount);
        }

        // 무리 전체(집 안 + 모든 소지품)의 1인당 영양. 재료는 요리했을 때의 양으로 셉니다.
        public float NutritionPerPerson(Pawn pawn, bool readyOnly)
        {
            List<Pawn> people = People.ToList();
            float ready = PantryNutrition(pawn, t => !PilgrimUtility.IsRaw(t)) + people.Sum(p => PilgrimUtility.Nutrition(p, t => PilgrimUtility.IsReadyFood(p, t)));
            float raw = readyOnly ? 0f : PantryNutrition(pawn, PilgrimUtility.IsRaw) + people.Sum(p => PilgrimUtility.Nutrition(p, PilgrimUtility.IsRaw));
            return (ready + raw * JobDriver_PilgrimCook.CookedGain) / Mathf.Max(1, people.Count);
        }

        public bool Cooking => People.Any(p => p.CurJobDef == PilgrimDefOf.AnimaPilgrims_Cook);

        // 음식을 내려놓을 집 안 바닥. 같은 음식 더미에 먼저 쌓고, 없으면 모닥불에서 가까운 빈칸. 모닥불이 없거나 자리가 없으면 Invalid.
        public IntVec3 PantryCell(ThingDef food)
        {
            Thing fire = Campfire();
            if (fire == null)
            {
                return IntVec3.Invalid;
            }

            List<IntVec3> open = house.Cells.Where(c => c.Standable(Map) && !c.GetThingList(Map).Any(t => t is Building))
                .OrderBy(c => c.DistanceToSquared(fire.Position)).ToList();
            IntVec3 pile = open.Where(c => c.GetThingList(Map).Any(t => t.def == food && t.stackCount < food.stackLimit)).DefaultIfEmpty(IntVec3.Invalid).First();
            return pile.IsValid ? pile : open.Where(c => !c.GetThingList(Map).Any(t => t.def.category == ThingCategory.Item)).DefaultIfEmpty(IntVec3.Invalid).First();
        }

        // 소지품의 음식을 집 안에 내려놓습니다. 정착민이 가져가지 않게 금지해 둡니다.
        public void PutInPantry(Pawn pawn, Thing food)
        {
            IntVec3 cell = PantryCell(food.def);
            if (cell.IsValid)
            {
                pawn.inventory.innerContainer.TryDrop(food, cell, Map, ThingPlaceMode.Near, out _,
                    (t, n) => t.SetForbidden(true, false), c => house.Contains(c));
            }
        }

        // 집·영혼나무 근처 바닥에 떨어진 음식(집 안은 제외). 정착지의 생활 구역과 구역(저장·재배) 안의 것은 건드리지 않습니다.
        public Thing FoodOnGround(Pawn pawn)
        {
            return Map.listerThings.ThingsInGroup(ThingRequestGroup.FoodSourceNotPlantOrTree)
                .Where(t => t.def.category == ThingCategory.Item && !house.Contains(t.Position) && NearCamp(t.Position) && !Map.areaManager.Home[t.Position]
                    && Map.zoneManager.ZoneAt(t.Position) == null && t.GetRotStage() == RotStage.Fresh && PilgrimUtility.IsEdible(pawn, t))
                .OrderBy(t => t.Position.DistanceToSquared(pawn.Position))
                .FirstOrDefault(t => pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some));
        }

        // 쓰러지면 무리에서 빠지므로, 회복한 동료를 다시 넣습니다. 혼자 맵을 떠나던 중이면 멈추고 돌아옵니다.
        private void RejoinRecovered()
        {
            foreach (Pawn pawn in Comrades().ToList())
            {
                if (!pawn.Downed && !pawn.InMentalState && pawn.GetLord() == null)
                {
                    lord.AddPawn(pawn);
                    if (!pawn.InBed() && pawn.CurJob != null)
                    {
                        StopJob(pawn);
                    }
                }
            }
        }

        private void SetPhase(PilgrimPhase next, bool interrupt, Pawn except = null)
        {
            phase = next;
            phaseTick = Now;
            if (!interrupt)
            {
                return;
            }

            foreach (Pawn pawn in People.ToList())
            {
                if (pawn != except && !pawn.Downed && pawn.jobs?.curJob != null)
                {
                    StopJob(pawn);
                }
            }
        }

        public void CampTick()
        {
            if (Now % 60 == 0)
            {
                UpdateAlarm();
                UpdateFire();
                UpdatePhase();
            }

            // 단계가 바뀌며 무리가 떠났으면 여기서 멈춥니다.
            if (!(lord.CurLordToil is LordToil_PilgrimCamp))
            {
                return;
            }

            if (phase == PilgrimPhase.Ritual && TreeAlive && ritualist?.jobs?.curDriver is JobDriver_PilgrimRitual ritual && ritual.Performing)
            {
                ceremony.Tick(tree, ritualist);
            }

            if (Now % 250 == 0)
            {
                RejoinRecovered();
                List<Pawn> praying = People.Where(p => p.jobs?.curDriver is JobDriver_PilgrimPray driver && driver.Praying).ToList();
                if (praying.Count > 0)
                {
                    GrowGrass();
                    GiveWatchedThoughts(praying);
                }
            }

            if (Now % 2500 == 0)
            {
                FreeOldBeds();
                TendCamp();
            }
        }

        private void UpdatePhase()
        {
            int inPhase = Now - phaseTick;
            if (!TreeAlive && phase != PilgrimPhase.Pack)
            {
                GiveUp();
                return;
            }

            switch (phase)
            {
                case PilgrimPhase.Unload:
                    if (!Carriers.Any(HasWood) || inPhase > UnloadTimeout)
                    {
                        SetPhase(PilgrimPhase.Build, false);
                    }

                    break;
                case PilgrimPhase.Build:
                    bool finished = plan.All(p => p.done);
                    if (finished)
                    {
                        RoofHouse();
                    }

                    if (finished || inPhase > BuildTimeout)
                    {
                        SetPhase(PilgrimPhase.Furnish, false);
                    }

                    break;
                case PilgrimPhase.Furnish:
                    if (bedsPlaced.Count >= beds.Count || !AnyBedLeftToPlace() || inPhase > FurnishTimeout)
                    {
                        SetPhase(PilgrimPhase.Worship, false);
                    }

                    break;
                case PilgrimPhase.Worship:
                    if (RitualReady() && PickRitualist())
                    {
                        Messages.Message("AnimaPilgrims_RitualStarted".Translate(), tree, MessageTypeDefOf.NeutralEvent);
                        SetPhase(PilgrimPhase.Ritual, true);
                    }
                    else if (Now - arriveTick >= stayTicks)
                    {
                        GiveUp();
                    }

                    break;
                case PilgrimPhase.Ritual:
                    if (!RitualReady() || inPhase > RitualTimeout || (!RitualistUsable(ritualist) && !PickRitualist()))
                    {
                        GiveUp();
                    }

                    break;
                case PilgrimPhase.Pack:
                    bool patients = Comrades().Any(p => p.Downed);
                    if (patients ? inPhase > PatientWaitTimeout : PackingDone() || inPhase > PackTimeout)
                    {
                        Messages.Message("AnimaPilgrims_Leaving".Translate(), new LookTargets(People), MessageTypeDefOf.NeutralEvent);
                        lord.ReceiveMemo(LeaveMemo);
                    }

                    break;
            }
        }

        private void GiveUp()
        {
            Messages.Message("AnimaPilgrims_LeaveNoRitual".Translate(), new LookTargets(People), MessageTypeDefOf.NeutralEvent);
            SetPhase(PilgrimPhase.Pack, true);
        }

        // ---- 영혼잔디와 의식 ----

        private CompSpawnSubplant Subplants => tree.TryGetComp<CompSpawnSubplant>();

        private int RequiredGrass
        {
            get
            {
                CompPsylinkable link = tree.TryGetComp<CompPsylinkable>();
                Pawn pawn = RitualistUsable(ritualist) ? ritualist : BestRitualist();
                return link == null || pawn == null ? 20 : link.GetRequiredPlantCount(pawn);
            }
        }

        private int GrassCount => Subplants?.SubplantsForReading.Count(p => p != null && p.Spawned) ?? 0;

        // 떠나기 하루 전에 필요한 수가 채워지도록, 누군가 기도하는 동안 조금씩 자라게 합니다.
        private void GrowGrass()
        {
            CompSpawnSubplant comp = Subplants;
            if (comp == null || phase == PilgrimPhase.Pack || phase == PilgrimPhase.Ritual)
            {
                return;
            }

            int required = RequiredGrass;
            float progress = (Now - arriveTick) / (float)Mathf.Max(1, stayTicks - GenDate.TicksPerDay);
            int target = Mathf.FloorToInt(required * Mathf.Clamp01(progress));
            if (grassAdded < target || (target >= required && GrassCount < required))
            {
                int before = GrassCount;
                comp.AddProgress(1f, true);
                grassAdded += Mathf.Max(0, GrassCount - before);
            }
        }

        private bool RitualReady()
        {
            int required = RequiredGrass;
            return TreeAlive && grassAdded >= required && GrassCount >= required;
        }

        private static bool RitualistUsable(Pawn pawn)
        {
            return pawn != null && pawn.Spawned && !pawn.Downed && !pawn.InMentalState && pawn.GetPsylinkLevel() < pawn.GetMaxPsylinkLevel();
        }

        private Pawn BestRitualist()
        {
            return People.Where(RitualistUsable).OrderBy(p => p.GetPsylinkLevel()).ThenByDescending(p => p.ageTracker.AgeBiologicalYears).FirstOrDefault();
        }

        private bool PickRitualist()
        {
            ritualist = BestRitualist();
            return ritualist != null;
        }

        // 의식에 오는 순례자가 모두 자리에 섰거나, 기다릴 만큼 기다렸으면 시작합니다.
        public bool CrowdReady => Now - phaseTick > CrowdWaitTicks || People.Where(p => p != ritualist && p.CurJobDef == PilgrimDefOf.AnimaPilgrims_Attend)
            .All(p => p.jobs.curDriver is JobDriver_PilgrimPray driver && driver.Praying);

        public void CompleteRitual(Pawn pawn)
        {
            CompPsylinkable link = tree.TryGetComp<CompPsylinkable>();
            if (phase != PilgrimPhase.Ritual || link == null || !RitualReady())
            {
                return;
            }

            // 게임의 의식 마무리: 영혼잔디를 쓰고 초능력을 1단계 올립니다.
            link.FinishLinkingRitual(pawn, 0);
            PilgrimCeremony.Finish(tree);
            Thing gift = ThingMaker.MakeThing(ThingDefOf.PsychicAmplifier);
            GenPlace.TryPlaceThing(gift, pawn.Position, Map, ThingPlaceMode.Near);
            Find.LetterStack.ReceiveLetter("AnimaPilgrims_RitualDoneLabel".Translate(), "AnimaPilgrims_RitualDoneText".Translate(pawn.LabelShort),
                LetterDefOf.PositiveEvent, gift, faction);
            SetPhase(PilgrimPhase.Pack, true, pawn); // 의식을 마친 본인의 작업은 스스로 끝납니다.
        }

        private void GiveWatchedThoughts(List<Pawn> praying)
        {
            foreach (Pawn colonist in Map.mapPawns.FreeColonistsSpawned)
            {
                if (colonist.Awake() && !colonist.Downed && colonist.needs?.mood != null && praying.Any(p =>
                        p.Position.InHorDistOf(colonist.Position, WatchRadius) && GenSight.LineOfSight(colonist.Position, p.Position, Map)))
                {
                    colonist.needs.mood.thoughts.memories.TryGainMemory(PilgrimDefOf.AnimaPilgrims_WatchedPrayer);
                }
            }
        }

        // ---- 집과 짐 ----

        private static bool HasWood(Pawn carrier)
        {
            return carrier.inventory.innerContainer.Contains(ThingDefOf.WoodLog);
        }

        public Pawn CarrierWithWood(Pawn forPawn)
        {
            return Carriers.FirstOrDefault(c => HasWood(c) && forPawn.CanReserveAndReach(c, PathEndMode.Touch, Danger.Some));
        }

        public void DropWood(Pawn carrier)
        {
            foreach (Thing wood in carrier.inventory.innerContainer.Where(t => t.def == ThingDefOf.WoodLog).ToList())
            {
                carrier.inventory.innerContainer.TryDrop(wood, Yard, Map, ThingPlaceMode.Near, out _,
                    (t, n) => t.SetForbidden(true, false), c => !house.Contains(c));
            }
        }

        // 짐 자리 근처의 금지된 나무만 자기 것으로 봅니다(플레이어 물건은 건드리지 않음).
        private IEnumerable<Thing> OwnWood()
        {
            return Map.listerThings.ThingsOfDef(ThingDefOf.WoodLog)
                .Where(t => t.Spawned && t.Position.InHorDistOf(Yard, 16f) && t.IsForbidden(Faction.OfPlayer));
        }

        public Thing WoodFor(Pawn pawn, int count)
        {
            List<Thing> stacks = OwnWood().Where(t => pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some)).ToList();
            Thing enough = stacks.Where(t => t.stackCount >= count).OrderBy(t => t.Position.DistanceToSquared(pawn.Position)).FirstOrDefault();
            if (enough != null || stacks.Count == 0 || stacks.Sum(t => t.stackCount) < count)
            {
                return enough;
            }

            // 자투리 나무를 한 더미로 모읍니다.
            Thing pile = stacks[0];
            for (int i = 1; i < stacks.Count && pile.stackCount < count; i++)
            {
                pile.TryAbsorbStack(stacks[i], true);
            }

            return pile.stackCount >= count ? pile : null;
        }

        public void FinishItem(PlanItem item)
        {
            if (item.remove)
            {
                item.cell.GetThingList(Map).FirstOrDefault(t => t.def == item.def && t.Position == item.cell)?.Destroy();
                item.done = true;
                return;
            }

            ClearPlants(item.def, item.cell);
            Thing thing = ThingMaker.MakeThing(item.def, item.stuff);
            thing.SetFactionDirect(faction);
            GenSpawn.Spawn(thing, item.cell, Map, WipeMode.VanishOrMoveAside);
            item.done = true;
        }

        private void ClearPlants(ThingDef def, IntVec3 cell)
        {
            foreach (IntVec3 c in GenAdj.OccupiedRect(cell, Rot4.North, def.size))
            {
                c.GetPlant(Map)?.Destroy();
            }
        }

        private void RoofHouse()
        {
            foreach (IntVec3 c in house)
            {
                Plant plant = c.GetPlant(Map);
                if (plant != null && plant.def.plant.IsTree)
                {
                    plant.Destroy();
                }

                if (!c.Roofed(Map))
                {
                    Map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
                }
            }
        }

        public static MinifiedThing PackedBedIn(Pawn holder)
        {
            return holder.inventory.innerContainer.OfType<MinifiedThing>().FirstOrDefault(m => m.InnerThing?.def == ThingDefOf.Bedroll);
        }

        // 침낭이 있는 곳: 짐 동물, 또는 (짐 동물이 죽어) 바닥에 떨어진 것.
        public Thing PackedBedSource()
        {
            return (Thing)Carriers.FirstOrDefault(c => PackedBedIn(c) != null)
                ?? Map.listerThings.ThingsInGroup(ThingRequestGroup.MinifiedThing).FirstOrDefault(t =>
                    t is MinifiedThing m && m.InnerThing?.def == ThingDefOf.Bedroll && m.InnerThing.Faction == null
                    && t.Position.InHorDistOf(Center, 25f) && t.IsForbidden(Faction.OfPlayer));
        }

        private bool AnyBedLeftToPlace()
        {
            return PackedBedSource() != null || People.Any(p => PackedBedIn(p) != null);
        }

        public void PlaceBed(Pawn pawn, IntVec3 cell)
        {
            MinifiedThing packed = PackedBedIn(pawn);
            if (packed == null || bedsPlaced.Contains(cell))
            {
                return;
            }

            Thing bed = packed.InnerThing;
            packed.InnerThing = null;
            packed.Destroy();
            ClearPlants(bed.def, cell);
            bed.SetFactionDirect(faction);
            GenSpawn.Spawn(bed, cell, Map, Rot4.North, WipeMode.VanishOrMoveAside);
            bedsPlaced.Add(cell);
        }

        public Thing BedToPack(Pawn pawn)
        {
            foreach (IntVec3 c in bedsPlaced)
            {
                Thing bed = BedAt(c);
                if (bed is Building_Bed place && !place.AnyOccupants && pawn.CanReserveAndReach(bed, PathEndMode.Touch, Danger.Some))
                {
                    return bed;
                }
            }

            return null;
        }

        private Thing BedAt(IntVec3 cell)
        {
            Thing bed = cell.GetFirstThing(Map, ThingDefOf.Bedroll);
            return bed != null && bed.Faction == faction ? bed : null;
        }

        private bool PackingDone()
        {
            return bedsPlaced.All(c => BedAt(c) == null) && (!Carriers.Any() || !People.Any(p => !p.Downed && PackedBedIn(p) != null));
        }

        // 모닥불을 꺼지지 않게 돌보고, 짐 동물이 굶지 않게 하고, 절반 넘게 굶주리면 떠납니다.
        private void TendCamp()
        {
            CompRefuelable fire = Campfire()?.TryGetComp<CompRefuelable>();
            if (fire != null && fire.Fuel < 6f)
            {
                fire.Refuel(8f);
            }

            foreach (Pawn carrier in Carriers)
            {
                if (carrier.needs?.food != null && carrier.needs.food.CurLevelPercentage < 0.25f)
                {
                    carrier.needs.food.CurLevelPercentage = 0.5f;
                }
            }

            // 굶어 쓰러진 사람은 무리에서 빠지므로 Comrades로 셉니다.
            List<Pawn> people = Comrades().Where(p => p.RaceProps.Humanlike).ToList();
            int starving = people.Count(p => (p.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.Malnutrition)?.Severity ?? 0f) > 0.3f);
            if (starving > 0 && starving * 2 >= people.Count && phase != PilgrimPhase.Pack && phase != PilgrimPhase.Ritual)
            {
                GiveUp();
            }
        }

        public Thing Campfire()
        {
            PlanItem item = plan.FirstOrDefault(p => p.done && p.def == ThingDefOf.Campfire);
            return item?.cell.GetFirstThing(Map, ThingDefOf.Campfire);
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref faction, "faction");
            Scribe_References.Look(ref tree, "tree");
            Scribe_Values.Look(ref house, "house");
            Scribe_Collections.Look(ref plan, "plan", LookMode.Deep);
            Scribe_Collections.Look(ref beds, "beds", LookMode.Value);
            Scribe_Collections.Look(ref bedsPlaced, "bedsPlaced", LookMode.Value);
            Scribe_References.Look(ref ritualist, "ritualist");
            Scribe_Values.Look(ref stayTicks, "stayTicks");
            Scribe_Values.Look(ref arriveTick, "arriveTick", -1);
            Scribe_Values.Look(ref phaseTick, "phaseTick");
            Scribe_Values.Look(ref grassAdded, "grassAdded");
            Scribe_Values.Look(ref phase, "phase");
        }
    }

    public class LordToil_PilgrimCamp : LordToil
    {
        private LordJob_AnimaPilgrims Job => (LordJob_AnimaPilgrims)lord.LordJob;

        public override IntVec3 FlagLoc => Job.Center;

        public override void Init()
        {
            base.Init();
            Job.CampStarted();
        }

        public override void UpdateAllDuties()
        {
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = pawn.RaceProps.Humanlike
                    ? new PawnDuty(PilgrimDefOf.AnimaPilgrims_Stay, Job.Center, 100f)
                    : new PawnDuty(PilgrimDefOf.AnimaPilgrims_Carrier, Job.Yard, 10f);
            }
        }

        public override void Notify_PawnDamaged(Pawn victim, DamageInfo dinfo)
        {
            base.Notify_PawnDamaged(victim, dinfo);
            Job.Notify_Harmed(victim, dinfo);
        }

        public override void LordToilTick()
        {
            Job.CampTick();
        }
    }

    // 집터로 가는 길. 습격받으면 LordToil_PilgrimDefend로 바뀝니다.
    public class LordToil_PilgrimTravel : LordToil_Travel
    {
        private LordJob_AnimaPilgrims Job => (LordJob_AnimaPilgrims)lord.LordJob;

        public LordToil_PilgrimTravel(IntVec3 dest) : base(dest)
        {
        }

        public override void Notify_PawnDamaged(Pawn victim, DamageInfo dinfo)
        {
            base.Notify_PawnDamaged(victim, dinfo);
            Job.Notify_RoadHarmed(victim, dinfo);
        }

        public override void LordToilTick()
        {
            base.LordToilTick();
            if (lord.CurLordToil == this)
            {
                Job.RoadTick(false);
            }
        }
    }

    // 길에서 멈춰 함께 싸우고 부상자를 치료합니다.
    public class LordToil_PilgrimDefend : LordToil
    {
        private LordJob_AnimaPilgrims Job => (LordJob_AnimaPilgrims)lord.LordJob;

        public override IntVec3 FlagLoc => Job.RoadSpot;

        public override void UpdateAllDuties()
        {
            IntVec3 spot = Job.RoadSpot;
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = pawn.RaceProps.Humanlike
                    ? new PawnDuty(PilgrimDefOf.AnimaPilgrims_Defend, spot, 100f)
                    : new PawnDuty(PilgrimDefOf.AnimaPilgrims_Carrier, spot, 10f);
            }
        }

        public override void Notify_PawnDamaged(Pawn victim, DamageInfo dinfo)
        {
            base.Notify_PawnDamaged(victim, dinfo);
            Job.Notify_RoadHarmed(victim, dinfo);
        }

        public override void LordToilTick()
        {
            Job.RoadTick(true);
        }
    }

    // 사람은 정착지를 공격하고, 짐 동물은 맵 밖으로 달아납니다.
    public class LordToil_PilgrimAssault : LordToil_AssaultColony
    {
        public LordToil_PilgrimAssault() : base(false, false)
        {
        }

        public override void UpdateAllDuties()
        {
            base.UpdateAllDuties();
            foreach (Pawn pawn in lord.ownedPawns)
            {
                if (pawn.RaceProps.Animal)
                {
                    pawn.mindState.duty = new PawnDuty(DutyDefOf.ExitMapBest) { locomotion = LocomotionUrgency.Jog };
                }
            }
        }
    }

    public class Trigger_PilgrimArrested : Trigger
    {
        public override bool ActivateOn(Lord lord, TriggerSignal signal)
        {
            return signal.type == TriggerSignalType.PawnArrestAttempted;
        }
    }

    // 순례자가 맵에 있는 동안 그들의 집(벽·문·가구·침낭)은 플레이어가 점거(철거·분리 포함)할 수 없습니다. 두고 떠난 집은 주인이 없어 전처럼 됩니다.
    [HarmonyPatch(typeof(Building), nameof(Building.ClaimableBy))]
    public static class Patch_Building_ClaimableBy
    {
        public static void Postfix(Building __instance, Faction by, ref AcceptanceReport __result)
        {
            if (__result.Accepted && by == Faction.OfPlayer && __instance.Spawned
                && __instance.Faction?.def == PilgrimDefOf.AnimaPilgrims_Faction && PilgrimUtility.JobsOn(__instance.Map).Any())
            {
                __result = "AnimaPilgrims_HouseInUse".Translate();
            }
        }
    }

    // 플레이어가 순례자들이 숭배하는 영혼나무를 베면 반격합니다.
    [HarmonyPatch(typeof(Plant), nameof(Plant.PlantCollected))]
    public static class Patch_Plant_PlantCollected
    {
        public static void Prefix(Plant __instance, Pawn by)
        {
            if (by?.Faction == Faction.OfPlayer)
            {
                TreeHarm.Notify(__instance);
            }
        }
    }

    // 플레이어가 무기로 영혼나무를 부숴도 같습니다.
    [HarmonyPatch(typeof(Thing), nameof(Thing.Kill))]
    public static class Patch_Thing_Kill
    {
        public static void Prefix(Thing __instance, DamageInfo? dinfo)
        {
            if (__instance is Plant && dinfo?.Instigator?.Faction == Faction.OfPlayer)
            {
                TreeHarm.Notify(__instance);
            }
        }
    }

    public static class TreeHarm
    {
        public static void Notify(Thing plant)
        {
            if (plant.def != ThingDefOf.Plant_TreeAnima || !plant.Spawned)
            {
                return;
            }

            foreach (LordJob_AnimaPilgrims job in PilgrimUtility.JobsOn(plant.Map).ToList())
            {
                if (job.tree == plant)
                {
                    job.Retaliate();
                }
            }
        }
    }
}
