using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace NomadVillage
{
    public enum NomadPhase : byte
    {
        Arrive,  // 마을 터로 가기
        Unload,  // 나무 내리기
        Build,   // 건물 짓기
        Furnish, // 침낭 펴기
        Live,    // 생활
        Pack     // 짐 싸기
    }

    // 머무름(NomadPhase 순서) → 떠남. 습격이 오면 급히 짐을 싸서 나가고 GameComponent_NomadVillage가 나중에 돌아오게 합니다.
    // 어느 때든 플레이어에게 공격받으면 정착지를 공격합니다.
    public class LordJob_NomadVillage : LordJob
    {
        private const string LeaveMemo = "NomadVillage_Leave";
        private const string GiveUpMemo = "NomadVillage_GiveUp";
        private const int ArriveTimeout = GenDate.TicksPerDay / 2;
        private const int UnloadTimeout = GenDate.TicksPerDay / 4;
        private const int BuildTimeout = GenDate.TicksPerDay * 3;
        private const int FurnishTimeout = GenDate.TicksPerDay / 2;
        private const int PackTimeout = GenDate.TicksPerDay / 2;
        private const int RushTimeout = GenDate.TicksPerHour;            // 습격이 왔을 때 짐을 챙기는 최대 시간
        private const float RushDistance = 45f;                          // 적이 이 안에 들어오면 싸던 짐을 두고 떠납니다.
        private const int HurryTimeout = GenDate.TicksPerHour * 2;       // 창고가 털렸거나 독이 퍼졌을 때 짐을 챙기는 최대 시간
        private const int PatientWaitTimeout = GenDate.TicksPerDay * 2;  // 쓰러진 동료를 기다려 주는 시간
        private const int BeastMemoryTicks = 2500;
        private const int AssaultGiveUpTicks = 30000;
        private const int ExitRetryTicks = 600;
        private const int HerdLimit = 14;  // 이만큼 늘면 도축을 시작합니다.
        private const int HerdKept = 10;   // 이만큼 남을 때까지
        private const float HungryNutrition = 0.8f;  // 1인당 영양이 이보다 적은데 구할 먹을거리도 없으면 떠납니다. 반나절치
        private const int HayWanted = 150;
        private const int FewStoreSpots = 6;
        private const float TreeRadius = 40f; // 목재가 모자랄 때 나무를 베러 가는 거리
        private const float ColdOutside = 8f; // 이보다 추우면 집 안에도 모닥불을 피웁니다.

        private Faction faction;
        private int leaveTick;
        private int startPeople;
        private int phaseTick = -1;
        private NomadPhase phase;
        private bool bedsFilled;
        private bool rushed;      // 습격 때문에 급히 짐을 싸거나 나가는 중
        private bool robbed;      // 플레이어가 창고를 부수거나 털어서 떠나는 중
        private bool poisoned;    // 맵에 독이 퍼져서 떠나는 중
        private bool storeBroken; // 방금 창고가 부서짐. 다음 CampTick에서 처리합니다.
        private bool sheltering;  // 전투가 끝나면 돌아올 것
        private IntVec3 exit = IntVec3.Invalid;
        private bool culling;      // 가축이 많아 도축하는 중
        private int nextTameTick;
        private int nextSmallTameTick;
        private int smallTries;    // 이번에 작은 동물을 길들이러 다녀온 횟수
        private List<Pawn> catches = new List<Pawn>(); // 도축하려고 길들인 작은 동물
        public int nextGatherSearchTick;
        public int nextHerbSearchTick;
        private IntVec3 pasture = IntVec3.Invalid; // 오늘 가축을 데려갈 풀밭
        private int pastureTick;

        // 경계 상태. 저장하지 않고 불러온 뒤 다시 판단합니다.
        private bool alarm;
        private bool burning;
        private bool cold;
        private Pawn beast;
        private int beastTick;
        private Pawn front;
        private int nextExitSearchTick;
        private int nextPastureSearchTick;
        private int herdingTick = -99999; // 마지막으로 목동이 나선 때
        private Village village;

        public Village Village => village ?? (village = Map.GetComponent<MapComponent_NomadVillage>().village);
        public NomadPhase Phase => phase;
        public bool Rushed => rushed;
        public bool Hurrying => robbed || poisoned;
        public bool Alarm => alarm;
        public bool Burning => burning;
        public bool Camping => lord.CurLordToil is LordToil_NomadCamp;
        public IntVec3 ExitCell => exit;
        public Pawn Front => front != null && front.Spawned && !front.Downed ? front : null;
        // 죽거나 쓰러진 동물은 바로 제외합니다. 아니면 같은 틱에 공격 작업을 끝없이 다시 고릅니다.
        public Pawn Beast => beast != null && beast.Spawned && !beast.Dead && !beast.Downed ? beast : null;
        public IntVec3 Center => Village.Plaza.rect.CenterCell;
        // 짐과 나무를 내리고 모이는 곳.
        public IntVec3 Yard => VillageLayout.YardOf(Village.Plaza);
        public IEnumerable<Pawn> People => lord.ownedPawns.Where(p => p.RaceProps.Humanlike && p.Spawned);
        public IEnumerable<Pawn> Animals => lord.ownedPawns.Where(p => p.RaceProps.Animal && p.Spawned && !p.Dead);
        private static int Now => Find.TickManager.TicksGame;

        // 밤에는 가축을 울타리 안에 둡니다.
        public bool PenTime
        {
            get
            {
                int hour = GenLocalDate.HourOfDay(Map);
                return phase == NomadPhase.Live && (hour >= 20 || hour < 6) && Village.Pen.Door.GetFirstThing(Map, NomadDefOf.FenceGate) != null;
            }
        }

        public override bool AllowStartNewGatherings => false;
        public override bool AddFleeToil => false; // 큰 피해를 입었을 때의 도망은 CheckLosses가 정합니다.

        public LordJob_NomadVillage()
        {
        }

        public LordJob_NomadVillage(Faction faction, int stayTicks, int people)
        {
            this.faction = faction;
            leaveTick = Now + stayTicks;
            startPeople = people;
            phaseTick = Now;
        }

        // 저장파일이 순서로 단계와 전환을 찾으므로 새 것은 맨 뒤에 붙입니다.
        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_NomadCamp camp = new LordToil_NomadCamp();
            LordToil_NomadExit leave = new LordToil_NomadExit();
            LordToil_NomadAssault assault = new LordToil_NomadAssault();
            graph.StartingToil = camp;
            graph.AddToil(leave);
            graph.AddToil(assault);

            Transition retaliate = new Transition(camp, assault);
            retaliate.AddSource(leave);
            retaliate.AddTrigger(new Trigger_NomadTargeted());
            retaliate.AddTrigger(new Trigger_NomadArrested());
            retaliate.AddPreAction(new TransitionAction_Custom(BecomeHostile));
            retaliate.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(retaliate, true);

            Transition goAway = new Transition(camp, leave);
            goAway.AddTrigger(new Trigger_Memo(LeaveMemo));
            goAway.AddPreAction(new TransitionAction_Custom(Depart));
            goAway.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(goAway);

            Transition stopFighting = new Transition(assault, leave);
            stopFighting.AddTrigger(new Trigger_TicksPassed(AssaultGiveUpTicks));
            stopFighting.AddTrigger(new Trigger_Memo(GiveUpMemo));
            stopFighting.AddPreAction(new TransitionAction_Custom(Depart));
            stopFighting.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(stopFighting);
            return graph;
        }

        public override void LordJobTick()
        {
            base.LordJobTick();
            if (Now % 60 == 0)
            {
                UpdateTrader();
                CheckLosses();
            }
        }

        // 절반 넘게 쓰러지거나 죽으면 마을을 버리고 떠납니다.
        private void CheckLosses()
        {
            if (lord.CurLordToil is LordToil_NomadExit || People.Count(p => !p.Downed) * 2 >= startPeople)
            {
                return;
            }

            // 적이 없으면(병 등) 쓰러진 동료를 돌보며 그대로 지냅니다.
            if (lord.CurLordToil is LordToil_NomadAssault)
            {
                lord.ReceiveMemo(GiveUpMemo);
            }
            else if (alarm)
            {
                rushed = true;
                CancelShelter();
                lord.ReceiveMemo(LeaveMemo);
            }
        }

        private void CancelShelter()
        {
            if (sheltering)
            {
                sheltering = false;
                GameComponent_NomadVillage.Instance.CancelShelter();
            }
        }

        private void BecomeHostile()
        {
            CancelShelter();
            rushed = true;
            GameComponent_NomadVillage.Instance.Offend();
            Village.Abandon(Map, faction);
            NomadUtility.SetPlayerRelation(faction, FactionRelationKind.Hostile);
            Find.LetterStack.ReceiveLetter("NomadVillage_RetaliateLabel".Translate(), "NomadVillage_RetaliateText".Translate(),
                LetterDefOf.ThreatBig, new LookTargets(People), faction);
        }

        // 맵 밖으로 떠나기 시작할 때.
        private void Depart()
        {
            if (!sheltering)
            {
                Village.Abandon(Map, faction);
            }

            if (!exit.IsValid)
            {
                FindExit(NomadThreat.Find(Map, faction));
            }
        }

        // 가축도 갈 수 있는 길을 먼저 찾고, 없으면 사람만이라도 나갈 길을 찾습니다.
        private bool FindExit(List<Pawn> threats)
        {
            Pawn person = People.FirstOrDefault(p => !p.Downed);
            Pawn animal = Animals.FirstOrDefault(p => !p.Downed);
            IntVec3 from = Yard.Standable(Map) || person == null ? Yard : person.Position;
            return (animal != null && NomadThreat.TryFindExit(Map, from, threats, animal, out exit))
                || (person != null && NomadThreat.TryFindExit(Map, from, threats, person, out exit));
        }

        // 모두 떠나거나 쓰러져 무리가 끝날 때. 피신한 것이면 마을을 그대로 두고 돌아올 때를 기다립니다.
        public override void Cleanup()
        {
            base.Cleanup();
            StopTrading();
            if (faction == null)
            {
                return;
            }

            if (!sheltering)
            {
                if (Map != null && Find.Maps.Contains(Map))
                {
                    Village.Abandon(Map, faction);
                }

                GameComponent_NomadVillage.Instance?.ScheduleNext();
            }

            NomadUtility.SetPlayerRelation(faction, FactionRelationKind.Neutral);
        }

        // ---- 머무르는 동안 ----

        public void CampTick()
        {
            if (Now % 15 == 0)
            {
                UpdateRobbery();
            }

            if (Now % 60 == 0)
            {
                cold = Map.mapTemperature.OutdoorTemp < ColdOutside;
                UpdateAlarm();
                UpdateFire();
                UpdateThreat();
                UpdatePoison();
                UpdateFood();
                UpdatePhase();
            }

            // 단계가 바뀌며 무리가 떠났으면 여기서 멈춥니다.
            if (!Camping)
            {
                return;
            }

            if (Now % 250 == 0)
            {
                foreach (Pawn pawn in People.ToList())
                {
                    Hediff_HerdBond.Ensure(pawn, NomadDefOf.NomadVillage_HerdBond);
                }

                foreach (Pawn animal in Animals.Where(a => !IsCatch(a)).ToList())
                {
                    Hediff_HerdBond.Ensure(animal, NomadDefOf.NomadVillage_WellTended);
                }

                RejoinRecovered();
            }

            if (Now % 2500 == 0)
            {
                FreeOldBeds();
                FillBeds();
                ExpandStore();
                TendCamp();
            }
        }

        private void SetPhase(NomadPhase next, bool interrupt)
        {
            phase = next;
            phaseTick = Now;
            if (!interrupt)
            {
                return;
            }

            foreach (Pawn pawn in People.ToList())
            {
                if (!pawn.Downed && pawn.jobs?.curJob != null)
                {
                    StopJob(pawn);
                }
            }
        }

        private void UpdatePhase()
        {
            int inPhase = Now - phaseTick;
            if (phase >= NomadPhase.Build)
            {
                Village.Check(Map);
                Village.RoofFinished(Map);
            }

            switch (phase)
            {
                case NomadPhase.Arrive:
                    if (People.All(p => p.Downed || p.Position.InHorDistOf(Yard, 15f)) || inPhase > ArriveTimeout)
                    {
                        SetPhase(NomadPhase.Unload, true);
                    }

                    break;
                case NomadPhase.Unload:
                    if (!Animals.Any(HasWood) || inPhase > UnloadTimeout)
                    {
                        SetPhase(NomadPhase.Build, false);
                    }

                    break;
                case NomadPhase.Build:
                    if (!AnythingToBuild() || inPhase > BuildTimeout)
                    {
                        SetPhase(NomadPhase.Furnish, false);
                    }

                    break;
                case NomadPhase.Furnish:
                    if (!AnyBedLeftToPlace() || MissingBeds().Count == 0 || inPhase > FurnishTimeout)
                    {
                        SetPhase(NomadPhase.Live, false);
                    }

                    break;
                case NomadPhase.Live:
                    if (Now >= leaveTick && !alarm)
                    {
                        StartPacking("NomadVillage_Packing");
                    }

                    break;
                case NomadPhase.Pack:
                    if (rushed)
                    {
                        RushTick(inPhase);
                        break;
                    }

                    // 창고가 털렸거나 독이 퍼졌으면 쓰러진 동료를 기다리지 않고 업고 갑니다.
                    bool patients = !Hurrying && Comrades().Any(p => p.Downed);
                    if (Hurrying && inPhase > HurryTimeout || (patients ? inPhase > PatientWaitTimeout : PackingDone() || inPhase > PackTimeout))
                    {
                        Messages.Message("NomadVillage_Leaving".Translate(), new LookTargets(People), MessageTypeDefOf.NeutralEvent);
                        lord.ReceiveMemo(LeaveMemo);
                    }

                    break;
            }
        }

        private void StartPacking(string message, MessageTypeDef type = null)
        {
            Messages.Message(message.Translate(), new LookTargets(People), type ?? MessageTypeDefOf.NeutralEvent);
            SetPhase(NomadPhase.Pack, true);
        }

        // 개발자 모드: 머무는 기간을 바로 끝냅니다.
        public bool LeaveNow()
        {
            if (!Camping || phase == NomadPhase.Pack)
            {
                return false;
            }

            StartPacking("NomadVillage_Packing");
            return true;
        }

        // ---- 창고가 털렸을 때 ----

        // 플레이어가 창고를 부수거나 창고 물건을 집으려 하면 서둘러 짐을 싸서 떠납니다. 떠나려던 참이면 더 서두릅니다.
        private void UpdateRobbery()
        {
            if (Hurrying || rushed || !(storeBroken || Map.mapPawns.AllPawnsSpawned.Any(Stealing)))
            {
                storeBroken = false;
                return;
            }

            storeBroken = false;
            robbed = true;
            GameComponent_NomadVillage.Instance.Offend();
            StartPacking("NomadVillage_Robbed", MessageTypeDefOf.NegativeEvent);
        }

        // 창고 안이나 바로 옆에서 유목민의 창고 물건을 집으려 하거나 들고 있는 플레이어 쪽 사람·동물·메카노이드.
        private bool Stealing(Pawn p)
        {
            if ((p.Faction != Faction.OfPlayer && p.HostFaction != Faction.OfPlayer) || p.CurJob == null
                || !Village.lots.Any(l => l.kind == LotKind.Store && l.rect.ExpandedBy(1).Contains(p.Position)))
            {
                return false;
            }

            Job job = p.CurJob;
            return StoreGoods(job.targetA.Thing) || StoreGoods(job.targetB.Thing) || (job.targetQueueA?.Any(t => StoreGoods(t.Thing)) ?? false)
                || (p.carryTracker?.CarriedThing != null && Village.IsKept(p.carryTracker.CarriedThing));
        }

        private bool StoreGoods(Thing thing)
        {
            return thing != null && thing.Spawned && Village.IsKept(thing) && Village.LotAt(thing.Position)?.kind == LotKind.Store;
        }

        public void Notify_StoreBroken()
        {
            storeBroken = true;
        }

        // ---- 독이 퍼졌을 때 ----

        // 유독성 낙진이나 독성 분출기의 독이 퍼지면 서둘러 짐을 싸서 떠납니다. 습격을 피하는 중이면 그것이 먼저입니다.
        private void UpdatePoison()
        {
            if (Hurrying || rushed || !NomadUtility.Poisoned(Map))
            {
                return;
            }

            poisoned = true;
            StartPacking("NomadVillage_Poisoned", MessageTypeDefOf.NegativeEvent);
        }

        // ---- 먹을 것을 구할 수 없을 때 ----

        // 남은 식량이 적고 둘레에 딸기나 용설란 같은 야생 열매도 없으면 굶기 전에 떠납니다. 손질할 고기가 있으면 그것부터 먹습니다.
        private void UpdateFood()
        {
            if (Now % 600 != 0 || alarm || rushed || Hurrying || phase < NomadPhase.Build || phase == NomadPhase.Pack)
            {
                return;
            }

            List<Pawn> able = People.Where(p => !p.Downed).ToList();
            if (able.Count == 0 || NutritionPerPerson(able[0], false) >= HungryNutrition || catches.Any(IsCatch)
                || able.Any(p => GameToButcher(p) != null || p.CurJobDef == NomadDefOf.NomadVillage_Butcher || FoodOnGround(p) != null))
            {
                return;
            }

            List<Pawn> foragers = able.Where(p => CanDo(p, WorkTypeDefOf.PlantCutting)).ToList();
            if (!NomadUtility.WildFood(Map, Center).Any(f => foragers.Any(p => p.CanReach(f, PathEndMode.Touch, Danger.Some))))
            {
                StartPacking("NomadVillage_NoFood");
            }
        }

        // ---- 습격이 왔을 때 ----

        // 적 반대쪽으로 나갈 길이 있으면 급히 짐을 쌉니다. 길이 없으면 마을에서 함께 싸우며 다시 찾습니다.
        private void UpdateThreat()
        {
            if (rushed || Now < nextExitSearchTick)
            {
                return;
            }

            List<Pawn> threats = NomadThreat.Find(Map, faction);
            if (threats.Count == 0)
            {
                return;
            }

            if (!FindExit(threats))
            {
                exit = IntVec3.Invalid;
                nextExitSearchTick = Now + ExitRetryTicks;
                return;
            }

            rushed = true;
            if (phase != NomadPhase.Pack)
            {
                sheltering = true;
                GameComponent_NomadVillage.Instance.TakeShelter(Map, leaveTick - Now);
                StartPacking("NomadVillage_Sheltering");
            }
            else
            {
                phaseTick = Now; // 떠나려던 참이면 서둘러 떠나고 돌아오지 않습니다.
            }
        }

        private void RushTick(int inPhase)
        {
            List<Pawn> threats = NomadThreat.Find(Map, faction);
            if (threats.Count == 0)
            {
                // 떠나기 전에 전투가 끝났으면 짐을 다시 풉니다. 떠나려던 참이었으면 그대로 마저 쌉니다.
                rushed = false;
                exit = IntVec3.Invalid;
                if (sheltering)
                {
                    CancelShelter();
                    SetPhase(NomadPhase.Unload, true);
                }

                return;
            }

            bool near = EnemyNear(threats, Center, RushDistance) || People.Any(p => EnemyNear(threats, p.Position, RushDistance * 0.6f));
            bool packed = inPhase > 180 && !People.Any(p => p.CurJobDef == NomadDefOf.NomadVillage_Pack);
            if (near || packed || inPhase > RushTimeout)
            {
                FindExit(threats); // 그사이 적이 움직였으므로 다시 고릅니다.
                lord.ReceiveMemo(LeaveMemo);
            }
        }

        private static bool EnemyNear(List<Pawn> threats, IntVec3 cell, float radius)
        {
            return threats.Any(t => t.Position.InHorDistOf(cell, radius));
        }

        // 나갈 길이 막혔을 때 다른 길을 찾습니다.
        public void RefreshExit()
        {
            if (Now >= nextExitSearchTick)
            {
                nextExitSearchTick = Now + ExitRetryTicks;
                FindExit(NomadThreat.Find(Map, faction));
            }
        }

        // 업고 갈 쓰러진 동료. 가까운 사람부터.
        public Pawn FallenFor(Pawn carrier)
        {
            if (carrier.Downed || carrier.carryTracker?.CarriedThing != null || !carrier.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
            {
                return null;
            }

            return Comrades().Where(p => p != carrier && p.RaceProps.Humanlike && p.Downed)
                .OrderBy(p => p.Position.DistanceToSquared(carrier.Position))
                .FirstOrDefault(p => carrier.CanReserveAndReach(p, PathEndMode.Touch, Danger.Deadly));
        }

        // ---- 결격 ----

        // 특성·과거로 못 하는 일은 맡기지 않습니다. 집 짓기와 치료는 할 수 있는 사람이 아무도 없을 때만 모두가 나섭니다.
        public bool CanDo(Pawn pawn, WorkTypeDef work)
        {
            if (!pawn.WorkTypeIsDisabled(work))
            {
                return true;
            }

            return (work == WorkTypeDefOf.Construction || work == WorkTypeDefOf.Doctor) && !People.Any(p => !p.Downed && !p.WorkTypeIsDisabled(work));
        }

        // ---- 경계와 부상자 ----

        // 이 무리의 사람과 가축. 쓰러져 무리에서 빠진 동료도 포함합니다.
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
            front = People.FirstOrDefault(p => !p.Downed && EnemyNear(p.Position, JobGiver_NomadRally.EngageRadius));
            bool danger = front != null || EnemyNear(Center, 50f) || People.ToList().Any(p => EnemyNear(p.Position, 25f));
            if (!rushed && ((danger && !alarm) || (front != null && before == null)))
            {
                InterruptPeople(null, null, true); // 사냥 나간 사람도 불러들입니다.
            }

            alarm = danger;
        }

        // 마을과 그 둘레. 불을 끄고 음식을 줍는 범위.
        public bool NearVillage(IntVec3 cell)
        {
            return Village.lots.Any(l => l.rect.ExpandedBy(8).Contains(cell));
        }

        // 불이 나면 하던 일(잠 등)을 멈추고 끄게 합니다. 치료·사냥 중인 사람은 그대로 둡니다.
        private void UpdateFire()
        {
            List<Thing> fires = Map.listerThings.ThingsOfDef(ThingDefOf.Fire).Where(f => NearVillage(f.Position)).ToList();
            bool started = fires.Count > 0 && !burning;
            burning = fires.Count > 0;
            if (alarm || rushed || (!started && (Now % 600 != 0 || !fires.Any(f => !Map.reservationManager.IsReservedByAnyoneOf(f, faction)))))
            {
                return;
            }

            foreach (Pawn pawn in People.ToList())
            {
                JobDef current = pawn.CurJobDef;
                if (!pawn.Downed && current != null && !pawn.WorkTagIsDisabled(WorkTags.Firefighting) && current != JobDefOf.BeatFire
                    && current != NomadDefOf.NomadVillage_Hunt && current != NomadDefOf.NomadVillage_Care && current != NomadDefOf.NomadVillage_Rescue)
                {
                    StopJob(pawn);
                }
            }
        }

        // 마을로 가져온 사냥감. 플레이어 물건과 구분하려고 금지 상태인 것만 봅니다.
        public Corpse GameToButcher(Pawn pawn)
        {
            return Map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>().FirstOrDefault(c => c.InnerPawn.RaceProps.Animal
                && ((c.InnerPawn.Faction == null && c.Position.InHorDistOf(Yard, 10f)) || (c.InnerPawn.Faction == faction && NearVillage(c.Position)))
                && c.IsForbidden(Faction.OfPlayer)
                && c.GetRotStage() == RotStage.Fresh && pawn.CanReserveAndReach(c, PathEndMode.Touch, Danger.Some));
        }

        // 적이 아닌 동물(포식자, 덤벼든 사냥감)이 동료나 가축을 다치게 하면 근처 사람이 함께 공격합니다.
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
                    || (current == NomadDefOf.NomadVillage_Hunt && (!alarmHunt || pawn.CurJob.targetA.Thing == Beast));
                if (pawn != except && !pawn.Downed && current != null && !fighting && (near == null || pawn.Position.InHorDistOf(near.Value, 40f)))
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

        // 쓰러지면 무리에서 빠지므로, 회복한 동료를 다시 넣습니다. 피신 때 남겨진 동료도 돌아온 무리에 합쳐집니다.
        private void RejoinRecovered()
        {
            foreach (Pawn pawn in Comrades().ToList())
            {
                if (!pawn.Downed && !pawn.InMentalState && pawn.GetLord() == null)
                {
                    lord.AddPawn(pawn);
                    AddToGroup(pawn);
                    if (!pawn.InBed() && pawn.CurJob != null)
                    {
                        StopJob(pawn);
                    }
                }
            }
        }

        // 마을에서 태어난 새끼도 함께 돌아오게 합니다.
        public void AddToGroup(Pawn pawn)
        {
            if (IsCatch(pawn))
            {
                return;
            }

            if (pawn.RaceProps.Humanlike || Animals.Count(a => !IsCatch(a)) <= HerdLimit)
            {
                GameComponent_NomadVillage.Instance.group.Add(pawn);
            }
        }

        // ---- 창고와 식량 ----

        private IEnumerable<Thing> Stored => Village.StoreCells.SelectMany(c => c.GetThingList(Map))
            .Where(t => t.def.category == ThingCategory.Item && !Village.IsSold(t)).ToList();

        // 창고에 모아 둔 재료와 식사.
        public IEnumerable<Thing> Pantry(Pawn pawn)
        {
            return Stored.Where(t => NomadUtility.IsEdible(pawn, t) && t.GetRotStage() == RotStage.Fresh);
        }

        public float PantryNutrition(Pawn pawn, System.Func<Thing, bool> filter)
        {
            return Pantry(pawn).Where(filter).Sum(t => t.GetStatValue(StatDefOf.Nutrition) * t.stackCount);
        }

        // 무리 전체(창고 + 모든 소지품)의 1인당 영양. 재료는 요리했을 때의 양으로 셉니다.
        public float NutritionPerPerson(Pawn pawn, bool readyOnly)
        {
            List<Pawn> people = People.ToList();
            float ready = PantryNutrition(pawn, t => !NomadUtility.IsRaw(t)) + people.Sum(p => NomadUtility.Nutrition(p, t => NomadUtility.IsReadyFood(p, t)));
            float raw = readyOnly ? 0f : PantryNutrition(pawn, NomadUtility.IsRaw) + people.Sum(p => NomadUtility.Nutrition(p, NomadUtility.IsRaw));
            return (ready + raw * JobDriver_NomadCook.CookedGain) / Mathf.Max(1, people.Count);
        }

        public bool Cooking => People.Any(p => p.CurJobDef == NomadDefOf.NomadVillage_Cook || p.CurJobDef == NomadDefOf.NomadVillage_Preserve);

        // 창고에 내려놓을 것: 날음식·가죽·털·목재 등과, 혼자 먹을 만큼을 넘는 식사와 페미컨. 정착민에게 산 것도 같습니다.
        public static Thing ToStore(Pawn pawn)
        {
            return pawn.inventory.innerContainer.FirstOrDefault(t => t.stackCount > OwnCount(t));
        }

        // 창고에 넣지 않고 각자 지닐 개수.
        private static int OwnCount(Thing t)
        {
            if (NomadUtility.IsValuable(t))
            {
                return int.MaxValue;
            }

            if (NomadUtility.IsGoods(t) || t.def == ThingDefOf.WoodLog)
            {
                return 0;
            }

            // 식사는 두 끼만큼. 창고에서 한 번에 챙기는 양(JobGiver_NomadEat.Portion)보다 많아야 도로 넣지 않습니다.
            return t.def == ThingDefOf.Pemmican ? 40 : t.def == ThingDefOf.MedicineHerbal ? OwnHerbs
                : t.def.IsNutritionGivingIngestible ? Mathf.Max(2, Mathf.CeilToInt(1.8f / Mathf.Max(0.01f, t.GetStatValue(StatDefOf.Nutrition)) - 0.01f)) : int.MaxValue;
        }

        // 물건을 놓을 창고 자리. 같은 더미에 먼저 쌓고, 없으면 선반, 그다음 게르에서 가까운 바닥. 자리가 없으면 Invalid.
        public IntVec3 StoreCell(ThingDef def)
        {
            List<IntVec3> open = OpenStoreCells().OrderByDescending(c => c.GetMaxItemsAllowedInCell(Map)).ThenBy(c => c.DistanceToSquared(Center)).ToList();
            IntVec3 pile = open.Where(c => c.GetThingList(Map).Any(t => t.def == def && t.stackCount < def.stackLimit)).DefaultIfEmpty(IntVec3.Invalid).First();
            return pile.IsValid ? pile : open.Where(c => FreeSpots(c) > 0).DefaultIfEmpty(IntVec3.Invalid).First();
        }

        // 그 칸에 더 놓을 수 있는 묶음 수. 바닥은 한 묶음, 선반은 세 묶음까지입니다.
        private int FreeSpots(IntVec3 c)
        {
            return Mathf.Max(0, c.GetMaxItemsAllowedInCell(Map) - c.GetItemCount(Map));
        }

        // 아직 짓고 있는(지붕이 없는) 창고에는 넣지 않습니다.
        private List<IntVec3> OpenStoreCells()
        {
            List<IntVec3> cells = Village.StoreCells.Where(c => c.Standable(Map) || c.GetEdifice(Map) is Building_Storage).ToList();
            List<IntVec3> ready = cells.Where(c => c.Roofed(Map)).ToList();
            return ready.Count > 0 ? ready : cells;
        }

        // 빈칸이 거의 없으면 창고를 늘립니다. 곧 떠나거나 짓던 것이 남아 있으면 늘리지 않습니다.
        private void ExpandStore()
        {
            if (phase != NomadPhase.Live || alarm || leaveTick - Now < GenDate.TicksPerDay * 2 || Missing().Any()
                || OpenStoreCells().Sum(FreeSpots) > FewStoreSpots)
            {
                return;
            }

            VillageLayout.TryAddStore(Map, Village);
        }

        // 창고에 쌓아 둘 페미컨은 정해진 만큼만 만듭니다.
        public bool EnoughPemmican => Stored.Where(t => t.def == ThingDefOf.Pemmican).Sum(t => t.stackCount) >= Mathf.Max(300, People.Count() * 75);

        // 가진 물건을 모두 창고에 내려놓습니다. 정착민이 가져가지 않게 금지해 둡니다.
        public void StoreAll(Pawn pawn)
        {
            for (int i = 0; i < 30; i++)
            {
                Thing thing = ToStore(pawn);
                IntVec3 cell = thing == null ? IntVec3.Invalid : StoreCell(thing.def);
                if (!cell.IsValid)
                {
                    return;
                }

                int count = thing.stackCount - OwnCount(thing);
                List<IntVec3> inside = Village.StoreCells.ToList();
                if (!pawn.inventory.innerContainer.TryDrop(thing, cell, Map, ThingPlaceMode.Near, count, out _, (t, n) => Village.Keep(t), c => inside.Contains(c)))
                {
                    return;
                }
            }
        }

        // 마을 근처 바닥에 떨어진 음식(창고 안은 제외). 정착지의 생활 구역과 구역(저장·재배) 안의 것은 건드리지 않습니다.
        public Thing FoodOnGround(Pawn pawn)
        {
            return Map.listerThings.ThingsInGroup(ThingRequestGroup.FoodSourceNotPlantOrTree)
                .Where(t => t.def.category == ThingCategory.Item && !Village.StoreCells.Contains(t.Position) && NearVillage(t.Position) && !Village.IsSold(t)
                    && !Map.areaManager.Home[t.Position] && Map.zoneManager.ZoneAt(t.Position) == null && t.GetRotStage() == RotStage.Fresh
                    && NomadUtility.IsEdible(pawn, t))
                .OrderBy(t => t.Position.DistanceToSquared(pawn.Position))
                .FirstOrDefault(t => pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some));
        }

        // ---- 나무와 건물 ----

        private static bool HasWood(Pawn carrier)
        {
            return carrier.inventory.innerContainer.Contains(ThingDefOf.WoodLog);
        }

        public Pawn CarrierWithWood(Pawn forPawn)
        {
            return Animals.FirstOrDefault(c => HasWood(c) && forPawn.CanReserveAndReach(c, PathEndMode.Touch, Danger.Some));
        }

        public void DropWood(Pawn carrier)
        {
            foreach (Thing wood in carrier.inventory.innerContainer.Where(t => t.def == ThingDefOf.WoodLog).ToList())
            {
                carrier.inventory.innerContainer.TryDrop(wood, Yard, Map, ThingPlaceMode.Near, out _, (t, n) => Village.Keep(t), c => !Village.Contains(c));
            }
        }

        // 마을 둘레의 재료. 유목민이 챙겨 둔 것이거나, 생활 구역과 저장·재배 구역 밖에 있는 것만 씁니다.
        private IEnumerable<Thing> Materials(ThingDef def)
        {
            return Map.listerThings.ThingsOfDef(def).Where(t => t.Spawned && (Village.IsKept(t)
                || (NearVillage(t.Position) && !Village.IsSold(t) && !Map.areaManager.Home[t.Position] && Map.zoneManager.ZoneAt(t.Position) == null)));
        }

        public Thing WoodFor(Pawn pawn, int count)
        {
            return StackOf(pawn, Materials(ThingDefOf.WoodLog), count);
        }

        private static List<ThingDef> leathers;

        private static List<ThingDef> Leathers => leathers ?? (leathers = DefDatabase<ThingDef>.AllDefs.Where(d => d.IsLeather).ToList());

        public Thing LeatherFor(Pawn pawn, int count)
        {
            return Leathers.Select(d => StackOf(pawn, Materials(d), count)).FirstOrDefault(t => t != null);
        }

        public bool HasRepairWood(Pawn pawn)
        {
            return Materials(ThingDefOf.WoodLog).Any(t => pawn.CanReach(t, PathEndMode.ClosestTouch, Danger.Some));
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

        // 지금 지어야 하는 것. 집 안 모닥불은 추울 때만, 다른 것이 들어선 자리는 건너뜁니다.
        // 선반은 마을을 다 지은 뒤 생활하면서 만듭니다.
        public IEnumerable<PlanItem> Missing()
        {
            return Village.plan.Where(p => !p.done && (!p.winter || cold) && (!p.IsShelf || phase == NomadPhase.Live) && SpotFree(p.def, p.cell));
        }

        // 아직 지을 것이 있고 나무도 남았는지.
        private bool AnythingToBuild()
        {
            List<PlanItem> missing = Missing().ToList();
            return missing.Count > 0 && (People.Any(p => p.CurJobDef == NomadDefOf.NomadVillage_Build)
                || Materials(ThingDefOf.WoodLog).Sum(t => t.stackCount) >= missing.Min(p => p.WoodCost));
        }

        // 그 자리에 다른 건물이나 건설 예정인 것이 없는지. 플레이어가 지은 것을 밀어내지 않습니다.
        public bool SpotFree(ThingDef def, IntVec3 cell)
        {
            return GenAdj.OccupiedRect(cell, Rot4.North, def.size).Cells.All(c => !c.GetThingList(Map).Any(t => t is Building || t is Blueprint));
        }

        public void FinishItem(PlanItem item)
        {
            ClearPlants(item.def, item.cell);
            Thing thing = ThingMaker.MakeThing(item.def, item.stuff);
            thing.SetFactionDirect(faction);
            GenSpawn.Spawn(thing, item.cell, Map, item.IsShelf ? Rot4.South : Rot4.North, WipeMode.VanishOrMoveAside);
            item.done = true;
        }

        private void ClearPlants(ThingDef def, IntVec3 cell)
        {
            foreach (IntVec3 c in GenAdj.OccupiedRect(cell, Rot4.North, def.size))
            {
                c.GetPlant(Map)?.Destroy();
            }
        }

        public List<Thing> DamagedParts(Pawn pawn)
        {
            return Village.Cells.SelectMany(c => c.GetThingList(Map)).OfType<Building>().Distinct()
                .Where(b => b.HitPoints < b.MaxHitPoints && RepairUtility.PawnCanRepairEver(pawn, b)).Cast<Thing>().ToList();
        }

        // 울타리 안의 나무. 특별한 나무(영혼나무 등)는 베지 않습니다.
        public IEnumerable<Plant> TreesInPen()
        {
            return Village.Pen.Inside.Select(c => c.GetPlant(Map)).Where(p => p != null && p.def.plant.IsTree && p.def.plant.treeCategory != TreeCategory.Super);
        }

        // 짓거나 고칠 목재가 모자라면 마을 둘레의 야생 나무도 벱니다. 생활 구역·구역 안의 것과 플레이어가 지정한 것은 두고 봅니다.
        public IEnumerable<Plant> TreesToCut()
        {
            bool needsWood = phase == NomadPhase.Live && Missing().Sum(p => p.WoodCost) > Materials(ThingDefOf.WoodLog).Sum(t => t.stackCount);
            return !needsWood ? TreesInPen() : TreesInPen().Concat(Map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant).OfType<Plant>()
                .Where(p => p.def.plant.IsTree && p.def.plant.treeCategory != TreeCategory.Super && !p.sown && p.HarvestableNow
                    && p.def.plant.harvestedThingDef == ThingDefOf.WoodLog && p.Position.InHorDistOf(Center, TreeRadius) && !p.Position.Fogged(Map)
                    && !Map.areaManager.Home[p.Position] && Map.zoneManager.ZoneAt(p.Position) == null
                    && !Map.designationManager.AllDesignationsOn(p).Any()));
        }

        // 벤 나무는 울타리 밖에 두고 건축과 수리에 씁니다.
        public void CutTree(Plant tree)
        {
            ThingDef def = tree.def.plant.harvestedThingDef;
            int count = tree.YieldNow();
            tree.Destroy();
            if (def == null || count <= 0)
            {
                return;
            }

            Thing wood = ThingMaker.MakeThing(def);
            wood.stackCount = count;
            GenPlace.TryPlaceThing(wood, Village.Pen.Entrance + IntVec3.South, Map, ThingPlaceMode.Near, (t, n) => Village.Keep(t), c => !Village.Contains(c));
        }

        // 집과 창고 안의 오물과 바닥에 자란 풀.
        public List<Thing> Dirt()
        {
            return Village.lots.Where(l => l.Roofed).SelectMany(l => l.Inside).SelectMany(c => c.GetThingList(Map))
                .Where(t => t is Filth || t is Plant).ToList();
        }

        // ---- 침낭 ----

        private Building_Bed BedAt(IntVec3 cell)
        {
            Thing bed = cell.GetFirstThing(Map, ThingDefOf.Bedroll);
            return bed != null && bed.Faction == faction ? bed as Building_Bed : null;
        }

        public bool NeedsBed(IntVec3 cell)
        {
            return BedAt(cell) == null && SpotFree(ThingDefOf.Bedroll, cell);
        }

        // 침낭을 펼 자리. 살아 있는 사람 수만큼만 폅니다.
        public List<IntVec3> MissingBeds()
        {
            List<IntVec3> empty = Village.beds.Where(c => BedAt(c) == null).ToList();
            int needed = Comrades().Count(p => p.RaceProps.Humanlike) - (Village.beds.Count - empty.Count);
            return empty.Where(c => SpotFree(ThingDefOf.Bedroll, c)).Take(Mathf.Max(0, needed)).ToList();
        }

        // 떠난 사람이 주인으로 남은 침낭을 비웁니다.
        private void FreeOldBeds()
        {
            foreach (Building_Bed bed in Village.beds.Select(BedAt).Where(b => b != null).ToList())
            {
                foreach (Pawn owner in bed.OwnersForReading.Where(p => !p.Spawned || p.Map != Map).ToList())
                {
                    owner.ownership?.UnclaimBed();
                    if (bed.OwnersForReading.Contains(owner))
                    {
                        bed.CompAssignableToPawn.ForceRemovePawn(owner);
                    }
                }
            }
        }

        // 자리를 잡고 처음 한 번, 짐에 남은 것까지 세어도 침낭이 모자라면 짐에서 채웁니다. 이후에 부서진 것은 가죽으로 만듭니다.
        private void FillBeds()
        {
            if (bedsFilled || phase != NomadPhase.Live)
            {
                return;
            }

            bedsFilled = true;
            Pawn holder = Animals.FirstOrDefault() ?? People.FirstOrDefault(p => !p.Downed);
            int packed = lord.ownedPawns.Sum(p => p.inventory.innerContainer.Count(NomadUtility.IsPackedBed));
            for (int i = MissingBeds().Count - packed; i > 0 && holder != null; i--)
            {
                holder.inventory.innerContainer.TryAdd(NomadUtility.MakePackedBed(), false);
            }
        }

        public static Thing PackedBedIn(Pawn holder)
        {
            return holder.inventory.innerContainer.FirstOrDefault(NomadUtility.IsPackedBed);
        }

        // 침낭이 있는 곳: 가축, 다른 사람의 짐, 또는 바닥에 떨어진 것.
        public Thing PackedBedSource()
        {
            return (Thing)Animals.Concat(People).FirstOrDefault(c => PackedBedIn(c) != null)
                ?? Map.listerThings.ThingsInGroup(ThingRequestGroup.MinifiedThing).FirstOrDefault(t => NomadUtility.IsPackedBed(t)
                    && t.Position.InHorDistOf(Center, 30f) && (Village.IsKept(t) || t.IsForbidden(Faction.OfPlayer)));
        }

        public bool AnyBedLeftToPlace()
        {
            return PackedBedSource() != null;
        }

        public void PlaceBed(Pawn pawn, IntVec3 cell)
        {
            if (!(PackedBedIn(pawn) is MinifiedThing packed) || !NeedsBed(cell))
            {
                return;
            }

            Thing bed = packed.InnerThing;
            packed.InnerThing = null;
            packed.Destroy();
            ClearPlants(bed.def, cell);
            bed.SetFactionDirect(faction);
            GenSpawn.Spawn(bed, cell, Map, Rot4.North, WipeMode.VanishOrMoveAside);
        }

        public void MakeBed(IntVec3 cell, ThingDef leather)
        {
            ClearPlants(ThingDefOf.Bedroll, cell);
            Thing bed = ThingMaker.MakeThing(ThingDefOf.Bedroll, leather);
            bed.SetFactionDirect(faction);
            GenSpawn.Spawn(bed, cell, Map, Rot4.North, WipeMode.VanishOrMoveAside);
        }

        // 침낭이 모자랄 때 잘 집 안 바닥. 침낭 자리는 되도록 비워 둡니다. 없으면 Invalid.
        public IntVec3 FloorSpot(Pawn pawn)
        {
            if (phase < NomadPhase.Furnish)
            {
                return IntVec3.Invalid;
            }

            return Village.lots.Where(l => l.kind == LotKind.Ger || l.kind == LotKind.House).SelectMany(l => l.Inside)
                .Where(c => c.Standable(Map) && !c.GetThingList(Map).Any(t => t is Building))
                .OrderBy(c => Village.beds.Contains(c)).ThenBy(c => c.DistanceToSquared(pawn.Position))
                .Where(c => pawn.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Some)).DefaultIfEmpty(IntVec3.Invalid).First();
        }

        // ---- 짐 싸기 ----

        private const int RushLoad = 3; // 급할 때 한 사람이 챙기는 물건 더미 수

        private static int Load(Pawn pawn)
        {
            return pawn.inventory.innerContainer.Count(NomadUtility.IsCargo);
        }

        public Pawn PackCarrier(Pawn pawn)
        {
            return Animals.Where(a => !a.Downed && !IsCatch(a) && pawn.CanReach(a, PathEndMode.Touch, Danger.Some))
                .OrderByDescending(a => a.RaceProps.packAnimal).ThenBy(a => a.inventory.innerContainer.Count).FirstOrDefault();
        }

        // 챙길 것: 침낭, 그다음 창고의 물건. 급할 때는 한 사람이 몇 더미만 직접 듭니다.
        public Thing ThingToPack(Pawn pawn)
        {
            if (rushed && Load(pawn) >= RushLoad)
            {
                return null;
            }

            Building_Bed bed = Village.beds.Select(BedAt).FirstOrDefault(b => b != null && !b.AnyOccupants && pawn.CanReserveAndReach(b, PathEndMode.Touch, Danger.Some));
            return bed ?? Stored.Where(Village.IsKept).OrderByDescending(t => t.MarketValue * t.stackCount)
                .FirstOrDefault(t => pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some));
        }

        public static bool HasCargo(Pawn pawn)
        {
            return Load(pawn) > 0;
        }

        public static void LoadOnto(Pawn from, Pawn carrier)
        {
            foreach (Thing thing in from.inventory.innerContainer.Where(NomadUtility.IsCargo).ToList())
            {
                from.inventory.innerContainer.TryTransferToContainer(thing, carrier.inventory.innerContainer, true);
            }
        }

        // 지난번에 가져간 물건을 아직 싣고 있는 가축.
        public Pawn CarrierWithGoods(Pawn pawn)
        {
            return Animals.FirstOrDefault(a => a.inventory.innerContainer.Any(NomadUtility.IsGoods) && pawn.CanReserveAndReach(a, PathEndMode.Touch, Danger.Some));
        }

        private bool PackingDone()
        {
            return Village.beds.All(c => BedAt(c) == null) && !Stored.Any(Village.IsKept) && (!Animals.Any() || !People.Any(p => !p.Downed && HasCargo(p)));
        }

        // ---- 불과 가축 돌보기 ----

        private void TendCamp()
        {
            foreach (PlanItem item in Village.plan.Where(p => p.def == ThingDefOf.Campfire && (!p.winter || cold)))
            {
                CompRefuelable fire = item.cell.GetFirstThing(Map, ThingDefOf.Campfire)?.TryGetComp<CompRefuelable>();
                if (fire != null && fire.Fuel < 8f)
                {
                    fire.Refuel(10f);
                }
            }

            // 풀이 모자라면 창고의 건초를 먹입니다. 건초가 떨어져도 굶어 죽지는 않게 합니다.
            foreach (Pawn animal in Animals)
            {
                FeedHay(animal);
                if (animal.needs?.food != null && animal.needs.food.CurLevelPercentage < 0.25f)
                {
                    animal.needs.food.CurLevelPercentage = 0.5f;
                }
            }

            // 굶어 쓰러진 사람은 무리에서 빠지므로 Comrades로 셉니다. 절반이 심하게 굶주리면 일찍 떠납니다.
            List<Pawn> people = Comrades().Where(p => p.RaceProps.Humanlike).ToList();
            int starving = people.Count(p => (p.health.hediffSet.GetFirstHediffOfDef(HediffDefOf.Malnutrition)?.Severity ?? 0f) > 0.3f);
            if (starving > 0 && starving * 2 >= people.Count && phase != NomadPhase.Pack)
            {
                StartPacking("NomadVillage_Starving");
            }
        }

        private void FeedHay(Pawn animal)
        {
            Need_Food need = animal.needs?.food;
            Thing hay = need == null || need.CurLevelPercentage > 0.3f || !animal.RaceProps.CanEverEat(ThingDefOf.Hay) ? null : StoredHay();
            if (hay != null)
            {
                float each = hay.GetStatValue(StatDefOf.Nutrition);
                int count = Mathf.Clamp(Mathf.FloorToInt(need.NutritionWanted / each), 1, hay.stackCount);
                hay.SplitOff(count).Destroy();
                need.CurLevel += count * each;
            }
        }

        // ---- 건초, 길들이기, 도축 ----

        public Thing StoredHay()
        {
            return Stored.FirstOrDefault(t => t.def == ThingDefOf.Hay);
        }

        public bool NeedsHay => Stored.Where(t => t.def == ThingDefOf.Hay).Sum(t => t.stackCount) < HayWanted && StoreCell(ThingDefOf.Hay).IsValid
            && !People.Any(p => p.CurJobDef == NomadDefOf.NomadVillage_MakeHay);

        // 도축을 시작하는 수와 멈추는 수를 달리해, 일정량을 한꺼번에 잡습니다.
        private bool Culling
        {
            get
            {
                int count = Animals.Count(a => !IsCatch(a));
                culling = culling ? count > HerdKept : count >= HerdLimit;
                return culling;
            }
        }

        public bool CanTame => !Culling && Now >= nextTameTick && Tamers(false) == 0;

        // 작은 동물은 여덟 시간마다 절반쯤 되는 인원이 한 마리씩 맡아 함께 나섭니다.
        public bool CanTameSmall => Now >= nextSmallTameTick && Tamers(true) + smallTries < SmallTamers;

        private int SmallTamers => Mathf.Clamp(People.Count() / 2, 2, 5);

        private int Tamers(bool small)
        {
            return People.Count(p => p.CurJobDef == NomadDefOf.NomadVillage_Tame && p.CurJob.targetA.Thing is Pawn a && NomadUtility.IsSmall(a) == small);
        }

        public static int HayFor(bool small)
        {
            return small ? 3 : 10;
        }

        public void Notify_TameTried(bool small)
        {
            if (!small || ++smallTries >= SmallTamers)
            {
                DelayTaming(small);
            }
        }

        // 주변 동물이 금방 사라지지 않게 띄엄띄엄 합니다.
        public void DelayTaming(bool small)
        {
            int next = Now + GenDate.TicksPerHour * 8;
            if (small)
            {
                nextSmallTameTick = next;
                smallTries = 0;
            }
            else
            {
                nextTameTick = next;
            }
        }

        public void AddCatch(Pawn animal)
        {
            catches.Add(animal);
        }

        public bool IsCatch(Pawn animal)
        {
            return animal != null && !animal.Dead && animal.Spawned && animal.Faction == faction && catches.Contains(animal);
        }

        // 도축할 가축: 짐을 못 싣는 종류, 수가 많은 종류, 나이 든 것부터. 종류마다 암수 한 마리씩은 되도록, 젖이 나오는 것은 두 마리를 꼭 남깁니다.
        public Pawn ToSlaughter(Pawn pawn)
        {
            // 잡아 온 작은 동물은 마을에 들어오면 바로.
            Pawn caught = catches.FirstOrDefault(a => IsCatch(a) && NearVillage(a.Position) && pawn.CanReserveAndReach(a, PathEndMode.Touch, Danger.Some));
            if (caught != null)
            {
                return caught;
            }

            List<Pawn> herd = Animals.Where(a => !IsCatch(a)).ToList();
            if (!Culling || People.Any(p => p.CurJobDef == NomadDefOf.NomadVillage_Slaughter))
            {
                return null;
            }

            bool spareMilkers = herd.Count(NomadArrival.IsMilker) > NomadArrival.MinMilkers;
            return herd.Where(a => a.inventory.innerContainer.Count == 0 && (spareMilkers || !NomadArrival.IsMilker(a)))
                .OrderBy(a => herd.Count(b => b.kindDef == a.kindDef && b.gender == a.gender) < 2)
                .ThenBy(a => a.RaceProps.packAnimal)
                .ThenByDescending(a => herd.Count(b => b.kindDef == a.kindDef))
                .ThenByDescending(a => a.ageTracker.AgeBiologicalYearsFloat)
                .FirstOrDefault(a => pawn.CanReserveAndReach(a, PathEndMode.Touch, Danger.Some));
        }

        // ---- 약초와 방목 ----

        public const int OwnHerbs = 3;    // 각자 지니는 약초
        private const int HerbLimit = 10; // 창고에 종류마다 이만큼 모이면 그만 모읍니다.
        private const int MinGrass = 25;  // 풀이 이보다 적은 곳에는 방목하지 않습니다.
        private static readonly List<ThingDef> herbs = new List<ThingDef> { ThingDefOf.MedicineHerbal, NomadDefOf.Ambrosia };

        public static List<ThingDef> Herbs => herbs;

        // 평온하게 생활하는 중인지.
        public bool AtLeisure => phase == NomadPhase.Live && !alarm && !burning && !rushed;

        // 창고에 있는 것과, 모아서 아직 넣지 않은 것을 함께 셉니다.
        public bool WantsHerb(ThingDef def)
        {
            return herbs.Contains(def) && Stored.Where(t => t.def == def).Sum(t => t.stackCount)
                + People.Sum(p => p.inventory.innerContainer.Where(t => t.def == def).Sum(t => Mathf.Max(0, t.stackCount - OwnCount(t)))) < HerbLimit;
        }

        public Thing StoredHerbs(Pawn pawn)
        {
            return Stored.FirstOrDefault(t => t.def == ThingDefOf.MedicineHerbal && JobGiver_NomadEat.Unclaimed(pawn, t) > 0
                && pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some, JobGiver_NomadEat.PantrySharers, 1));
        }

        public bool HerdingTime
        {
            get
            {
                int hour = GenLocalDate.HourOfDay(Map);
                return hour >= 8 && hour < 17;
            }
        }

        // 목동이 나가 있는 동안 가축이 머물 풀밭. 아니면 Invalid이고 가축은 울타리 둘레로 돌아옵니다.
        public IntVec3 HerdSpot => pasture.IsValid && AtLeisure && HerdingTime && Now - herdingTick < 3000 ? pasture : IntVec3.Invalid;

        public void Notify_Herding()
        {
            herdingTick = Now;
        }

        // 하루에 한 곳을 정합니다. 마을에서 조금 떨어진 곳 가운데 풀이 가장 많은 곳.
        public bool TryGetPasture(out IntVec3 cell)
        {
            if (!pasture.IsValid || Now - pastureTick > GenDate.TicksPerHour * 16)
            {
                pasture = Now < nextPastureSearchTick ? IntVec3.Invalid : FindPasture();
                pastureTick = Now;
                if (!pasture.IsValid && Now >= nextPastureSearchTick)
                {
                    nextPastureSearchTick = Now + GenDate.TicksPerHour * 2;
                }
            }

            cell = pasture;
            return cell.IsValid;
        }

        private IntVec3 FindPasture()
        {
            IntVec3 best = IntVec3.Invalid;
            int most = MinGrass - 1;
            Pawn animal = Animals.FirstOrDefault(a => !a.Downed);
            for (int i = 0; animal != null && i < 30; i++)
            {
                if (!CellFinder.TryFindRandomCellNear(Center, Map, 45, c => !c.InHorDistOf(Center, 25f) && c.Standable(Map) && !c.Fogged(Map) && !c.Roofed(Map)
                        && c.DistanceToEdge(Map) >= 12, out IntVec3 c2))
                {
                    break;
                }

                int grass = GrassAround(c2);
                if (grass > most && animal.CanReach(c2, PathEndMode.OnCell, Danger.Some))
                {
                    best = c2;
                    most = grass;
                }
            }

            return best;
        }

        // 생활 구역이나 저장·재배 구역이 가까우면 0.
        private int GrassAround(IntVec3 center)
        {
            int grass = 0;
            foreach (IntVec3 c in GenRadial.RadialCellsAround(center, 14f, true))
            {
                if (!c.InBounds(Map))
                {
                    continue;
                }

                if (Map.areaManager.Home[c] || Map.zoneManager.ZoneAt(c) != null)
                {
                    return 0;
                }

                Plant plant = c.GetPlant(Map);
                if (plant != null && JobGiver_HerdGraze.Grazeable(plant))
                {
                    grass++;
                }
            }

            return grass;
        }

        // ---- 거래 ----

        // 마을이 평온할 때만 지도자가 거래에 응합니다.
        private bool Trading => Camping && phase == NomadPhase.Live && !alarm && !burning && !rushed
            && !GameComponent_NomadVillage.Instance.Refusing;

        private void UpdateTrader()
        {
            Pawn leader = GameComponent_NomadVillage.Instance.group.UpdateLeader(People.ToList(), faction);
            foreach (Pawn pawn in People)
            {
                bool trade = pawn == leader && Trading;
                pawn.mindState.wantsToTradeWithColony = trade;
                if (trade)
                {
                    pawn.trader = pawn.trader ?? new Pawn_TraderTracker(pawn);
                    pawn.trader.traderKind = NomadDefOf.NomadVillage_Trader;
                }
            }

            // 귀중품은 지도자가 지닙니다. 지도자가 쓰러져 있으면 다른 사람이 맡습니다.
            Pawn holder = People.Where(p => !p.Downed).OrderByDescending(p => p == leader).FirstOrDefault();
            foreach (Pawn pawn in People.Where(p => p != holder && p.inventory.innerContainer.Any(NomadUtility.IsValuable)).ToList())
            {
                if (holder != null)
                {
                    NomadUtility.HandOverValuables(pawn, holder);
                }
            }
        }

        private void StopTrading()
        {
            foreach (Pawn pawn in GameComponent_NomadVillage.Instance?.group.Everyone ?? Enumerable.Empty<Pawn>())
            {
                if (pawn?.mindState != null)
                {
                    pawn.mindState.wantsToTradeWithColony = false;
                }
            }
        }

        // 창고의 물건, 지도자가 지닌 귀중품과 막 받은 물건, 짐을 싣지 않은 가축.
        public IEnumerable<Thing> TradeGoods(Pawn leader)
        {
            if (!Trading)
            {
                return Enumerable.Empty<Thing>();
            }

            return Stored.Where(Village.IsKept).Concat(leader.inventory.innerContainer.Where(t => NomadUtility.IsGoods(t) || t.def == ThingDefOf.WoodLog))
                .Concat(Animals.Where(a => !a.Downed && !IsCatch(a) && a.inventory.innerContainer.Count == 0))
                .Where(t => t.def.tradeability != Tradeability.None).ToList();
        }

        public Thing Campfire()
        {
            return Village.Plaza.rect.Cells.Select(c => c.GetFirstThing(Map, ThingDefOf.Campfire)).FirstOrDefault(t => t != null);
        }

        // 낮에 가축이 나가 있을 곳: 울타리 둘레의 마을 건물 밖.
        public bool TryFindPasture(Pawn animal, out IntVec3 spot)
        {
            return CellFinder.TryFindRandomCellNear(Village.Pen.rect.CenterCell, Map, 14, c => !Village.Contains(c) && c.Standable(Map)
                && Map.zoneManager.ZoneAt(c) == null && animal.CanReach(c, PathEndMode.OnCell, Danger.Deadly), out spot);
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref leaveTick, "leaveTick");
            Scribe_Values.Look(ref startPeople, "startPeople");
            Scribe_Values.Look(ref phaseTick, "phaseTick", -1);
            Scribe_Values.Look(ref phase, "phase");
            Scribe_Values.Look(ref bedsFilled, "bedsFilled");
            Scribe_Values.Look(ref rushed, "rushed");
            Scribe_Values.Look(ref sheltering, "sheltering");
            Scribe_Values.Look(ref robbed, "robbed");
            Scribe_Values.Look(ref poisoned, "poisoned");
            Scribe_Values.Look(ref storeBroken, "storeBroken");
            Scribe_Values.Look(ref culling, "culling");
            Scribe_Values.Look(ref nextTameTick, "nextTameTick");
            Scribe_Values.Look(ref nextSmallTameTick, "nextSmallTameTick");
            Scribe_Values.Look(ref smallTries, "smallTries");
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                catches.RemoveAll(p => !IsCatch(p));
            }

            Scribe_Collections.Look(ref catches, "catches", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                catches = catches ?? new List<Pawn>();
                catches.RemoveAll(p => p == null);
            }

            Scribe_Values.Look(ref pasture, "pasture", IntVec3.Invalid);
            Scribe_Values.Look(ref pastureTick, "pastureTick");
            Scribe_Values.Look(ref exit, "exit", IntVec3.Invalid);
        }
    }

    public class LordToil_NomadCamp : LordToil
    {
        private LordJob_NomadVillage Job => (LordJob_NomadVillage)lord.LordJob;

        public override IntVec3 FlagLoc => Job.Center;

        public override void UpdateAllDuties()
        {
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = pawn.RaceProps.Humanlike
                    ? new PawnDuty(NomadDefOf.NomadVillage_Stay, Job.Center, 100f)
                    : new PawnDuty(NomadDefOf.NomadVillage_Herd, Job.Village.Pen.rect.CenterCell, 14f);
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

    // 맵 밖으로 나갑니다. 따라잡히면 가까운 적과 싸우고, 쓰러진 동료는 업고 갑니다.
    public class LordToil_NomadExit : LordToil
    {
        private LordJob_NomadVillage Job => (LordJob_NomadVillage)lord.LordJob;

        public override bool AllowSatisfyLongNeeds => false;
        public override IntVec3 FlagLoc => Job.ExitCell;

        public override void UpdateAllDuties()
        {
            IntVec3 focus = Job.ExitCell.IsValid ? Job.ExitCell : Job.Center;
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = new PawnDuty(NomadDefOf.NomadVillage_Exit, focus, 400f);
            }
        }
    }

    // 사람은 정착지를 공격하고, 가축과 전투를 못 하는 사람은 맵 밖으로 떠납니다.
    public class LordToil_NomadAssault : LordToil_AssaultColony
    {
        public LordToil_NomadAssault() : base(false, false)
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

    // 플레이어가 유목민 쪽(사람·가축·건물)을 직접 겨눈 공격만 셉니다. 다른 적을 겨눈 총알이나 폭발에 잘못 맞은 것은 넘어갑니다.
    public class Trigger_NomadTargeted : Trigger_PawnHarmed
    {
        public Trigger_NomadTargeted() : base(1f, true, Faction.OfPlayer)
        {
        }

        public override bool ActivateOn(Lord lord, TriggerSignal signal)
        {
            return base.ActivateOn(lord, signal) && signal.dinfo.IntendedTarget?.Faction == lord.faction;
        }
    }

    public class Trigger_NomadArrested : Trigger
    {
        public override bool ActivateOn(Lord lord, TriggerSignal signal)
        {
            return signal.type == TriggerSignalType.PawnArrestAttempted;
        }
    }

    // 가축은 스스로 문을 열지 못하지만, 유목민의 가축은 마을 울타리 문을 드나들 수 있습니다. 집 안에 들어갔으면 나올 수만 있습니다.
    [HarmonyPatch(typeof(Building_Door), nameof(Building_Door.PawnCanOpen))]
    public static class Patch_Building_Door_PawnCanOpen
    {
        public static void Postfix(Building_Door __instance, Pawn p, ref bool __result)
        {
            if (__result || p == null || !p.RaceProps.Animal || p.Faction?.def != NomadDefOf.NomadVillage_Faction
                || (__instance.Faction != null && __instance.Faction != p.Faction))
            {
                return;
            }

            Lot lot = __instance.Map?.GetComponent<MapComponent_NomadVillage>()?.village?.LotAt(__instance.Position);
            __result = lot != null && (lot.kind == LotKind.Pen || lot.rect.Contains(p.Position));
        }
    }

    // 플레이어 쪽이 창고의 벽·문·선반을 겨눠 부수면 유목민이 알아챕니다. 다른 적을 겨눈 총알에 부서진 것은 넘어갑니다.
    [HarmonyPatch(typeof(Thing), nameof(Thing.Kill))]
    public static class Patch_Thing_Kill_StoreBroken
    {
        public static void Prefix(Thing __instance, DamageInfo? __0)
        {
            if (!(__instance is Building) || __0 == null || !__instance.Spawned || __instance.Faction?.def != NomadDefOf.NomadVillage_Faction)
            {
                return;
            }

            Thing attacker = __0.Value.Instigator;
            Thing intended = __0.Value.IntendedTarget ?? (attacker as Pawn)?.CurJob?.targetA.Thing; // 근접 공격은 겨눈 대상이 비어 있을 수 있습니다.
            if (attacker?.Faction != Faction.OfPlayer || intended?.Faction != __instance.Faction)
            {
                return;
            }

            foreach (LordJob_NomadVillage camp in NomadUtility.JobsOn(__instance.Map))
            {
                if (camp.Village?.LotAt(__instance.Position)?.kind == LotKind.Store)
                {
                    camp.Notify_StoreBroken();
                }
            }
        }
    }

    // 게임은 주인을 가리지 않고 선반 위의 물건을 정착지 자원으로 셉니다. 유목민의 선반은 뺍니다.
    [HarmonyPatch(typeof(ResourceCounter), "ShouldCount")]
    public static class Patch_ResourceCounter_ShouldCount
    {
        public static void Postfix(Thing __0, ref bool __result)
        {
            if (__result && __0.MapHeld != null && __0.PositionHeld.GetEdifice(__0.MapHeld)?.Faction?.def == NomadDefOf.NomadVillage_Faction)
            {
                __result = false;
            }
        }
    }

    // 유목민이 살고 있거나 잠시 피해 있는 동안 플레이어 쪽(정착민·동물·메카노이드·죄수)은 창고 문을 열지 못합니다. 안에 있었으면 나올 수는 있습니다.
    [HarmonyPatch(typeof(Building_Door), nameof(Building_Door.PawnCanOpen))]
    public static class Patch_Building_Door_StoreLocked
    {
        public static void Postfix(Building_Door __instance, Pawn p, ref bool __result)
        {
            if (!__result || p == null || __instance.Faction?.def != NomadDefOf.NomadVillage_Faction
                || (p.Faction != Faction.OfPlayer && p.HostFaction != Faction.OfPlayer))
            {
                return;
            }

            Village village = __instance.Map?.GetComponent<MapComponent_NomadVillage>()?.village;
            Lot lot = village?.occupied == true ? village.LotAt(__instance.Position) : null;
            if (lot?.kind == LotKind.Store && !lot.Inside.Contains(p.Position) && p.Position != __instance.Position)
            {
                __result = false;
            }
        }
    }

    // 유목민이 살고 있거나 잠시 피해 있는 마을은 플레이어가 점거(철거·분리 포함)할 수 없습니다. 두고 떠난 마을은 주인이 없어 점거할 수 있습니다.
    [HarmonyPatch(typeof(Building), nameof(Building.ClaimableBy))]
    public static class Patch_Building_ClaimableBy
    {
        public static void Postfix(Building __instance, Faction by, ref AcceptanceReport __result)
        {
            if (__result.Accepted && by == Faction.OfPlayer && __instance.Spawned && __instance.Faction?.def == NomadDefOf.NomadVillage_Faction
                && __instance.Map.GetComponent<MapComponent_NomadVillage>()?.village?.occupied == true)
            {
                __result = "NomadVillage_VillageInUse".Translate();
            }
        }
    }
}
