using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace FrontierRaids
{
    // 습격 18 (2026-12-21 사용자 요청, docs/tasks/RAID18.md): 금품(은) 요구 습격.
    //   적대 세력의 요구자 1명이 맵 가장자리에서 걸어 들어와 은을 요구합니다(머리 위 "?", 정착민 선택 후 우클릭으로 은 주기).
    //   1일 안에 다 주면 은을 가지고 떠나고 끝. 못 주면 떠나고, 플레이어가 공격하거나 죽으면 바로 습격으로 전환:
    //   세계 지도에 보복 습격대 표시가 요구자가 온 방향에서 출발해 2일 뒤 도착하고, 그때 같은 방향 가장자리에서 일반 습격이 걸어 들어옵니다.
    // [해석] 게임의 구걸 퀘스트(Ideology 전용)의 LordToil_WaitForItems만 빌려 씁니다(Ideology 없이도 동작).
    public class IncidentWorker_RaidExtortion : IncidentWorker_FrontierRaid
    {
        public const string EnvoyFactionDefName = "FrontierRaids_ExtortionEnvoys";
        private const float SilverPerPoint = 1.5f;
        private const int MinSilver = 300;
        private const int MaxSilver = 2000; // 2026-12-21 사용자 결정

        public static int SilverFor(float points)
        {
            return Mathf.Clamp(Mathf.RoundToInt(points * SilverPerPoint), MinSilver, MaxSilver);
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null)
            {
                return false;
            }

            Faction raider = parms.faction ?? FrontierRaidUtility.forcedFaction ?? FrontierRaidUtility.RandomHostileHumanlikeFaction(this, parms);
            if (raider == null || raider.defeated || !raider.HostileTo(Faction.OfPlayer))
            {
                return false;
            }

            Faction envoyFaction = GetOrCreateEnvoyFaction();
            if (envoyFaction == null)
            {
                return false;
            }

            // 요구자와 나중 습격대가 같은 방향에서 오도록 세계 지도 출발 지점을 먼저 정합니다.
            PlanetTile from = WorldObject_EndingRaidMarker.TryFindStartTile(map.Tile, out PlanetTile start) ? start : PlanetTile.Invalid;
            if (!GameComponent_EndingRaid.TryFindEntryCell(map, from, out IntVec3 entry)
                && !CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReachColony(c),
                    map, CellFinder.EdgeRoadChance_Neutral, out entry))
            {
                return false;
            }

            PawnKindDef kind = raider.RandomPawnKind() ?? raider.def.basicMemberKind;
            if (kind == null)
            {
                return false;
            }

            Pawn demander = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, raider, PawnGenerationContext.NonPlayer,
                tile: map.Tile, mustBeCapableOfViolence: true, developmentalStages: DevelopmentalStage.Adult));
            if (demander == null)
            {
                return false;
            }

            // 정착민·포탑이 바로 공격하지 않게 숨은 중립 세력으로 옮김(외모·이념은 적대 세력 것 그대로).
            demander.SetFaction(envoyFaction);
            GenSpawn.Spawn(demander, entry, map);

            if (!RCellFinder.TryFindRandomSpotJustOutsideColony(demander, out IntVec3 waitSpot))
            {
                waitSpot = entry;
            }

            int amount = SilverFor(parms.points);
            LordMaker.MakeNewLord(envoyFaction, new LordJob_Extortion(raider, demander, waitSpot, amount, from), map, new List<Pawn> { demander });

            Find.LetterStack.ReceiveLetter(
                "FrontierRaids_ExtortionLetterLabel".Translate(raider.Name),
                "FrontierRaids_ExtortionLetterText".Translate(demander.LabelShort, raider.Name, amount),
                LetterDefOf.ThreatSmall, new LookTargets(demander), raider);
            return true;
        }

        // 습격 9 혼합 세력처럼 게임에 하나만 만들어 재사용. 매번 플레이어와 중립(호감도 0)으로 되돌립니다.
        private static Faction GetOrCreateEnvoyFaction()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(EnvoyFactionDefName);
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

    public enum ExtortionOutcome
    {
        Waiting,
        Paid,
        Refused,
        Attacked
    }

    // 요구자 1명의 행동: 정착지 밖에서 은을 기다림("?" 표시, 우클릭 은 주기) → 다 받으면 떠남 / 1일 지나면 떠나고 보복 습격 예약 /
    // 플레이어에게 공격받으면 맞서며 떠나고 보복 습격 예약. 죽거나 붙잡혀도 보복 습격 예약.
    public class LordJob_Extortion : LordJob
    {
        private Faction raiderFaction;
        private Pawn demander;
        private IntVec3 waitSpot;
        private int amount;
        private PlanetTile entryFrom = PlanetTile.Invalid;
        private ExtortionOutcome outcome = ExtortionOutcome.Waiting;

        public LordJob_Extortion()
        {
        }

        public LordJob_Extortion(Faction raiderFaction, Pawn demander, IntVec3 waitSpot, int amount, PlanetTile entryFrom)
        {
            this.raiderFaction = raiderFaction;
            this.demander = demander;
            this.waitSpot = waitSpot;
            this.amount = amount;
            this.entryFrom = entryFrom;
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_WaitForItems wait = new LordToil_WaitForItems(demander, ThingDefOf.Silver, amount, waitSpot);
            graph.AddToil(wait);
            graph.StartingToil = wait;
            LordToil_ExitMap leave = new LordToil_ExitMap(LocomotionUrgency.Walk, false, true);
            graph.AddToil(leave);
            LordToil_ExitMapAndDefendSelf flee = new LordToil_ExitMapAndDefendSelf();
            graph.AddToil(flee);

            Transition paid = new Transition(wait, leave);
            paid.AddTrigger(new Trigger_Custom(_ => wait.HasAllRequestedItems));
            paid.AddPostAction(new TransitionAction_EndAllJobs());
            paid.AddPostAction(new TransitionAction_Custom(OnPaid));
            graph.AddTransition(paid);

            Transition timeout = new Transition(wait, leave);
            timeout.AddTrigger(new Trigger_TicksPassed(GenDate.TicksPerDay));
            timeout.AddPostAction(new TransitionAction_EndAllJobs());
            timeout.AddPostAction(new TransitionAction_Custom(() => ConvertToRaid(ExtortionOutcome.Refused)));
            graph.AddTransition(timeout);

            Transition attacked = new Transition(wait, flee);
            attacked.AddSource(leave);
            attacked.AddTrigger(new Trigger_PawnHarmed(1f, false, Faction.OfPlayer));
            attacked.AddTrigger(new Trigger_BecamePlayerEnemy());
            attacked.AddPostAction(new TransitionAction_EndAllJobs());
            attacked.AddPostAction(new TransitionAction_Custom(() => ConvertToRaid(ExtortionOutcome.Attacked)));
            graph.AddTransition(attacked);

            return graph;
        }

        public override void Notify_PawnLost(Pawn p, PawnLostCondition condition)
        {
            base.Notify_PawnLost(p, condition);
            if (p == demander && (condition == PawnLostCondition.Killed || condition == PawnLostCondition.MadePrisoner
                || condition == PawnLostCondition.MadeSlave || condition == PawnLostCondition.ChangedFaction))
            {
                ConvertToRaid(ExtortionOutcome.Attacked);
            }
        }

        private void OnPaid()
        {
            if (outcome != ExtortionOutcome.Waiting)
            {
                return;
            }

            outcome = ExtortionOutcome.Paid;
            Messages.Message("FrontierRaids_ExtortionPaid".Translate(demander.LabelShort),
                demander, MessageTypeDefOf.NeutralEvent, false);
        }

        // 이미 보복 습격이 예약됐으면 다시 예약하지 않습니다. 지불한 뒤 공격해도 습격으로 바뀝니다 [해석].
        private void ConvertToRaid(ExtortionOutcome reason)
        {
            if (outcome == ExtortionOutcome.Refused || outcome == ExtortionOutcome.Attacked)
            {
                return;
            }

            outcome = reason;
            Map map = lord?.Map ?? demander?.MapHeld ?? Find.AnyPlayerHomeMap;
            WorldObject marker = GameComponent_ExtortionRaid.Schedule(map, raiderFaction, entryFrom);
            string name = raiderFaction?.Name ?? "?";
            string key = reason == ExtortionOutcome.Refused ? "FrontierRaids_ExtortionRefusedText" : "FrontierRaids_ExtortionAttackedText";
            Find.LetterStack.ReceiveLetter("FrontierRaids_ExtortionRaidComingLabel".Translate(name),
                key.Translate(name, demander?.LabelShort ?? "?"), LetterDefOf.ThreatBig,
                marker != null ? new LookTargets(marker) : LookTargets.Invalid, raiderFaction);
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref raiderFaction, "raiderFaction");
            Scribe_References.Look(ref demander, "demander");
            Scribe_Values.Look(ref waitSpot, "waitSpot");
            Scribe_Values.Look(ref amount, "amount");
            Scribe_Values.Look(ref entryFrom, "entryFrom", PlanetTile.Invalid);
            Scribe_Values.Look(ref outcome, "outcome", ExtortionOutcome.Waiting);
        }
    }

    // 보복 습격 예약(저장됨). 2일 뒤 요구자가 온 방향의 가장자리에서 일반 습격이 걸어 들어옵니다.
    public class GameComponent_ExtortionRaid : GameComponent
    {
        public const string MarkerDefName = "FrontierRaids_ExtortionRaidMarker";
        public const int RaidDelayTicks = GenDate.TicksPerDay * 2;

        private List<ExtortionRaid> raids = new List<ExtortionRaid>();
        private int nextId;

        public GameComponent_ExtortionRaid(Game game)
        {
        }

        public static GameComponent_ExtortionRaid Instance => Current.Game?.GetComponent<GameComponent_ExtortionRaid>();

        // 예약하고 세계 지도 표시를 만듭니다. 표시를 못 만들어도 습격은 예약됩니다.
        public static WorldObject Schedule(Map map, Faction faction, PlanetTile entryFrom)
        {
            GameComponent_ExtortionRaid comp = Instance;
            if (comp == null || map == null)
            {
                return null;
            }

            int fireTick = Find.TickManager.TicksGame + RaidDelayTicks;
            string key = "Extortion_" + comp.nextId++;
            comp.raids.Add(new ExtortionRaid { map = map, faction = faction, fireTick = fireTick, entryFrom = entryFrom });

            PlanetTile start = entryFrom;
            if (!start.Valid && WorldObject_EndingRaidMarker.TryFindStartTile(map.Tile, out PlanetTile found))
            {
                start = found;
            }

            return start.Valid ? WorldObject_EndingRaidMarker.Spawn(key, start, map.Tile, fireTick, MarkerDefName) : null;
        }

        public override void GameComponentTick()
        {
            if (raids.Count == 0 || Find.TickManager.TicksGame % 250 != 0)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            foreach (ExtortionRaid raid in raids.Where(r => now >= r.fireTick).ToList())
            {
                raids.Remove(raid);
                if (raid.map != null && Find.Maps.Contains(raid.map))
                {
                    Fire(raid);
                }
            }
        }

        private static void Fire(ExtortionRaid raid)
        {
            Faction faction = raid.faction;
            if (faction != null && (faction.defeated || !faction.HostileTo(Faction.OfPlayer)))
            {
                faction = null;
            }

            if (!TryFire(raid.map, faction, raid.entryFrom) && faction != null)
            {
                TryFire(raid.map, null, raid.entryFrom);
            }
        }

        private static bool TryFire(Map map, Faction faction, PlanetTile entryFrom)
        {
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
            parms.forced = true;
            parms.faction = faction;
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            if (GameComponent_EndingRaid.TryFindEntryCell(map, entryFrom, out IntVec3 entry))
            {
                parms.spawnCenter = entry;
            }

            return IncidentDefOf.RaidEnemy.Worker.TryExecute(parms);
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref raids, "extortionRaids", LookMode.Deep);
            Scribe_Values.Look(ref nextId, "extortionNextId");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                raids = raids ?? new List<ExtortionRaid>();
            }
        }
    }

    public class ExtortionRaid : IExposable
    {
        public Map map;
        public Faction faction;
        public int fireTick;
        public PlanetTile entryFrom = PlanetTile.Invalid;

        public void ExposeData()
        {
            Scribe_References.Look(ref map, "map");
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref fireTick, "fireTick");
            Scribe_Values.Look(ref entryFrom, "entryFrom", PlanetTile.Invalid);
        }
    }
}
