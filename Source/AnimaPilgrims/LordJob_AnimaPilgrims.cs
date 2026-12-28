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
        private const string RetreatMemo = "AnimaPilgrims_Retreat";
        private const int RetreatDeaths = 2; // 정착민의 폭발물에 이만큼 죽으면 후퇴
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
        private const int FinaleRaidTicks = GenDate.TicksPerHour / 2; // 마지막 의식을 시작하고 해적이 나타나기까지
        private const int OmenRaidTicks = GenDate.TicksPerHour * 3;   // 영혼나무가 예고하고 해적이 나타나기까지
        private const float OmenFromHour = 18.5f; // 예고하는 시각. 의식이 밤(21시~1시)에 시작되도록 맞춥니다.
        private const float OmenToHour = 22f;
        private const int MournTicks = GenDate.TicksPerHour * 2;      // 장로가 사라진 뒤 나무 곁을 지키는 시간
        private const float WitnessRadius = 40f;
        private const float WatchRadius = 12f;

        private Faction faction;
        public Thing tree;
        public CellRect house;
        private CellRect oldHouse; // 고쳐 쓰는 옛 집의 범위. 새로 지었으면 house와 같음
        private List<Thing> kept = new List<Thing>(); // 정착민이 가져가지 않게 금지해 둔 가죽·자재. 떠날 때 풉니다.
        public List<PlanItem> plan = new List<PlanItem>();
        public List<IntVec3> beds = new List<IntVec3>();
        public List<IntVec3> bedsPlaced = new List<IntVec3>();
        public Pawn ritualist;
        private int stayTicks;
        private int arriveTick = -1;
        private int phaseTick;
        private bool bedsFilled; // 이번 방문에서 모자란 침낭을 채웠는지
        private int grassAdded;
        private PilgrimPhase phase;
        public int nextGatherSearchTick;
        private int storyTick = -1; // 이번 방문의 이야기가 일어나는 때
        private bool storyTold;
        private List<Pawn> doubters = new List<Pawn>(); // 3번째 이야기: 기도를 거부하는 사람
        private Pawn vanishing; // 5번째 이야기: 의식을 마치고 곧 사라질 장로
        private bool huntRolled;
        private int huntTick = -1; // 쫓아온 해적이 나타나는 때
        private int blastDeaths; // 이번 방문에서 정착민의 폭발물에 죽은 순례자 수
        private bool finale;     // 마지막 의식(밤에 하는 긴 의식)을 치르는 중이거나 마침
        public int finaleTicks;  // 마지막 의식이 진행된 시간. 잠깐 끊겨도 이어서 합니다.
        private bool finaleRaid; // 마지막 의식을 막으러 온 해적을 보냈는지
        private int finaleRaidTick = -1; // 그 해적이 나타날 시각
        private int omenTick = -1;       // 영혼나무가 해적을 미리 알린 시각
        private bool omenForced;         // 개발자 모드로 예고했으면 밤과 영혼잔디를 따지지 않습니다.
        private bool askedFood;  // 이번 방문에서 굶주림 편지를 보냈는지
        private bool lit;        // 이번 방문에서 장로가 나무 곁에 빛을 띄웠는지
        private List<Pawn> blastHurt = new List<Pawn>(); // 정착민의 폭발물에 다친 뒤 다른 공격은 받지 않은 순례자

        // 경계 상태. 저장하지 않고 불러온 뒤 다시 판단합니다.
        private bool alarm;
        private Pawn beast;
        private int beastTick;
        private readonly PilgrimCeremony ceremony = new PilgrimCeremony();
        private PilgrimGraves graves = new PilgrimGraves(); // 죽은 동료의 매장과 무덤 기도 (저장함)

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
        public int ArriveTick => arriveTick;

        public PilgrimGraves Graves
        {
            get
            {
                graves.Bind(this);
                return graves;
            }
        }

        public bool Finale => finale;
        // 마지막 의식을 이끄는 장로. 적이 와도 싸우지 않고 의식을 계속합니다.
        public Pawn FinaleLeader => finale && phase == PilgrimPhase.Ritual ? ritualist : null;
        // 장로가 사라진 뒤 짐을 싸기 전까지 나무 곁을 지킵니다. 이때 phaseTick은 끝나는 시각입니다.
        public bool Mourning => finale && phase == PilgrimPhase.Pack && Now < phaseTick && TreeAlive;
        public IntVec3 Center => house.CenterCell;
        // 문 바깥. 나무를 내리고 짐 동물이 머무는 곳.
        public IntVec3 Yard => new IntVec3(house.minX - 3, 0, house.minZ + 4);
        public bool TreeAlive => tree != null && tree.Spawned;
        public bool Leaving => lord.CurLordToil is LordToil_ExitMap;
        public IEnumerable<Pawn> People => lord.ownedPawns.Where(p => p.RaceProps.Humanlike && p.Spawned);
        public IEnumerable<Pawn> Carriers => lord.ownedPawns.Where(p => p.RaceProps.Animal && p.Spawned && !p.Dead);
        private static int Now => Find.TickManager.TicksGame;

        public override bool AllowStartNewGatherings => false;

        public LordJob_AnimaPilgrims()
        {
        }

        public LordJob_AnimaPilgrims(Map map, Faction faction, Thing tree, CellRect house, CellRect oldHouse, int people, int stayTicks)
        {
            this.faction = faction;
            this.tree = tree;
            this.house = house;
            this.oldHouse = oldHouse;
            this.stayTicks = stayTicks;
            PilgrimHouse.MakePlan(house, people, plan, beds);
            PilgrimHouse.MarkExisting(map, house, oldHouse, plan);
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
            retaliate.AddTrigger(new Trigger_PilgrimTargeted());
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

            LordToil_ExitMap retreat = new LordToil_ExitMap(LocomotionUrgency.Jog, false, true);
            graph.AddToil(retreat);
            retaliate.AddSource(retreat);
            Transition fallBack = new Transition(travel, retreat);
            fallBack.AddSources(camp, defend);
            fallBack.AddTrigger(new Trigger_Memo(RetreatMemo));
            fallBack.AddPreAction(new TransitionAction_Custom(AbandonHouse));
            fallBack.AddPreAction(new TransitionAction_Message("AnimaPilgrims_BlastRetreat".Translate(), MessageTypeDefOf.NegativeEvent));
            fallBack.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(fallBack);
            return graph;
        }

        // ---- 정착민의 폭발물에 죽은 순례자 ----

        public override void LordJobTick()
        {
            base.LordJobTick();
            if (blastDeaths >= RetreatDeaths && !Leaving && !(lord.CurLordToil is LordToil_PilgrimAssault))
            {
                lord.ReceiveMemo(RetreatMemo);
            }

            if (Now % 60 == 0 && Retreating)
            {
                CallForFallen();
            }

            // 짐 동물이 다 나갈 때까지 문을 열어 둡니다. 이미 갇힌 채 저장된 경우도 풀립니다.
            if (Now % 60 == 0 && (Retreating || lord.CurLordToil is LordToil_PilgrimAssault) && Carriers.Any())
            {
                PropDoors(true);
            }

            if (Now % 60 == 0 && lord.CurLordToil is LordToil_PilgrimCamp)
            {
                SendCarriersOut();
            }
        }

        // ---- 짐 동물은 집 밖에 ----

        // 문이 열린 틈에 집 안으로 들어온 짐 동물을 마당으로 내보냅니다. 문은 Patch_Building_Door_PawnCanOpen이 열게 해 줍니다.
        private void SendCarriersOut()
        {
            foreach (Pawn carrier in Carriers.Where(p => house.Contains(p.Position) && !p.Downed && !p.InMentalState).ToList())
            {
                Job job = carrier.CurJob;
                if (job?.def == JobDefOf.Goto && !house.Contains(job.targetA.Cell))
                {
                    continue;
                }

                if (TryFindSpotOutside(carrier, out IntVec3 spot))
                {
                    Job leave = JobMaker.MakeJob(JobDefOf.Goto, spot);
                    leave.locomotionUrgency = LocomotionUrgency.Walk;
                    carrier.jobs.StartJob(leave, JobCondition.InterruptForced);
                }
            }
        }

        public bool TryFindSpotOutside(Pawn carrier, out IntVec3 spot)
        {
            return CellFinder.TryFindRandomCellNear(Yard, Map, 6, c => !house.Contains(c) && c.Standable(Map)
                && carrier.CanReach(c, PathEndMode.OnCell, Danger.Deadly), out spot);
        }

        // ---- 떠날 때 쓰러진 동료 들쳐메기 ----

        // 맵 밖으로 나가는 중(출발·후퇴·도망).
        public bool Retreating => lord.CurLordToil is LordToil_ExitMap || lord.CurLordToil is LordToil_PanicFlee;

        // 업고 갈 쓰러진 동료. 장로 먼저, 그다음 가까운 사람.
        public static Pawn FallenFor(Pawn carrier)
        {
            if (carrier.Downed || carrier.carryTracker?.CarriedThing != null || !carrier.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
            {
                return null;
            }

            Pawn elder = PilgrimStory.Current?.Elder;
            return carrier.Map.mapPawns.SpawnedPawnsInFaction(carrier.Faction)
                .Where(p => p != carrier && p.RaceProps.Humanlike && p.Downed && !p.Dead && p.HostFaction == null)
                .OrderByDescending(p => p == elder).ThenBy(p => p.Position.DistanceToSquared(carrier.Position))
                .FirstOrDefault(p => carrier.CanReserveAndReach(p, PathEndMode.Touch, Danger.Deadly));
        }

        // 이미 맵 밖으로 가던 사람도 돌아와 업게 합니다. 실제 작업은 Patch_JobGiver_ExitMap이 고릅니다.
        private void CallForFallen()
        {
            int waiting = Comrades().Count(p => p.RaceProps.Humanlike && p.Downed && !Map.reservationManager.IsReservedByAnyoneOf(p, faction));
            if (waiting == 0)
            {
                return;
            }

            foreach (Pawn pawn in People.Where(p => p.CurJobDef == JobDefOf.Goto && p.CurJob.exitMapOnArrival && FallenFor(p) != null).Take(waiting).ToList())
            {
                pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
        }

        // 쓰러져 무리에서 빠진 순례자도 세려고 세력과 맵으로 찾습니다.
        public static LordJob_AnimaPilgrims VisitOf(Pawn pawn)
        {
            return pawn.RaceProps.Humanlike && pawn.Faction?.def == PilgrimDefOf.AnimaPilgrims_Faction && pawn.MapHeld != null
                ? PilgrimUtility.JobsOn(pawn.MapHeld).FirstOrDefault() : null;
        }

        private static bool IsPlayerBlast(DamageInfo dinfo)
        {
            return dinfo.Instigator?.Faction == Faction.OfPlayer
                && (dinfo.Def.isExplosive || (dinfo.Weapon?.thingCategories?.Any(c => c.defName == "Grenades") ?? false));
        }

        public void Notify_BlastCheck(Pawn victim, DamageInfo dinfo)
        {
            if (!dinfo.Def.ExternalViolenceFor(victim))
            {
                return;
            }

            blastHurt.Remove(victim);
            if (IsPlayerBlast(dinfo))
            {
                blastHurt.Add(victim);
            }
        }

        public void Notify_PilgrimDied(Pawn victim, DamageInfo? dinfo, Hediff culprit)
        {
            bool bledOut = dinfo == null && culprit?.def == HediffDefOf.BloodLoss && blastHurt.Contains(victim);
            if (bledOut || (dinfo != null && IsPlayerBlast(dinfo.Value)))
            {
                blastDeaths++;
            }

            blastHurt.Remove(victim);
        }

        public void Retaliate()
        {
            lord.ReceiveMemo(RetaliateMemo);
        }

        private void BecomeHostile()
        {
            AbandonHouse();
            PilgrimStory.Current?.Notify_Attacked();
            PilgrimUtility.SetPlayerRelation(faction, FactionRelationKind.Hostile);
            Find.LetterStack.ReceiveLetter("AnimaPilgrims_RetaliateLabel".Translate(), "AnimaPilgrims_RetaliateText".Translate(),
                LetterDefOf.ThreatBig, new LookTargets(People), faction);
        }

        private static readonly AccessTools.FieldRef<Building_Door, bool> HoldOpen = AccessTools.FieldRefAccess<Building_Door, bool>("holdOpenInt");

        // 머팔로 같은 방목 동물은 스스로 문을 열지 못해, 사람을 따라 들어갔다가 갇히므로 떠날 때 열어 두고 다시 쓸 때 닫습니다.
        private void PropDoors(bool open)
        {
            foreach (Building_Door door in house.Cells.SelectMany(c => c.GetThingList(Map)).OfType<Building_Door>().Distinct().ToList())
            {
                // 큰 피해로 도망할 때는 집이 아직 순례자 것이므로, 열 때는 순례자 문도 엽니다.
                if ((door.Faction != faction && !(open && door.Faction == null)) || HoldOpen(door) == open)
                {
                    continue;
                }

                HoldOpen(door) = open;
                if (open)
                {
                    door.StartManualOpenBy(null);
                }
            }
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

            PropDoors(true);

            foreach (Thing wood in OwnWood().ToList())
            {
                wood.SetForbidden(false, false);
            }

            foreach (Thing thing in kept.Where(t => t != null && t.Spawned))
            {
                thing.SetForbidden(false, false);
            }

            kept.Clear();
        }

        // 도축한 가죽을 정착민이 가져가지 못하게 금지해 둡니다. 정착지의 가죽 더미와는 섞지 않습니다.
        public void DropLeather(Thing leather, IntVec3 cell)
        {
            GenPlace.TryPlaceThing(leather, cell, Map, ThingPlaceMode.Near, (t, n) => Keep(t),
                c => !c.GetThingList(Map).Any(t => t.def == leather.def && !kept.Contains(t)));
        }

        public void Keep(Thing thing)
        {
            if (lord.CurLordToil is LordToil_PilgrimCamp)
            {
                thing.SetForbidden(true, false);
                if (!kept.Contains(thing))
                {
                    kept.Add(thing);
                }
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
                RememberHouse();
                Graves.Update(phaseTick);
            }
        }

        // 다음 방문 때 같은 자리를 다시 쓰도록 집과 영혼나무 위치를 적어 둡니다.
        private void RememberHouse()
        {
            MapComponent_PilgrimHouse last = Map.GetComponent<MapComponent_PilgrimHouse>();
            if (last != null && TreeAlive)
            {
                last.house = house;
                last.tree = tree.Position;
            }
        }

        // 옛 집을 다시 쓸 때: 주인 없는 집 부분과 침낭을 순례자 것으로 바꿉니다.
        private void ClaimHouse()
        {
            PilgrimHouse.MarkExisting(Map, house, oldHouse, plan);
            foreach (Building part in house.Cells.SelectMany(c => c.GetThingList(Map)).OfType<Building>().Distinct().ToList())
            {
                if (part.Faction == null)
                {
                    part.SetFaction(faction);
                }
            }

            PropDoors(false);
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

        // ---- 결격 ----

        // 특성·과거·유전자로 못 하는 일은 맡기지 않습니다. 집 짓기와 치료는 할 수 있는 사람이 아무도 없을 때만 모두가 나섭니다.
        public bool CanDo(Pawn pawn, WorkTypeDef work)
        {
            if (!pawn.WorkTypeIsDisabled(work))
            {
                return true;
            }

            return (work == WorkTypeDefOf.Construction || work == WorkTypeDefOf.Doctor) && !People.Any(p => !p.Downed && !p.WorkTypeIsDisabled(work));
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
                if (pawn != except && pawn != FinaleLeader && !pawn.Downed && current != null && !fighting
                    && (near == null || pawn.Position.InHorDistOf(near.Value, 40f)))
                {
                    StopJob(pawn);
                }
            }
        }

        // 먹던 음식은 바닥에 버리지 않고 소지품에 다시 넣습니다.
        public static void StopJob(Pawn pawn)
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
            if (vanishing != null)
            {
                Vanish();
                return;
            }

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
                ceremony.Tick(tree, ritualist, finale ? finaleTicks / (float)JobDriver_PilgrimRitual.FinaleTicks : -1f, ritual.Ascent);
                if (finale && !finaleRaid && (finaleRaidTick < 0 ? finaleTicks >= FinaleRaidTicks : Now >= finaleRaidTick))
                {
                    finaleRaid = true;
                    PilgrimHunters.TryArrive(this, true);
                }
            }

            if (Now % 250 == 0)
            {
                RejoinRecovered();
                List<Pawn> praying = People.Where(p => p.jobs?.curDriver is JobDriver_PilgrimPray driver && driver.Praying
                    && p.CurJobDef != PilgrimDefOf.AnimaPilgrims_GravePray).ToList(); // 무덤 기도는 나무 기도로 세지 않습니다.
                if (praying.Count > 0)
                {
                    GrowGrass();
                    GiveWatchedThoughts(praying);
                    StoryTick(praying);
                }

                HuntTick();
                AskForFood();
            }

            if (Now % 2500 == 0)
            {
                FreeOldBeds();
                FillBeds();
                RememberHouse(); // 이 기능이 없던 저장파일에서 이미 와 있던 방문도 적습니다.
                TendCamp();
            }
        }

        // 식량을 구할 수 없는 환경(사냥감도 채집할 것도 없음)에서 식량이 거의 바닥나면, 정착지에 음식을 부탁하는 편지를 한 방문에 한 번만 보냅니다.
        private const float LowFood = 0.4f;   // 1인당 영양. 약 8시간치

        private void AskForFood()
        {
            Pawn speaker = People.FirstOrDefault(p => !p.Downed);
            if (askedFood || phase != PilgrimPhase.Worship || alarm || speaker == null)
            {
                return;
            }

            if (NutritionPerPerson(speaker, false) < LowFood && !JobGiver_PilgrimGather.AnyFoodAround(this))
            {
                askedFood = true;
                Find.LetterStack.ReceiveLetter("AnimaPilgrims_HungerLabel".Translate(), "AnimaPilgrims_HungerText".Translate(),
                    LetterDefOf.NegativeEvent, new TargetInfo(Center, Map), faction);
            }
        }

        private void UpdatePhase()
        {
            int inPhase = Now - phaseTick;
            Graves.Update(phaseTick);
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
                    CheckHouse();
                    // 마지막 의식은 영혼나무가 해적을 예고한 뒤, 적이 없는 밤에만 시작합니다. 밤을 기다리느라 하루까지 더 머뭅니다.
                    bool ready = RitualReady();
                    bool final = PilgrimStory.Current?.Final == true;
                    if ((final ? FinaleDue(ready) : ready) && PickRitualist())
                    {
                        StartRitual();
                    }
                    else if (omenTick < 0 && Now - arriveTick >= stayTicks + (ready && final ? GenDate.TicksPerDay : 0))
                    {
                        GiveUp();
                    }

                    break;
                case PilgrimPhase.Ritual:
                    // 마지막 의식은 싸우다 영혼잔디가 상해도 계속하지만, 장로를 대신할 사람은 없습니다.
                    if (inPhase > RitualTimeout || (finale ? !RitualistUsable(ritualist) : !RitualReady()))
                    {
                        GiveUp();
                    }
                    else if (!finale && !RitualistUsable(ritualist) && !PickRitualist())
                    {
                        SetPhase(PilgrimPhase.Worship, true); // 장로가 쓰러졌으면 머무는 기간 안에 회복하기를 기다립니다.
                    }

                    break;
                case PilgrimPhase.Pack:
                    if (Mourning)
                    {
                        break;
                    }

                    bool patients = Comrades().Any(p => p.Downed);
                    if (patients ? inPhase > PatientWaitTimeout : (PackingDone() && !Graves.BurialLeft) || inPhase > PackTimeout)
                    {
                        Messages.Message("AnimaPilgrims_Leaving".Translate(), new LookTargets(People), MessageTypeDefOf.NeutralEvent);
                        lord.ReceiveMemo(LeaveMemo);
                    }

                    break;
            }
        }

        // 해가 완전히 진 뒤부터 자정 무렵까지. 네 시간 걸리는 의식이 해 뜨기 전에 끝납니다.
        private bool IsNight
        {
            get
            {
                int hour = GenLocalDate.HourOfDay(Map);
                return hour >= 21 || hour < 1;
            }
        }

        // 마지막 의식을 시작할 때인지. 해적이 오기 3시간 전에 예고하고, 의식은 해적이 오기 30분 전에 시작합니다.
        private bool FinaleDue(bool ready)
        {
            if (PilgrimStory.Current?.Hunters() == null)
            {
                return ready && IsNight && !alarm; // 올 해적이 없으면 예고도 없습니다.
            }

            float hour = GenLocalDate.HourFloat(Map);
            if (omenTick >= 0 && (omenForced ? Now - omenTick > GenDate.TicksPerDay : !IsNight && hour < OmenFromHour))
            {
                omenTick = -1; // 그 밤에 의식을 시작하지 못했으면 다음 밤에 다시 예고합니다.
                omenForced = false;
            }

            if (omenTick < 0)
            {
                if (ready && !alarm && hour >= OmenFromHour && hour < OmenToHour && PickRitualist())
                {
                    SendOmen();
                }

                return false;
            }

            return (omenForced || (ready && IsNight)) && !alarm && Now >= omenTick + OmenRaidTicks - FinaleRaidTicks;
        }

        private void SendOmen()
        {
            omenTick = Now;
            Find.LetterStack.ReceiveLetter("AnimaPilgrims_FinaleOmenLabel".Translate(), "AnimaPilgrims_FinaleOmenText".Translate(ritualist.LabelShort),
                LetterDefOf.ThreatSmall, tree, faction);
        }

        private void StartRitual()
        {
            PilgrimStory story = PilgrimStory.Current;
            story?.LeadFinalRitual(ritualist);
            TellStory(ritualist); // 머무는 기간이 짧아 아직 못 들려줬을 때
            finale = story?.Final == true;
            finaleTicks = 0;
            finaleRaid = false;
            finaleRaidTick = omenTick < 0 ? -1 : Mathf.Max(omenTick + OmenRaidTicks, Now + FinaleRaidTicks);
            if (finale)
            {
                Find.LetterStack.ReceiveLetter("AnimaPilgrims_FinaleStartLabel".Translate(), "AnimaPilgrims_FinaleStartText".Translate(ritualist.LabelShort),
                    LetterDefOf.NeutralEvent, ritualist, faction);
            }
            else
            {
                Messages.Message("AnimaPilgrims_RitualStarted".Translate(), tree, MessageTypeDefOf.NeutralEvent);
            }

            SetPhase(PilgrimPhase.Ritual, true);
        }

        // 개발자 모드: 이야기 단계와 시각에 상관없이 마지막 의식을 바로 시작합니다.
        public bool StartFinaleNow()
        {
            if (!(lord.CurLordToil is LordToil_PilgrimCamp) || phase == PilgrimPhase.Ritual || !TreeAlive || PilgrimStory.Current == null
                || !PickRitualist())
            {
                return false;
            }

            PilgrimStory.Current.SkipToFinal();
            StartRitual();
            return true;
        }

        // 개발자 모드: 예고부터 시작합니다. 의식은 2시간 30분 뒤, 해적은 3시간 뒤입니다.
        public bool StartOmenNow()
        {
            if (!(lord.CurLordToil is LordToil_PilgrimCamp) || phase == PilgrimPhase.Ritual || !TreeAlive || PilgrimStory.Current?.Hunters() == null
                || !PickRitualist())
            {
                return false;
            }

            PilgrimStory.Current.SkipToFinal();
            finale = false;
            omenForced = true;
            SetPhase(PilgrimPhase.Worship, true);
            SendOmen();
            return true;
        }

        private void GiveUp()
        {
            Messages.Message((finale ? "AnimaPilgrims_FinaleFailed" : "AnimaPilgrims_LeaveNoRitual").Translate(), new LookTargets(People),
                finale ? MessageTypeDefOf.NegativeEvent : MessageTypeDefOf.NeutralEvent);
            finale = false;
            SetPhase(PilgrimPhase.Pack, true);
        }

        // ---- 이야기 ----

        // 도착 2~4일 뒤, 장로가 기도하고 있을 때 들려줍니다. 장로가 하루 넘게 기도하지 못하면 다른 사람이 대신합니다.
        private void StoryTick(List<Pawn> praying)
        {
            if (storyTold || alarm || phase != PilgrimPhase.Worship)
            {
                return;
            }

            if (storyTick < 0)
            {
                int latest = Mathf.Clamp(stayTicks - GenDate.TicksPerDay * 2, GenDate.TicksPerDay * 2, GenDate.TicksPerDay * 4);
                storyTick = Mathf.Max(Now, arriveTick + Rand.Range(GenDate.TicksPerDay * 2, latest + 1));
            }

            Pawn elder = PilgrimStory.Current?.Elder;
            if (Now >= storyTick && (praying.Contains(elder) || Now > storyTick + GenDate.TicksPerDay))
            {
                TellStory(praying.Contains(elder) ? elder : praying[0]);
            }
        }

        private void TellStory(Pawn speaker)
        {
            PilgrimStory story = PilgrimStory.Current;
            if (!storyTold && story != null)
            {
                if (story.Chapter == 3)
                {
                    // 세 명에 한 명꼴로 이번 방문이 끝날 때까지 기도하지 않습니다.
                    List<Pawn> others = People.Where(p => p != speaker && p != story.Elder && p != ritualist).InRandomOrder().ToList();
                    doubters = others.Take(Mathf.Max(1, others.Count / 3)).ToList();
                    foreach (Pawn pawn in doubters.Where(p => p.CurJobDef == PilgrimDefOf.AnimaPilgrims_Pray))
                    {
                        StopJob(pawn);
                    }
                }

                story.Tell(speaker);
            }

            storyTold = true;
        }

        public bool Doubts(Pawn pawn)
        {
            return doubters.Contains(pawn);
        }

        // 의식 작업이 끝난 다음 틱에 사라지게 합니다(자기 작업 도중에 없애지 않도록).
        public void VanishSoon(Pawn pawn)
        {
            vanishing = pawn;
        }

        private void Vanish()
        {
            Pawn pawn = vanishing;
            vanishing = null;
            ritualist = null;
            if (pawn.Spawned && !pawn.Dead)
            {
                ceremony.Vanish(pawn);
                pawn.Destroy(DestroyMode.Vanish);
            }
        }

        // ---- 쫓기는 순례자 ----

        // 방문마다 한 번 50%로 정합니다. 걸리면 도착 5~7일차 중 기도하는 때에 나타납니다. 짧게 머물면 의식(떠나기 하루 전) 전에 오도록 앞당깁니다.
        // 다른 적과 싸우는 중이면 끝날 때까지 미루고, 기한이 지나면 오지 않습니다.
        private void HuntTick()
        {
            if (PilgrimStory.Current?.Final == true)
            {
                return; // 마지막 방문에는 의식 중에 옵니다(CampTick).
            }

            int end = arriveTick + Mathf.Clamp(stayTicks - GenDate.TicksPerDay, GenDate.TicksPerDay * 2, GenDate.TicksPerDay * 7);
            int start = Mathf.Min(arriveTick + GenDate.TicksPerDay * 4, end - GenDate.TicksPerDay);
            if (!huntRolled)
            {
                huntRolled = true;
                if (Now < end && Rand.Chance(0.5f))
                {
                    huntTick = Rand.Range(Mathf.Max(Now, start), end);
                }
            }

            if (huntTick < 0 || Now < huntTick || (Now < end && (alarm || phase != PilgrimPhase.Worship)))
            {
                return;
            }

            huntTick = -1;
            if (phase == PilgrimPhase.Worship && !alarm)
            {
                PilgrimHunters.TryArrive(this);
            }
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

        // 의식은 장로만 치러, 초능력 단계가 방문마다 장로에게 쌓입니다.
        private Pawn BestRitualist()
        {
            Pawn elder = PilgrimStory.Current?.Elder;
            return RitualistUsable(elder) && People.Contains(elder) ? elder : null;
        }

        // 장로가 죽거나 무리를 떠났으면 의식 전에 다른 사람이 장로를 이어받습니다. 쓰러졌을 뿐이면 회복을 기다립니다.
        private bool PickRitualist()
        {
            PilgrimStory story = PilgrimStory.Current;
            Pawn elder = story?.Elder;
            if (story != null && (elder == null || elder.Dead || elder.Faction != faction || elder.HostFaction != null || elder.MapHeld != Map))
            {
                List<Pawn> heirs = People.Where(RitualistUsable).ToList();
                story.Succeed(heirs.Any(p => !Doubts(p)) ? heirs.Where(p => !Doubts(p)).ToList() : heirs);
            }

            ritualist = BestRitualist();
            return ritualist != null;
        }

        // 도착한 뒤 장로의 첫 기도 전에 한 번, 나무 곁에 빛의 바늘구멍을 띄웁니다.
        public bool NeedsLight(Pawn pawn)
        {
            return !lit && TreeAlive && pawn == PilgrimStory.Current?.Elder && pawn.GetPsylinkLevel() > 0;
        }

        public void CastLight(Pawn pawn, IntVec3 cell)
        {
            lit = true;
            PilgrimGear.GivePinhole(pawn)?.Activate(cell, cell);
        }

        // 의식에 오는 순례자가 모두 자리에 섰거나, 기다릴 만큼 기다렸으면 시작합니다.
        public bool CrowdReady => Now - phaseTick > CrowdWaitTicks || People.Where(p => p != ritualist && p.CurJobDef == PilgrimDefOf.AnimaPilgrims_Attend)
            .All(p => p.jobs.curDriver is JobDriver_PilgrimPray driver && driver.Praying);

        public void CompleteRitual(Pawn pawn)
        {
            CompPsylinkable link = tree.TryGetComp<CompPsylinkable>();
            if (phase != PilgrimPhase.Ritual || link == null || !(finale ? TreeAlive : RitualReady()))
            {
                return;
            }

            // 게임의 의식 마무리: 영혼잔디를 쓰고 초능력을 1단계 올립니다.
            // 마지막 의식에서 영혼잔디가 모자라면 건너뜁니다(장로는 곧 사라짐).
            if (RitualReady())
            {
                if (pawn.GetPsylinkLevel() == 0)
                {
                    PilgrimGear.GivePinhole(pawn); // 1단계 초능력이 이미 있으면 게임이 무작위로 주지 않습니다.
                }

                link.FinishLinkingRitual(pawn, 0);
            }

            PilgrimCeremony.Finish(tree);
            Thing gift = PilgrimStory.MakeBaseGift();
            List<Thing> gifts = new List<Thing> { gift };
            string storyText = PilgrimStory.Current?.CompleteChapter(this, pawn, gifts) ?? "";
            foreach (Thing thing in gifts)
            {
                GenPlace.TryPlaceThing(thing, pawn.Position, Map, ThingPlaceMode.Near);
            }

            if (finale)
            {
                GiveWitnessThoughts(pawn.Position);
                Find.LetterStack.ReceiveLetter("AnimaPilgrims_FinaleDoneLabel".Translate(),
                    "AnimaPilgrims_FinaleDoneText".Translate(pawn.LabelShort) + storyText + "\n\n" + "AnimaPilgrims_FinaleGift".Translate(),
                    LetterDefOf.PositiveEvent, gifts, faction);
                SetPhase(PilgrimPhase.Pack, false); // 모인 사람들은 그 자리에 남습니다.
                phaseTick = Now + MournTicks;
                return;
            }

            Find.LetterStack.ReceiveLetter("AnimaPilgrims_RitualDoneLabel".Translate(), "AnimaPilgrims_RitualDoneText".Translate(pawn.LabelShort) + storyText,
                LetterDefOf.PositiveEvent, gifts, faction);
            SetPhase(PilgrimPhase.Pack, true, pawn); // 의식을 마친 본인의 작업은 스스로 끝납니다.
        }

        // 장로가 사라지는 것을 본 정착민: 깨어 있고, 가까이에서 지붕 없는 곳에 있던 사람.
        private void GiveWitnessThoughts(IntVec3 at)
        {
            foreach (Pawn colonist in Map.mapPawns.FreeColonistsSpawned)
            {
                if (colonist.Awake() && !colonist.Downed && colonist.needs?.mood != null && colonist.Position.InHorDistOf(at, WitnessRadius)
                    && !colonist.Position.Roofed(Map))
                {
                    colonist.needs.mood.thoughts.memories.TryGainMemory(PilgrimDefOf.AnimaPilgrims_WitnessedAscension);
                }
            }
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
            return StackOf(pawn, OwnWood(), count);
        }

        private static Thing StackOf(Pawn pawn, IEnumerable<Thing> materials, int count)
        {
            List<Thing> stacks = materials.Where(t => pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some)).ToList();
            Thing enough = stacks.Where(t => t.stackCount >= count).OrderBy(t => t.Position.DistanceToSquared(pawn.Position)).FirstOrDefault();
            if (enough != null || stacks.Count == 0 || stacks.Sum(t => t.stackCount) < count)
            {
                return enough;
            }

            // 자투리를 한 더미로 모읍니다.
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
                if (!house.Contains(item.cell))
                {
                    // 새 집 밖이 된 옛 부분: 받쳐 줄 벽이 없어지므로 지붕도 함께 걷습니다.
                    foreach (IntVec3 c in oldHouse.Cells.Where(c => !house.Contains(c) && c.Roofed(Map)))
                    {
                        Map.roofGrid.SetRoof(c, null);
                    }
                }

                item.cell.GetThingList(Map).FirstOrDefault(t => t.def == item.def && t.Position == item.cell && t.Faction != Faction.OfPlayer)?.Destroy();
                item.done = true;
                return;
            }

            ClearPlants(item.def, item.cell);
            Thing thing = ThingMaker.MakeThing(item.def, item.stuff);
            thing.SetFactionDirect(faction);
            GenSpawn.Spawn(thing, item.cell, Map, WipeMode.VanishOrMoveAside);
            item.done = true;
            if (phase == PilgrimPhase.Worship && plan.All(p => p.done || p.remove))
            {
                RoofHouse(); // 벽이 부서지며 무너진 지붕
            }
        }

        // ---- 집 수리와 재건설 (기도하며 지내는 동안) ----

        private static List<ThingDef> leathers;

        private static List<ThingDef> Leathers => leathers ?? (leathers = DefDatabase<ThingDef>.AllDefs.Where(d => d.IsLeather).ToList());

        // 부서진 부분을 다시 지을 것으로 표시합니다.
        private void CheckHouse()
        {
            foreach (PlanItem item in plan.Where(p => !p.remove))
            {
                item.done = item.cell.GetThingList(Map).Any(t => t.def == item.def && t.Position == item.cell);
            }
        }

        // 그 자리에 다른 건물이나 건설 예정인 것이 없는지. 플레이어가 지은 것을 밀어내지 않습니다.
        public bool SpotFree(ThingDef def, IntVec3 cell)
        {
            return GenAdj.OccupiedRect(cell, Rot4.North, def.size).Cells.All(c => !c.GetThingList(Map).Any(t => t is Building || t is Blueprint));
        }

        public List<Thing> DamagedParts(Pawn pawn)
        {
            return house.Cells.SelectMany(c => c.GetThingList(Map)).OfType<Building>().Distinct()
                .Where(b => b.HitPoints < b.MaxHitPoints && RepairUtility.PawnCanRepairEver(pawn, b)).Cast<Thing>().ToList();
        }

        // 침낭이 없어진 자리. 살아 있는 순례자 수만큼만 다시 만듭니다.
        public List<IntVec3> MissingBeds()
        {
            List<IntVec3> empty = beds.Where(c => BedAt(c) == null).ToList();
            int needed = Comrades().Count(p => p.RaceProps.Humanlike) - (beds.Count - empty.Count);
            return empty.Where(c => SpotFree(ThingDefOf.Bedroll, c)).Take(Mathf.Max(0, needed)).ToList();
        }

        // 집 둘레 12칸의 재료. 생활 구역과 저장·재배 구역 안의 것은 건드리지 않습니다(FoodOnGround와 같은 기준).
        private IEnumerable<Thing> NearHouse(ThingDef def)
        {
            CellRect area = house.ExpandedBy(12);
            return Map.listerThings.ThingsOfDef(def).Where(t => t.Spawned && area.Contains(t.Position)
                && !Map.areaManager.Home[t.Position] && Map.zoneManager.ZoneAt(t.Position) == null);
        }

        private IEnumerable<Thing> RepairWood()
        {
            return OwnWood().Union(NearHouse(ThingDefOf.WoodLog));
        }

        // 나무와 가죽이 둘 다 집 근처에 있어야 수리와 재건설을 합니다.
        public bool HasRepairMaterials(Pawn pawn)
        {
            return RepairWood().Any(t => pawn.CanReach(t, PathEndMode.ClosestTouch, Danger.Some))
                && Leathers.SelectMany(NearHouse).Any(t => pawn.CanReach(t, PathEndMode.ClosestTouch, Danger.Some));
        }

        public Thing RepairWoodFor(Pawn pawn, int count)
        {
            return StackOf(pawn, RepairWood(), count);
        }

        public Thing LeatherFor(Pawn pawn, int count)
        {
            return Leathers.Select(d => StackOf(pawn, NearHouse(d), count)).FirstOrDefault(t => t != null);
        }

        // 집 안의 오물과 바닥에 자란 풀.
        public List<Thing> Dirt()
        {
            CellRect inside = house.ContractedBy(1);
            return house.Cells.SelectMany(c => c.GetThingList(Map)).Where(t => t is Filth || (t is Plant && inside.Contains(t.Position))).ToList();
        }

        public void MakeBed(IntVec3 cell, ThingDef leather)
        {
            ClearPlants(ThingDefOf.Bedroll, cell);
            Thing bed = ThingMaker.MakeThing(ThingDefOf.Bedroll, leather);
            bed.SetFactionDirect(faction);
            GenSpawn.Spawn(bed, cell, Map, Rot4.North, WipeMode.VanishOrMoveAside);
            if (!bedsPlaced.Contains(cell))
            {
                bedsPlaced.Add(cell);
            }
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

        public bool AnyBedLeftToPlace()
        {
            return PackedBedSource() != null || People.Any(p => PackedBedIn(p) != null);
        }

        public void PlaceBed(Pawn pawn, IntVec3 cell)
        {
            MinifiedThing packed = PackedBedIn(pawn);
            if (packed == null || !NeedsBed(cell))
            {
                return;
            }

            Thing bed = packed.InnerThing;
            packed.InnerThing = null;
            packed.Destroy();
            ClearPlants(bed.def, cell);
            bed.SetFactionDirect(faction);
            GenSpawn.Spawn(bed, cell, Map, Rot4.North, WipeMode.VanishOrMoveAside);
            if (!bedsPlaced.Contains(cell))
            {
                bedsPlaced.Add(cell);
            }
        }

        // 자리를 잡고 처음 한 번, 짐에 남은 것까지 세어도 침낭이 모자라면 짐에서 채웁니다. 이후에 부서진 것은 가죽으로 만듭니다.
        private void FillBeds()
        {
            if (bedsFilled || phase != PilgrimPhase.Worship)
            {
                return;
            }

            bedsFilled = true;
            Pawn holder = Carriers.FirstOrDefault() ?? People.FirstOrDefault(p => !p.Downed);
            int packed = lord.ownedPawns.Sum(p => p.inventory.innerContainer.OfType<MinifiedThing>().Count(m => m.InnerThing?.def == ThingDefOf.Bedroll));
            for (int i = MissingBeds().Count - packed; i > 0 && holder != null; i--)
            {
                holder.inventory.innerContainer.TryAdd(PilgrimUtility.MakePackedBed(), false);
            }
        }

        // 침낭이 아직 없거나 없어진 자리.
        public bool NeedsBed(IntVec3 cell)
        {
            return BedAt(cell) == null && SpotFree(ThingDefOf.Bedroll, cell);
        }

        // 침낭이 모자랄 때 잘 집 안 바닥. 침낭을 펼 자리는 되도록 비워 둡니다. 집을 짓는 중이거나 자리가 없으면 Invalid.
        public IntVec3 FloorSpot(Pawn pawn)
        {
            if (phase < PilgrimPhase.Furnish)
            {
                return IntVec3.Invalid;
            }

            return house.ContractedBy(1).Cells.Where(c => c.Standable(Map) && !c.GetThingList(Map).Any(t => t is Building))
                .OrderBy(c => beds.Contains(c)).ThenBy(c => c.DistanceToSquared(pawn.Position))
                .Where(c => pawn.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Some)).DefaultIfEmpty(IntVec3.Invalid).First();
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
            PlanItem item = plan.FirstOrDefault(p => p.done && !p.remove && p.def == ThingDefOf.Campfire); // 치운 옛 모닥불은 제외
            return item?.cell.GetFirstThing(Map, ThingDefOf.Campfire);
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref faction, "faction");
            Scribe_References.Look(ref tree, "tree");
            Scribe_Values.Look(ref house, "house");
            Scribe_Values.Look(ref oldHouse, "oldHouse", house);
            Scribe_Collections.Look(ref plan, "plan", LookMode.Deep);
            Scribe_Collections.Look(ref beds, "beds", LookMode.Value);
            Scribe_Collections.Look(ref bedsPlaced, "bedsPlaced", LookMode.Value);
            Scribe_References.Look(ref ritualist, "ritualist");
            Scribe_Values.Look(ref stayTicks, "stayTicks");
            Scribe_Values.Look(ref arriveTick, "arriveTick", -1);
            Scribe_Values.Look(ref phaseTick, "phaseTick");
            Scribe_Values.Look(ref bedsFilled, "bedsFilled");
            Scribe_Values.Look(ref grassAdded, "grassAdded");
            Scribe_Values.Look(ref phase, "phase");
            Scribe_Values.Look(ref storyTick, "storyTick", -1);
            Scribe_Values.Look(ref storyTold, "storyTold");
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                doubters.RemoveAll(p => p == null || p.Dead || p.Destroyed);
                blastHurt.RemoveAll(p => p == null || p.Dead || p.Destroyed);
                kept.RemoveAll(t => t == null || !t.Spawned);
            }

            Scribe_Collections.Look(ref kept, "kept", LookMode.Reference);

            Scribe_Collections.Look(ref doubters, "doubters", LookMode.Reference);
            Scribe_References.Look(ref vanishing, "vanishing");
            Scribe_Values.Look(ref huntRolled, "huntRolled");
            Scribe_Values.Look(ref huntTick, "huntTick", -1);
            Scribe_Values.Look(ref finale, "finale");
            Scribe_Values.Look(ref finaleTicks, "finaleTicks");
            Scribe_Values.Look(ref finaleRaid, "finaleRaid");
            Scribe_Values.Look(ref finaleRaidTick, "finaleRaidTick", -1);
            Scribe_Values.Look(ref omenTick, "omenTick", -1);
            Scribe_Values.Look(ref omenForced, "omenForced");
            Scribe_Values.Look(ref blastDeaths, "blastDeaths");
            Scribe_Values.Look(ref lit, "lit");
            Scribe_Values.Look(ref askedFood, "askedFood");
            Scribe_Deep.Look(ref graves, "graves");
            Scribe_Collections.Look(ref blastHurt, "blastHurt", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                doubters = doubters ?? new List<Pawn>();
                blastHurt = blastHurt ?? new List<Pawn>();
                kept = kept ?? new List<Thing>();
                graves = graves ?? new PilgrimGraves();
            }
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

    // 사람은 정착지를 공격하고, 짐 동물과 전투를 못 하는 사람은 맵 밖으로 떠납니다.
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
                if (pawn.RaceProps.Animal || pawn.WorkTagIsDisabled(WorkTags.Violent))
                {
                    pawn.mindState.duty = new PawnDuty(DutyDefOf.ExitMapBest) { locomotion = LocomotionUrgency.Jog };
                }
            }
        }
    }

    // 플레이어가 순례자 쪽(순례자·머팔로·집)을 직접 겨눈 공격만 셉니다. 다른 적을 겨눈 총알이나 폭발에 잘못 맞은 것은 넘어갑니다.
    public class Trigger_PilgrimTargeted : Trigger_PawnHarmed
    {
        public Trigger_PilgrimTargeted() : base(1f, true, Faction.OfPlayer)
        {
        }

        public override bool ActivateOn(Lord lord, TriggerSignal signal)
        {
            return base.ActivateOn(lord, signal) && signal.dinfo.IntendedTarget?.Faction == lord.faction;
        }
    }

    // 정착민의 폭발물에 다친 순례자를 기억합니다.
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.PostApplyDamage))]
    public static class Patch_Pawn_PostApplyDamage
    {
        public static void Postfix(Pawn __instance, DamageInfo dinfo)
        {
            if (!__instance.Dead)
            {
                LordJob_AnimaPilgrims.VisitOf(__instance)?.Notify_BlastCheck(__instance, dinfo);
            }
        }
    }

    // 폭발로 바로 죽거나 그 상처의 출혈로 죽은 순례자를 셉니다. 죽은 뒤에는 맵을 알 수 없어 방문을 먼저 찾아 둡니다.
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Patch_Pawn_Kill
    {
        public static void Prefix(Pawn __instance, out LordJob_AnimaPilgrims __state)
        {
            __state = __instance.Dead ? null : LordJob_AnimaPilgrims.VisitOf(__instance);
        }

        public static void Postfix(Pawn __instance, DamageInfo? dinfo, Hediff exactCulprit, LordJob_AnimaPilgrims __state)
        {
            if (__state != null && __instance.Dead)
            {
                __state.Notify_PilgrimDied(__instance, dinfo, exactCulprit);
            }
        }
    }

    // 맵을 떠나는 순례자(출발·후퇴·도망)는 쓰러진 동료가 있으면 업고 나갑니다. 머무는 중에 혼자 나가던 사람은 제외합니다.
    [HarmonyPatch(typeof(JobGiver_ExitMap), "TryGiveJob")]
    public static class Patch_JobGiver_ExitMap
    {
        public static void Postfix(Pawn pawn, ref Job __result)
        {
            if (__result == null || !__result.exitMapOnArrival || !pawn.RaceProps.Humanlike || pawn.Faction?.def != PilgrimDefOf.AnimaPilgrims_Faction
                || LordJob_AnimaPilgrims.VisitOf(pawn)?.Retreating == false)
            {
                return;
            }

            Pawn fallen = LordJob_AnimaPilgrims.FallenFor(pawn);
            if (fallen != null)
            {
                Job carry = JobMaker.MakeJob(JobDefOf.Kidnap, fallen, __result.targetA.Cell); // 같은 편이면 게임이 구조로 다룹니다.
                carry.count = 1;
                carry.locomotionUrgency = LocomotionUrgency.Jog;
                __result = carry;
            }
        }
    }

    // 방목 동물은 문을 열지 못하지만, 집 안에 들어간 순례자의 짐 동물은 나올 수 있게 합니다. 밖에서 들어가지는 못합니다.
    [HarmonyPatch(typeof(Building_Door), nameof(Building_Door.PawnCanOpen))]
    public static class Patch_Building_Door_PawnCanOpen
    {
        public static void Postfix(Building_Door __instance, Pawn p, ref bool __result)
        {
            if (!__result && p != null && p.RaceProps.Animal && p.Faction?.def == PilgrimDefOf.AnimaPilgrims_Faction
                && (__instance.Faction == null || __instance.Faction == p.Faction))
            {
                CellRect? house = PilgrimUtility.JobOf(p)?.house;
                __result = house != null && house.Value.Contains(p.Position) && house.Value.Contains(__instance.Position);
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
