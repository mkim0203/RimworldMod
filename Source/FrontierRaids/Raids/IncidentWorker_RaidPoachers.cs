using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace FrontierRaids
{
    // 습격 25 (2026-12-31 사용자 요청, docs/tasks/RAID25.md): 밀렵꾼.
    //   중립으로 들어와 여러 명이 한 마리씩 야생 동물을 사냥하고, 운반자가 사체를 머팔로에 싣습니다.
    //   10구를 실은 머팔로는 맵을 떠나고 새 머팔로가 들어옵니다.
    //   야생 동물을 일정량 사냥하면 정착지의 길들인 동물도 노립니다. 그래도 중립이며, 플레이어가 공격할 때만 적대로 바뀝니다.
    //   맵의 동물이 10마리 미만이 되면 남은 사체만 싣고 떠납니다.
    public class IncidentWorker_RaidPoachers : IncidentWorker_FrontierRaid
    {
        public const string FactionDefName = "FrontierRaids_Poachers";
        private const float PointsPerPawn = 100f; // 사냥꾼 + 호위. 전체 인원 제한 없음(2026-12-31 사용자 결정)
        private const int MinHunters = 4;
        private const int MaxHunters = 16; // 넘는 인원은 사냥하지 않고 사냥꾼을 지키는 호위
        private const float SniperChance = 0.25f;
        private const int FightersPerCarrier = 15; // 2026-12-31 사용자 결정: 운반이 느려 운반자를 늘림
        private const int MinCarriers = 2;
        private const int MaxCarriers = 8;
        private const int CarriersPerMuffalo = 2;
        private const int MinMuffalos = 2;
        private const int MinWildAnimals = 20; // 2026-12-31 사용자 결정

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return base.CanFireNowSub(parms) && parms.target is Map map && !AlreadyHere() && EnoughAnimals(map);
        }

        public override string ManualFailReason(Map map)
        {
            if (AlreadyHere())
            {
                return "FrontierRaids_PoachersFailActive".Translate();
            }

            return EnoughAnimals(map) ? null : "FrontierRaids_PoachersFailNoAnimals".Translate().ToString();
        }

        // 세력을 하나만 재사용하므로, 다른 맵에 있어도 새로 부르지 않습니다(적대 상태가 중립으로 되돌아가는 것 방지).
        private static bool AlreadyHere()
        {
            return Find.Maps.Any(m => m.lordManager.lords.Any(l => l.LordJob is LordJob_Poachers));
        }

        private static bool EnoughAnimals(Map map)
        {
            return !map.Biome.inVacuum && CountWild(map) >= MinWildAnimals;
        }

        private static int CountWild(Map map)
        {
            return map.mapPawns.AllPawnsSpawned.Count(p => PoacherUtility.IsPrey(p, false));
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null || AlreadyHere() || !EnoughAnimals(map))
            {
                return false;
            }

            Faction faction = GetOrCreateFaction();
            if (faction == null || !PoacherUtility.TryFindEntry(map, out IntVec3 entry))
            {
                return false;
            }

            PawnKindDef gunner = DefDatabase<PawnKindDef>.GetNamed("Mercenary_Gunner");
            PawnKindDef sniper = DefDatabase<PawnKindDef>.GetNamed("Mercenary_Sniper");
            PawnKindDef carrierKind = DefDatabase<PawnKindDef>.GetNamed("Villager");
            int fighterCount = Mathf.Max(MinHunters, Mathf.RoundToInt(parms.points / PointsPerPawn));
            int hunterCount = Mathf.Min(fighterCount, MaxHunters);
            List<Pawn> pawns = new List<Pawn>();
            for (int i = 0; i < hunterCount; i++)
            {
                pawns.Add(SpawnHuman(Rand.Chance(SniperChance) ? sniper : gunner, faction, entry, map));
            }

            List<Pawn> guards = new List<Pawn>();
            for (int i = hunterCount; i < fighterCount; i++)
            {
                guards.Add(SpawnHuman(gunner, faction, entry, map));
            }

            pawns.AddRange(guards);
            List<Pawn> carriers = new List<Pawn>();
            int carrierCount = Mathf.Clamp(Mathf.RoundToInt((float)fighterCount / FightersPerCarrier), MinCarriers, MaxCarriers);
            for (int i = 0; i < carrierCount; i++)
            {
                carriers.Add(SpawnHuman(carrierKind, faction, entry, map));
            }

            pawns.AddRange(carriers);
            int muffaloCount = Mathf.Max(MinMuffalos, carrierCount / CarriersPerMuffalo);
            for (int i = 0; i < muffaloCount; i++)
            {
                pawns.Add(PoacherUtility.SpawnMuffalo(faction, entry, map));
            }

            LordMaker.MakeNewLord(faction, new LordJob_Poachers(carriers, guards, entry, CountWild(map)), map, pawns);

            Find.LetterStack.ReceiveLetter("FrontierRaids_PoachersLetterLabel".Translate(),
                "FrontierRaids_PoachersLetterText".Translate(), LetterDefOf.ThreatSmall, new LookTargets(pawns), faction);
            return true;
        }

        private static Pawn SpawnHuman(PawnKindDef kind, Faction faction, IntVec3 entry, Map map)
        {
            // 전에 살아서 떠난 밀렵꾼이 있으면 다시 데려오고, 모자란 만큼만 새로 만듭니다(발생 순간 멈춤과 월드 폰 누적 줄이기, 2026-12-31 사용자 결정).
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer,
                tile: map.Tile, canGeneratePawnRelations: false, mustBeCapableOfViolence: true,
                minChanceToRedressWorldPawn: 1f,
                developmentalStages: DevelopmentalStage.Adult) { RedressValidator = FitToReturn });
            GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(entry, map, 8), map);
            return pawn;
        }

        // 크게 다쳤거나 걷기·손 쓰기를 못 하는 사람은 다시 데려오지 않습니다(습격 24도 씀).
        internal static bool FitToReturn(Pawn pawn)
        {
            return pawn.health.summaryHealth.SummaryHealthPercent >= 0.8f
                && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Moving)
                && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation);
        }

        // 습격 18, 24처럼 게임에 하나만 만들어 재사용. 올 때마다 플레이어와 중립으로 되돌립니다.
        // 전용 숨은 세력이라 적대로 바뀌어도 다른 세력과의 관계는 그대로입니다.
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

    public static class PoacherUtility
    {
        // 지금 노릴 수 있는 동물. 날고 있는 동물은 뺍니다.
        public static bool IsPrey(Pawn p, bool tame)
        {
            return IsHuntable(p, tame) && !p.Flying;
        }

        // 야생 동물, tame이면 플레이어의 길들인 동물도. 퀘스트 동물은 뺍니다.
        public static bool IsHuntable(Pawn p, bool tame)
        {
            return p != null && p.Spawned && !p.Dead && p.IsAnimal && !p.RaceProps.IsAnomalyEntity
                && (p.Faction == null || (tame && p.Faction == Faction.OfPlayer))
                && !p.Position.Fogged(p.Map) && !QuestUtility.IsReservedByQuestOrQuestBeingGenerated(p);
        }

        public static bool TryFindEntry(Map map, out IntVec3 entry)
        {
            return CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReachColony(c),
                map, CellFinder.EdgeRoadChance_Neutral, out entry);
        }

        public static Pawn SpawnMuffalo(Faction faction, IntVec3 entry, Map map)
        {
            Pawn muffalo = PawnGenerator.GeneratePawn(new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamed("Muffalo"), faction,
                PawnGenerationContext.NonPlayer, tile: map.Tile, forceGenerateNewPawn: true, fixedBiologicalAge: 5f));
            GenSpawn.Spawn(muffalo, CellFinder.RandomClosewalkCellNear(entry, map, 5), map);
            return muffalo;
        }

        public static int LoadedCorpses(Pawn muffalo)
        {
            return muffalo.inventory?.innerContainer.Count(t => t is Corpse) ?? 0;
        }

        public static LordJob_Poachers Job(Pawn pawn)
        {
            return pawn.GetLord()?.LordJob as LordJob_Poachers;
        }
    }

    public class LordJob_Poachers : LordJob
    {
        public const int CorpsesPerMuffalo = 10; // 사용자 요구
        private const int LeaveBelowAnimals = 10; // 2026-12-31 사용자 결정(야생 + 길들인 동물)
        private const int StayTicks = GenDate.TicksPerDay * 2;
        private const int HuntersPerSquad = 4;
        private const int MinTameThreshold = 5;
        private const int MaxTameThreshold = 15;
        private const float LeaveAtLosses = 0.5f;
        private const int NewMuffaloDelay = GenDate.TicksPerHour;
        private const int UpdateInterval = 60;
        private const int SearchCooldownTicks = 300;
        private const int IdleLeaveTicks = 1500;
        private const int NeedsInterval = 1000;

        private List<Pawn> carriers = new List<Pawn>();
        private List<Pawn> guards = new List<Pawn>();
        private IntVec3 entry;
        private int tameThreshold;
        private int initialHumans;
        private int startTick = -1;
        private int lastBusyTick;
        private int wildHunted;
        private bool tameHuntStarted;
        private bool finishing; // 동물이 적어져 사냥을 끝내고 남은 사체만 싣는 중
        private bool leaving;
        private List<Pawn> targets = new List<Pawn>();   // 조마다 한 마리
        private List<Pawn> prey = new List<Pawn>();      // 공격한 동물 모두. 죽으면 사체를 corpses로 옮김
        private List<Corpse> corpses = new List<Corpse>();
        private List<int> muffaloArrivals = new List<int>();

        // 사냥감을 못 찾으면 잠시 다시 찾지 않습니다. 저장할 필요 없음.
        private int nextSearchTick;

        public LordJob_Poachers()
        {
        }

        public LordJob_Poachers(List<Pawn> carriers, List<Pawn> guards, IntVec3 entry, int wildAnimals)
        {
            this.carriers = carriers.ToList();
            this.guards = guards.ToList();
            this.entry = entry;
            tameThreshold = Mathf.Clamp(Mathf.RoundToInt(wildAnimals * 0.5f), MinTameThreshold, MaxTameThreshold);
        }

        public override bool AddFleeToil => false;
        public override bool GuiltyOnDowned => false;

        public bool Hostile => lord.faction.HostileTo(Faction.OfPlayer);
        private bool TameOpen => wildHunted >= tameThreshold;

        private IEnumerable<Pawn> Humans => lord.ownedPawns.Where(p => !p.IsAnimal);
        private IEnumerable<Pawn> Muffalos => lord.ownedPawns.Where(p => p.IsAnimal);
        private List<Pawn> Hunters => Humans.Where(p => !IsCarrier(p) && !guards.Contains(p)).ToList();

        public bool IsCarrier(Pawn pawn)
        {
            return carriers.Contains(pawn);
        }

        // 지금 싣고 있는 머팔로: 가득 차지 않은 것 중 가장 많이 실은 것.
        public Pawn ActiveMuffalo => Muffalos.Where(CanLoad).OrderByDescending(PoacherUtility.LoadedCorpses).FirstOrDefault();

        // 운반자가 새로 향할 머팔로. 이미 다른 운반자가 싣으러 가는 몫까지 세어, 가득 찰 머팔로로 몰리지 않게 합니다.
        public Pawn MuffaloFor(Pawn carrier)
        {
            return Muffalos
                .Where(m => CanLoad(m) && PoacherUtility.LoadedCorpses(m) + Inbound(m, carrier) < CorpsesPerMuffalo)
                .OrderByDescending(PoacherUtility.LoadedCorpses)
                .FirstOrDefault();
        }

        private int Inbound(Pawn muffalo, Pawn except)
        {
            return Humans.Count(p => p != except && p.jobs?.curDriver is JobDriver_LoadPoachedCorpse && p.CurJob.targetB.Thing == muffalo);
        }

        public bool CanLoad(Pawn muffalo)
        {
            return muffalo != null && muffalo.Spawned && !muffalo.Downed && lord.ownedPawns.Contains(muffalo)
                && PoacherUtility.LoadedCorpses(muffalo) < CorpsesPerMuffalo;
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_Poachers hunt = new LordToil_Poachers();
            graph.StartingToil = hunt;
            LordToil_PoachersLeave leave = new LordToil_PoachersLeave();
            graph.AddToil(leave);

            Transition done = new Transition(hunt, leave);
            done.AddTrigger(new Trigger_Custom(signal =>
            {
                CheckAttackedByPlayer(signal);
                return leaving;
            }));
            done.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(done);
            return graph;
        }

        // 플레이어(정착민, 포탑 등)가 공격하거나 붙잡을 때만 적대로 바뀌고, 가까운 적과 싸우며 사냥을 계속합니다.
        // 사냥당하는 길들인 동물의 반격은 공격으로 치지 않습니다.
        private void CheckAttackedByPlayer(TriggerSignal signal)
        {
            bool attacked = (signal.type == TriggerSignalType.PawnDamaged || signal.type == TriggerSignalType.PawnLost)
                && signal.dinfo.Instigator?.Faction == Faction.OfPlayer
                && !(signal.dinfo.Instigator is Pawn attacker && attacker.IsAnimal);
            bool captured = signal.type == TriggerSignalType.PawnLost && signal.condition == PawnLostCondition.MadePrisoner;
            if ((attacked || captured) && !Hostile)
            {
                BecomeHostile();
                Messages.Message("FrontierRaids_PoachersProvoked".Translate(), new LookTargets(lord.ownedPawns),
                    MessageTypeDefOf.NegativeEvent, false);
            }
        }

        private void BecomeHostile()
        {
            lord.faction.SetRelationDirect(Faction.OfPlayer, FactionRelationKind.Hostile, false, null, null);
            foreach (Pawn pawn in lord.ownedPawns)
            {
                Map.reachability.ClearCacheFor(pawn);
            }
        }

        public override void LordJobTick()
        {
            int now = Find.TickManager.TicksGame;
            if (startTick < 0)
            {
                startTick = now;
                lastBusyTick = now;
                initialHumans = Humans.Count();
            }

            if (leaving)
            {
                return;
            }

            if (now % NeedsInterval == 0)
            {
                FillNeeds();
            }

            if (now % UpdateInterval != 0)
            {
                return;
            }

            CollectDeadPrey();
            BringMuffalos(now);
            if (!finishing && Map.mapPawns.AllPawnsSpawned.Count(p => PoacherUtility.IsHuntable(p, true)) < LeaveBelowAnimals)
            {
                finishing = true;
                targets.Clear();
            }

            if (!finishing)
            {
                UpdateTargets(Hunters, now);
            }

            bool corpsesPending = CorpsesPending();
            if (targets.Any(t => t != null) || corpsesPending)
            {
                lastBusyTick = now;
            }

            leaving = (finishing && !corpsesPending)
                || now - startTick >= StayTicks
                || now - lastBusyTick > IdleLeaveTicks
                || Humans.Count() <= initialHumans * LeaveAtLosses
                || !Humans.Any(IsCarrier)
                || (muffaloArrivals.Count == 0 && !Muffalos.Any());
        }

        // 머무는 동안 사냥과 운반만 하도록 배고픔과 졸음을 채웁니다.
        private void FillNeeds()
        {
            foreach (Pawn pawn in lord.ownedPawns)
            {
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

        private void CollectDeadPrey()
        {
            corpses.RemoveAll(c => c == null || c.Destroyed);
            foreach (Pawn animal in prey.ToList())
            {
                if (animal != null && !animal.Dead && animal.Spawned)
                {
                    continue;
                }

                prey.Remove(animal);
                if (animal?.Dead != true)
                {
                    continue;
                }

                if (animal.Faction == null)
                {
                    wildHunted++;
                }

                if (animal.Corpse != null && !corpses.Contains(animal.Corpse))
                {
                    corpses.Add(animal.Corpse);
                }
            }
        }

        private void BringMuffalos(int now)
        {
            for (int i = muffaloArrivals.Count - 1; i >= 0; i--)
            {
                if (now < muffaloArrivals[i])
                {
                    continue;
                }

                IntVec3 cell = entry;
                if (!cell.Standable(Map) && !PoacherUtility.TryFindEntry(Map, out cell))
                {
                    continue;
                }

                muffaloArrivals.RemoveAt(i);
                lord.AddPawn(PoacherUtility.SpawnMuffalo(lord.faction, cell, Map));
                lord.CurLordToil.UpdateAllDuties();
            }
        }

        // 사냥꾼은 한 조에 4명 이상(전체가 4명 미만이면 모두 한 조). 조마다 한 마리를 함께 노립니다.
        private static int SquadCount(int hunters)
        {
            return Mathf.Max(1, hunters / HuntersPerSquad);
        }

        private void UpdateTargets(List<Pawn> hunters, int now)
        {
            int squads = hunters.Count == 0 ? 0 : SquadCount(hunters.Count);
            while (targets.Count < squads)
            {
                targets.Add(null);
            }

            if (targets.Count > squads)
            {
                targets.RemoveRange(squads, targets.Count - squads);
            }

            bool recheckReach = now % (UpdateInterval * 5) == 0;
            for (int i = 0; i < squads; i++)
            {
                Pawn leader = hunters[i];
                Pawn current = targets[i];
                if (current != null && (!current.Spawned || current.Dead || (current.Faction != null && !tameHuntStarted)
                    || (recheckReach && !CanReachPrey(leader, current))))
                {
                    targets[i] = null;
                }

                if (targets[i] == null && now >= nextSearchTick)
                {
                    targets[i] = FindPrey(leader);
                    if (targets[i] == null)
                    {
                        nextSearchTick = now + SearchCooldownTicks;
                        continue;
                    }

                    Notice(targets[i]);
                    if (targets[i].Faction == Faction.OfPlayer)
                    {
                        StartTameHunt(targets[i]);
                    }
                }
            }
        }

        // 가까운 동물부터. 강한 동물은 뒤로 미루고, 날뛰는 동물은 먼저 처리합니다.
        private Pawn FindPrey(Pawn leader)
        {
            return Map.mapPawns.AllPawnsSpawned
                .Where(p => PoacherUtility.IsPrey(p, TameOpen) && !targets.Contains(p))
                .OrderBy(p => p.Position.DistanceTo(leader.Position) + p.kindDef.combatPower * 0.2f - (p.InAggroMentalState ? 1000f : 0f))
                .FirstOrDefault(p => CanReachPrey(leader, p));
        }

        // 중립이면 문을 열고 들어가고, 적대가 되면 습격자처럼 문과 울타리를 부숩니다.
        private bool CanReachPrey(Pawn hunter, Pawn animal)
        {
            return hunter.CanReach(animal, PathEndMode.Touch, Danger.Deadly, Hostile, Hostile);
        }

        private void StartTameHunt(Pawn animal)
        {
            if (tameHuntStarted)
            {
                return;
            }

            tameHuntStarted = true;
            Messages.Message("FrontierRaids_PoachersTameHunt".Translate(), new LookTargets(animal), MessageTypeDefOf.ThreatSmall, false);
        }

        public Pawn TargetFor(Pawn hunter)
        {
            List<Pawn> hunters = Hunters;
            int index = hunters.IndexOf(hunter);
            if (index < 0 || targets.Count == 0)
            {
                return null;
            }

            Pawn target = targets[index % targets.Count];
            return target != null && target.Spawned && !target.Dead ? target : null;
        }

        // 덤벼드는 동물과 싸울 때도 불러서 그 사체까지 챙깁니다.
        public void Notice(Pawn animal)
        {
            if (animal != null && animal.IsAnimal && (animal.Faction == null || animal.Faction == Faction.OfPlayer) && !prey.Contains(animal))
            {
                prey.Add(animal);
            }
        }

        // 중립일 때는 정착민이 저장 구역으로 옮긴 사체에 손대지 않습니다.
        private bool Collectable(Corpse corpse)
        {
            return corpse != null && corpse.Spawned && corpse.Map == Map && (Hostile || !corpse.IsInAnyStorage());
        }

        public Corpse NextCorpse(Pawn pawn)
        {
            return corpses
                .Where(c => Collectable(c) && pawn.CanReserve(c))
                .OrderBy(c => c.Position.DistanceToSquared(pawn.Position))
                .FirstOrDefault(c => pawn.CanReach(c, PathEndMode.ClosestTouch, Danger.Deadly, Hostile, Hostile));
        }

        private bool CorpsesPending()
        {
            List<Pawn> haulers = Humans.Where(IsCarrier).ToList();
            return corpses.Any(c => haulers.Any(h => h.carryTracker?.CarriedThing == c
                || (Collectable(c) && h.CanReach(c, PathEndMode.ClosestTouch, Danger.Deadly, Hostile, Hostile))));
        }

        // 머팔로는 실을 사체 곁으로, 없으면 사냥꾼을 따라갑니다. 사람은 머팔로 곁에서 기다립니다.
        // 호위는 사냥꾼마다 나눠 붙어 따라다닙니다.
        public Thing FollowTarget(Pawn pawn)
        {
            int guardIndex = guards.IndexOf(pawn);
            List<Pawn> hunters = guardIndex < 0 ? null : Hunters;
            if (hunters?.Count > 0)
            {
                return hunters[guardIndex % hunters.Count];
            }

            if (!pawn.IsAnimal)
            {
                return ActiveMuffalo ?? Hunters.FirstOrDefault(h => h != pawn);
            }

            return (Thing)corpses.Where(Collectable).OrderBy(c => c.Position.DistanceToSquared(pawn.Position)).FirstOrDefault()
                ?? Humans.FirstOrDefault();
        }

        public void Notify_Loaded(Pawn muffalo)
        {
            if (!CanLoad(muffalo))
            {
                lord.CurLordToil.UpdateAllDuties();
                muffalo.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
        }

        public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
        {
            base.Notify_PawnLost(p, condition);
            if (condition != PawnLostCondition.ExitedMap || !p.IsAnimal)
            {
                return;
            }

            if (!leaving)
            {
                muffaloArrivals.Add(Find.TickManager.TicksGame + NewMuffaloDelay);
            }

            // 가져간 사체는 없앱니다(월드 폰의 소지품으로 세이브에 남지 않게).
            foreach (Thing corpse in p.inventory.innerContainer.Where(t => t is Corpse).ToList())
            {
                corpse.Destroy();
            }
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref carriers, "carriers", LookMode.Reference);
            Scribe_Collections.Look(ref guards, "guards", LookMode.Reference);
            Scribe_Values.Look(ref entry, "entry");
            Scribe_Values.Look(ref tameThreshold, "tameThreshold");
            Scribe_Values.Look(ref initialHumans, "initialHumans");
            Scribe_Values.Look(ref startTick, "startTick", -1);
            Scribe_Values.Look(ref lastBusyTick, "lastBusyTick");
            Scribe_Values.Look(ref wildHunted, "wildHunted");
            Scribe_Values.Look(ref tameHuntStarted, "tameHuntStarted");
            Scribe_Values.Look(ref finishing, "finishing");
            Scribe_Values.Look(ref leaving, "leaving");
            Scribe_Collections.Look(ref targets, "targets", LookMode.Reference);
            Scribe_Collections.Look(ref prey, "prey", LookMode.Reference);
            Scribe_Collections.Look(ref corpses, "corpses", LookMode.Reference);
            Scribe_Collections.Look(ref muffaloArrivals, "muffaloArrivals", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                carriers = carriers ?? new List<Pawn>();
                guards = guards ?? new List<Pawn>();
                targets = targets ?? new List<Pawn>();
                prey = prey ?? new List<Pawn>();
                corpses = corpses ?? new List<Corpse>();
                muffaloArrivals = muffaloArrivals ?? new List<int>();
            }
        }
    }

    public class LordToil_Poachers : LordToil
    {
        public override bool AllowSatisfyLongNeeds => false;

        public override void UpdateAllDuties()
        {
            LordJob_Poachers job = (LordJob_Poachers)lord.LordJob;
            foreach (Pawn pawn in lord.ownedPawns)
            {
                if (!pawn.IsAnimal)
                {
                    pawn.mindState.duty = new PawnDuty(DefDatabase<DutyDef>.GetNamed("FrontierRaids_Poach"));
                }
                else if (PoacherUtility.LoadedCorpses(pawn) >= LordJob_Poachers.CorpsesPerMuffalo)
                {
                    pawn.mindState.duty = PoacherExit(DutyDefOf.ExitMapBest);
                }
                else
                {
                    pawn.mindState.duty = new PawnDuty(DefDatabase<DutyDef>.GetNamed("FrontierRaids_PoacherMuffalo"));
                }
            }
        }

        public static PawnDuty PoacherExit(DutyDef def)
        {
            return new PawnDuty(def) { locomotion = LocomotionUrgency.Jog };
        }
    }

    // 모두 떠남. 머팔로는 실은 사체를 그대로 가지고 나갑니다.
    public class LordToil_PoachersLeave : LordToil
    {
        public override bool AllowSatisfyLongNeeds => false;

        public override void UpdateAllDuties()
        {
            foreach (Pawn pawn in lord.ownedPawns)
            {
                pawn.mindState.duty = LordToil_Poachers.PoacherExit(pawn.IsAnimal
                    ? DutyDefOf.ExitMapBest
                    : DefDatabase<DutyDef>.GetNamed("ExitMapBestAndDefendSelf"));
            }
        }
    }

    // 사냥꾼과 호위 1순위: 가까운 적(적대가 된 뒤의 정착민, 덤벼드는 동물). 건물은 노리지 않습니다.
    public class JobGiver_PoacherFight : JobGiver_AIFightEnemies
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_Poachers lordJob = PoacherUtility.Job(pawn);
            return lordJob == null || lordJob.IsCarrier(pawn) ? null : base.TryGiveJob(pawn);
        }

        protected override bool ExtraTargetValidator(Pawn pawn, Thing target)
        {
            return target is Pawn && base.ExtraTargetValidator(pawn, target);
        }

        protected override Thing FindAttackTarget(Pawn pawn)
        {
            Thing target = base.FindAttackTarget(pawn);
            PoacherUtility.Job(pawn)?.Notice(target as Pawn);
            return target;
        }
    }

    // 운반자: 사체를 들어 머팔로에 싣습니다.
    public class JobGiver_LoadPoachedCorpse : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_Poachers lordJob = PoacherUtility.Job(pawn);
            if (lordJob == null || !lordJob.IsCarrier(pawn))
            {
                return null;
            }

            Pawn muffalo = lordJob.MuffaloFor(pawn);
            Corpse corpse = muffalo == null ? null : lordJob.NextCorpse(pawn);
            if (corpse == null)
            {
                return null;
            }

            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("FrontierRaids_LoadPoachedCorpse"), corpse, muffalo);
            job.count = 1;
            job.locomotionUrgency = LocomotionUrgency.Jog;
            job.canBashDoors = lordJob.Hostile;
            job.canBashFences = lordJob.Hostile;
            return job;
        }
    }

    // 사냥꾼: 같은 조가 한 마리를 함께 공격합니다. 쓰러진 동물도 죽을 때까지 공격합니다.
    public class JobGiver_PoachHunt : ThinkNode_JobGiver
    {
        private const int JobTicks = 240;

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_Poachers lordJob = PoacherUtility.Job(pawn);
            Pawn target = lordJob?.TargetFor(pawn);
            if (target == null)
            {
                return null;
            }

            Verb verb = pawn.TryGetAttackVerb(target, true);
            if (verb == null)
            {
                return null;
            }

            if (verb.verbProps.IsMeleeAttack)
            {
                Job melee = Setup(JobMaker.MakeJob(JobDefOf.AttackMelee, target), lordJob);
                melee.killIncappedTarget = true;
                return melee;
            }

            if (verb.CanHitTarget(target))
            {
                Job shoot = Setup(JobMaker.MakeJob(JobDefOf.AttackStatic, target), lordJob);
                shoot.endIfCantShootTargetFromCurPos = true;
                return shoot;
            }

            bool found = CastPositionFinder.TryFindCastPosition(new CastPositionRequest
            {
                caster = pawn,
                target = target,
                verb = verb,
                maxRangeFromTarget = verb.EffectiveRange,
                wantCoverFromTarget = false
            }, out IntVec3 cell) && cell != pawn.Position;

            // 쏠 자리가 없으면 사냥감에게 다가갑니다.
            return Setup(JobMaker.MakeJob(JobDefOf.Goto, found ? new LocalTargetInfo(cell) : new LocalTargetInfo(target)), lordJob);
        }

        private static Job Setup(Job job, LordJob_Poachers lordJob)
        {
            job.expiryInterval = JobTicks;
            job.checkOverrideOnExpire = true;
            job.locomotionUrgency = LocomotionUrgency.Jog;
            job.canBashDoors = lordJob.Hostile;
            job.canBashFences = lordJob.Hostile;
            return job;
        }
    }

    public class JobGiver_PoacherFollow : ThinkNode_JobGiver
    {
        private const float NearRadius = 7f;

        protected override Job TryGiveJob(Pawn pawn)
        {
            Thing goal = PoacherUtility.Job(pawn)?.FollowTarget(pawn);
            if (goal != null && goal.Spawned && !pawn.Position.InHorDistOf(goal.Position, NearRadius)
                && CellFinder.TryFindRandomCellNear(goal.Position, pawn.Map, 5,
                    c => c.Standable(pawn.Map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly), out IntVec3 dest))
            {
                Job move = JobMaker.MakeJob(JobDefOf.Goto, dest);
                move.locomotionUrgency = LocomotionUrgency.Jog;
                move.expiryInterval = 180;
                move.checkOverrideOnExpire = true;
                return move;
            }

            Job wait = JobMaker.MakeJob(JobDefOf.Wait);
            wait.expiryInterval = 90;
            return wait;
        }
    }

    // A: 사체, B: 머팔로
    public class JobDriver_LoadPoachedCorpse : JobDriver
    {
        private const int LoadTicks = 60;

        private Pawn Muffalo => job.targetB.Thing as Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => PoacherUtility.Job(pawn)?.CanLoad(Muffalo) != true);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch).FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            yield return Toils_General.Wait(LoadTicks, TargetIndex.B);

            Toil load = ToilMaker.MakeToil("LoadPoachedCorpse");
            load.defaultCompleteMode = ToilCompleteMode.Instant;
            load.initAction = () =>
            {
                Pawn muffalo = Muffalo;
                Thing carried = pawn.carryTracker.CarriedThing;
                if (carried != null && pawn.carryTracker.innerContainer.TryTransferToContainer(carried, muffalo.inventory.innerContainer))
                {
                    PoacherUtility.Job(pawn)?.Notify_Loaded(muffalo);
                }
            };
            yield return load;
        }
    }
}
