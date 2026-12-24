using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace FrontierRaids
{
    // 엔딩 습격 (2026-12-21 사용자 요구, 문서 docs/tasks/TASK_ENDING.md): 엔딩 이벤트 동시 습격.
    //   코어 엔딩(우주선 탈출: 우주선 반응로 가동)과 Royalty 엔딩(왕족 승천: 퀘스트 수락)이 시작되면
    //   1일 뒤 경고 편지, 7일 뒤 FrontierRaids 습격 3개(습격 1, 2, 3, 4, 5, 12, 13, 14, 15, 19 중 DLC로 가능한 것)를
    //   한 세력으로 6시간 간격(즉시, 6시간, 12시간 뒤)으로 하나씩 발생. 가능한 습격이 3개보다 적으면 습격 9(혼합 습격)를 3회.
    //   기존 엔딩 이벤트는 그대로 두고 추가로 일어납니다.
    // [해석] 각 습격은 전체 포인트를 따로 씁니다. 설정에서 꺼 둔 습격은 고르지 않습니다. 기지 가치 조건(습격 15)은 보지 않습니다.
    public class GameComponent_EndingRaid : GameComponent
    {
        private const int AlarmDelayTicks = GenDate.TicksPerDay;
        private const int RaidDelayTicks = GenDate.TicksPerDay * 7;
        private const int RaidCount = 3;
        private static readonly int[] CandidateRaidNumbers = { 1, 2, 3, 4, 5, 12, 13, 14, 15, 19 };
        private const int FallbackRaidNumber = 9;
        // 2026-12-21 사용자 요청: 3개가 한꺼번에 오면 게임이 느려지므로 6시간 간격으로 하나씩(즉시, 6시간 뒤, 12시간 뒤).
        private const int WaveIntervalTicks = GenDate.TicksPerHour * 6;

        private List<EndingRaidSchedule> schedules = new List<EndingRaidSchedule>();
        private List<EndingRaidWave> waves = new List<EndingRaidWave>();
        private HashSet<string> triggeredKeys = new HashSet<string>();

        public GameComponent_EndingRaid(Game game)
        {
        }

        public static GameComponent_EndingRaid Instance => Current.Game?.GetComponent<GameComponent_EndingRaid>();

        // 엔딩 시작을 알림. key는 같은 엔딩이 두 번 등록되지 않게 하는 값(퀘스트 id, 반응로 id).
        // source: 이 엔딩이 취소되는 조건(반응로 파괴, 승천 퀘스트 실패). null이면 취소되지 않음(개발자 메뉴).
        public static void Notify_EndingStarted(string key, Map map, EndingRaidSource source = null)
        {
            GameComponent_EndingRaid comp = Instance;
            if (comp == null || map == null || !comp.triggeredKeys.Add(key))
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            comp.schedules.Add(new EndingRaidSchedule
            {
                map = map,
                alarmTick = now + AlarmDelayTicks,
                raidTick = now + RaidDelayTicks,
                source = source,
                key = key
            });
        }

        public override void GameComponentTick()
        {
            if ((schedules.Count == 0 && waves.Count == 0) || Find.TickManager.TicksGame % 250 != 0)
            {
                return;
            }

            CancelEndedSources();

            int now = Find.TickManager.TicksGame;
            foreach (EndingRaidWave wave in waves.Where(w => now >= w.fireTick).ToList())
            {
                waves.Remove(wave);
                Map waveMap = ResolveMap(wave.map);
                if (waveMap != null && wave.def != null)
                {
                    FireWithFallback(wave.def, waveMap, wave.faction, wave.entryFrom);
                }
            }

            foreach (EndingRaidSchedule schedule in schedules.ToList())
            {
                Map map = ResolveMap(schedule.map);
                if (!schedule.alarmSent && now >= schedule.alarmTick)
                {
                    schedule.alarmSent = true;
                    if (map != null)
                    {
                        Find.LetterStack.ReceiveLetter("FrontierRaids_EndingRaidAlarmLabel".Translate(),
                            "FrontierRaids_EndingRaidAlarmText".Translate(), LetterDefOf.ThreatSmall);
                        SpawnMarkers(schedule, map);
                    }
                }

                if (now >= schedule.raidTick)
                {
                    schedules.Remove(schedule);
                    if (map != null)
                    {
                        FireEndingRaids(map, schedule.source, schedule.entryFrom);
                    }
                }
            }
        }

        // 2026-12-21 사용자 요청: 우주선 반응로가 파괴되거나 왕족 승천 퀘스트가 실패하면(행성 군주(고위 성주) 사망 등)
        // 그 엔딩의 예고 습격(아직 안 온 경고·습격, 6시간 간격으로 남은 습격)을 취소합니다.
        private void CancelEndedSources()
        {
            // 저장·불러오기 뒤에는 일정과 남은 습격이 source를 따로 갖고 있으므로 key로 묶습니다.
            List<EndingRaidSource> cancelled = schedules.Select(s => s.source)
                .Concat(waves.Select(w => w.source))
                .Where(s => s != null && s.ShouldCancel)
                .GroupBy(s => s.key)
                .Select(g => g.First())
                .ToList();
            if (cancelled.Count == 0)
            {
                return;
            }

            HashSet<string> keys = new HashSet<string>(cancelled.Select(s => s.key));
            schedules.RemoveAll(s => s.source != null && keys.Contains(s.source.key));
            waves.RemoveAll(w => w.source != null && keys.Contains(w.source.key));
            foreach (WorldObject_EndingRaidMarker marker in Find.WorldObjects.AllWorldObjects
                .OfType<WorldObject_EndingRaidMarker>().Where(m => keys.Contains(m.key)).ToList())
            {
                marker.Destroy();
            }
            foreach (EndingRaidSource source in cancelled)
            {
                Messages.Message((source.kind == EndingRaidSourceKind.ShipReactor
                    ? "FrontierRaids_EndingRaidCancelledReactor" : "FrontierRaids_EndingRaidCancelledQuest").Translate(),
                    MessageTypeDefOf.PositiveEvent, false);
            }
        }

        // 2026-12-21 사용자 요청: 세계 지도 연출. 경고 편지 때 습격 수만큼 '대규모 습격대' 표시를 임의의 먼 지점(30~50칸)에 만들어
        // 습격 시각(7일차, +6시간, +12시간)에 기지에 도착하도록 이동시킵니다. 세 표시는 같은 지점에서 출발합니다 [해석].
        private static void SpawnMarkers(EndingRaidSchedule schedule, Map map)
        {
            PlanetTile home = map.Tile;
            if (!WorldObject_EndingRaidMarker.TryFindStartTile(home, out PlanetTile start))
            {
                return;
            }

            schedule.entryFrom = start;
            string markerKey = schedule.source?.key ?? schedule.key;
            for (int i = 0; i < RaidCount; i++)
            {
                WorldObject_EndingRaidMarker.Spawn(markerKey, start, home, schedule.raidTick + WaveIntervalTicks * i);
            }
        }

        // 원래 맵이 사라졌으면(예: 우주선 맵을 떠남) 플레이어 정착지 중 하나로.
        private static Map ResolveMap(Map map)
        {
            if (map != null && Find.Maps.Contains(map))
            {
                return map;
            }

            return Find.Maps.Where(m => m.IsPlayerHome).OrderByDescending(m => m.wealthWatcher.WealthTotal).FirstOrDefault();
        }

        public static void FireEndingRaids(Map map, EndingRaidSource source = null, PlanetTile? entryFrom = null)
        {
            List<IncidentDef> candidates = FrontierRaidUtility.AllRaidDefs()
                .Where(d => CandidateRaidNumbers.Contains(d.GetModExtension<FrontierRaidExtension>().raidNumber)
                    && FrontierRaidsMod.Settings.IsEnabled(d))
                .ToList();

            if (candidates.Count < RaidCount)
            {
                IncidentDef mixed = FrontierRaidUtility.AllRaidDefs()
                    .FirstOrDefault(d => d.GetModExtension<FrontierRaidExtension>().raidNumber == FallbackRaidNumber);
                if (mixed != null)
                {
                    FireInWaves(Enumerable.Repeat(mixed, RaidCount).ToList(), map, null, source, entryFrom ?? PlanetTile.Invalid);
                }

                return;
            }

            List<IncidentDef> chosen = candidates.InRandomOrder().Take(RaidCount).ToList();
            FireInWaves(chosen, map, FindCommonFaction(chosen, map), source, entryFrom ?? PlanetTile.Invalid);
        }

        // 첫 습격은 바로, 나머지는 6시간 간격으로 예약(저장됨). 세력은 처음에 정한 것을 끝까지 씁니다.
        private static void FireInWaves(List<IncidentDef> defs, Map map, Faction faction, EndingRaidSource source, PlanetTile entryFrom)
        {
            SendStartLetter(defs, map);
            FireWithFallback(defs[0], map, faction, entryFrom);

            GameComponent_EndingRaid comp = Instance;
            int now = Find.TickManager.TicksGame;
            for (int i = 1; i < defs.Count; i++)
            {
                EndingRaidWave wave = new EndingRaidWave { def = defs[i], map = map, faction = faction, fireTick = now + WaveIntervalTicks * i, source = source, entryFrom = entryFrom };
                if (comp != null)
                {
                    comp.waves.Add(wave);
                }
                else
                {
                    FireWithFallback(wave.def, map, faction, entryFrom);
                }
            }
        }

        // 같은 세력으로 실패하면(그 세력에 맞는 편성이 없거나, 그 사이 적대가 풀린 경우 등) 세력을 지정하지 않고 다시 시도.
        private static void FireWithFallback(IncidentDef def, Map map, Faction faction, PlanetTile entryFrom)
        {
            if (faction != null && (faction.defeated || !faction.HostileTo(Faction.OfPlayer)))
            {
                faction = null;
            }

            if (!Fire(def, map, faction, entryFrom) && faction != null)
            {
                Fire(def, map, null, entryFrom);
            }
        }

        // 2026-12-21 사용자 요청: 7일차 습격이 왜 왔는지 알 수 있게, 첫 습격 직전에 엔딩 대규모 습격 시작 편지(섞인 습격 목록과 도착 시간)를 보냅니다.
        private static void SendStartLetter(List<IncidentDef> defs, Map map)
        {
            string list = string.Join("\n", defs.Select((d, i) => "  - " + d.LabelCap + " ("
                + (i == 0 ? "FrontierRaids_EndingRaidWaveNow".Translate().ToString()
                    : "FrontierRaids_EndingRaidWaveLater".Translate(WaveIntervalTicks * i / GenDate.TicksPerHour).ToString()) + ")"));
            Find.LetterStack.ReceiveLetter("FrontierRaids_EndingRaidStartLabel".Translate(),
                "FrontierRaids_EndingRaidStartText".Translate(list), LetterDefOf.ThreatBig, new LookTargets(map.Parent));
        }

        // 고른 습격 모두가 쓸 수 있는 적대 인간형 세력 하나(균등 랜덤). 없으면 null(각 습격이 알아서 고름).
        private static Faction FindCommonFaction(List<IncidentDef> defs, Map map)
        {
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
            List<IncidentWorker_PawnsArrive> workers = defs.Select(d => d.Worker).OfType<IncidentWorker_PawnsArrive>().ToList();
            if (workers.Count == 0)
            {
                return null;
            }

            for (int attempt = 0; attempt < 10; attempt++)
            {
                Faction f = FrontierRaidUtility.RandomHostileHumanlikeFaction(workers[0], parms);
                if (f == null)
                {
                    return null;
                }

                if (workers.All(w => w.FactionCanBeGroupSource(f, parms, false)))
                {
                    return f;
                }
            }

            return null;
        }

        private static bool Fire(IncidentDef def, Map map, Faction faction, PlanetTile entryFrom)
        {
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(def.category, map);
            parms.forced = true;
            parms.faction = faction;
            // 2026-12-21 사용자 요청: 세계 지도 습격대 연출과 맞게 맵 가장자리에서 걸어서 진입(외부 진입).
            // 습격대가 온 방향(출발 타일 쪽)의 가장자리에서 들어옵니다. 방향을 모르면(개발자 메뉴, 이전 저장) 가장자리 아무 곳.
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            if (TryFindEntryCell(map, entryFrom, out IntVec3 entry))
            {
                parms.spawnCenter = entry;
            }

            FrontierRaidUtility.forcedFaction = faction;
            try
            {
                return def.Worker.TryExecute(parms);
            }
            finally
            {
                FrontierRaidUtility.forcedFaction = null;
            }
        }

        // 습격 18(은 요구)도 씀.
        public static bool TryFindEntryCell(Map map, PlanetTile entryFrom, out IntVec3 cell)
        {
            cell = IntVec3.Invalid;
            if (!entryFrom.Valid || !map.Tile.Valid || entryFrom == map.Tile || entryFrom.Layer != map.Tile.Layer)
            {
                return false;
            }

            Rot4 side = Find.WorldGrid.GetRotFromTo(map.Tile, entryFrom);
            return CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map)
                && map.reachability.CanReachColony(c), map, side, CellFinder.EdgeRoadChance_Hostile, out cell);
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref schedules, "endingRaidSchedules", LookMode.Deep);
            Scribe_Collections.Look(ref triggeredKeys, "endingRaidTriggeredKeys", LookMode.Value);
            Scribe_Collections.Look(ref waves, "endingRaidWaves", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                waves = waves ?? new List<EndingRaidWave>();
                waves.RemoveAll(w => w.def == null);
                schedules = schedules ?? new List<EndingRaidSchedule>();
                triggeredKeys = triggeredKeys ?? new HashSet<string>();
            }
        }
    }

    public class EndingRaidSchedule : IExposable
    {
        public Map map;
        public int alarmTick;
        public int raidTick;
        public bool alarmSent;
        public EndingRaidSource source;
        public string key;
        public PlanetTile entryFrom = PlanetTile.Invalid;

        public void ExposeData()
        {
            Scribe_Values.Look(ref entryFrom, "entryFrom", PlanetTile.Invalid);
            Scribe_Deep.Look(ref source, "source");
            Scribe_Values.Look(ref key, "key");
            Scribe_References.Look(ref map, "map");
            Scribe_Values.Look(ref alarmTick, "alarmTick");
            Scribe_Values.Look(ref raidTick, "raidTick");
            Scribe_Values.Look(ref alarmSent, "alarmSent");
        }
    }

    public enum EndingRaidSourceKind
    {
        ShipReactor,
        RoyalAscentQuest
    }

    // 엔딩 습격을 일으킨 것(반응로 또는 왕족 승천 퀘스트). 이것이 사라지거나 실패하면 엔딩 습격을 취소합니다.
    public class EndingRaidSource : IExposable
    {
        public string key;
        public EndingRaidSourceKind kind;
        public Thing reactor;
        public Quest quest;

        // 반응로: 파괴됨(참조가 풀려 null인 경우 포함). 퀘스트: 성공 말고 다른 결과로 끝남
        // (게임 데이터 확인: 고위 성주(행성 군주) 등 손님이 죽으면 퀘스트가 Fail로 끝남).
        public bool ShouldCancel
        {
            get
            {
                if (kind == EndingRaidSourceKind.ShipReactor)
                {
                    return reactor == null || reactor.Destroyed;
                }

                if (quest == null)
                {
                    return true;
                }

                QuestState state = quest.State;
                return state != QuestState.Ongoing && state != QuestState.NotYetAccepted && state != QuestState.EndedSuccess;
            }
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref key, "key");
            Scribe_Values.Look(ref kind, "kind");
            Scribe_References.Look(ref reactor, "reactor");
            Scribe_References.Look(ref quest, "quest");
        }
    }

    // 엔딩 대규모 습격 중 아직 오지 않은 습격 하나(6시간 간격 예약).
    public class EndingRaidWave : IExposable
    {
        public IncidentDef def;
        public Map map;
        public Faction faction;
        public int fireTick;
        public EndingRaidSource source;
        public PlanetTile entryFrom = PlanetTile.Invalid;

        public void ExposeData()
        {
            Scribe_Values.Look(ref entryFrom, "entryFrom", PlanetTile.Invalid);
            Scribe_Deep.Look(ref source, "source");
            Scribe_Defs.Look(ref def, "def");
            Scribe_References.Look(ref map, "map");
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref fireTick, "fireTick");
        }
    }

    // 코어 엔딩 시작: 우주선 반응로 가동(동면 해제 시작). 반응로마다 한 번.
    [HarmonyPatch(typeof(CompHibernatable), nameof(CompHibernatable.Startup))]
    public static class Patch_CompHibernatable_Startup
    {
        public static void Postfix(CompHibernatable __instance)
        {
            if (__instance.parent is Building_ShipReactor reactor && __instance.State == HibernatableStateDefOf.Starting)
            {
                string key = "ShipReactor_" + reactor.thingIDNumber;
                GameComponent_EndingRaid.Notify_EndingStarted(key, reactor.Map,
                    new EndingRaidSource { key = key, kind = EndingRaidSourceKind.ShipReactor, reactor = reactor });
            }
        }
    }

    // Royalty 엔딩 시작: 왕족 승천 퀘스트 수락. 퀘스트마다 한 번(실패 후 다시 받은 퀘스트는 새로 셈).
    [HarmonyPatch(typeof(Quest), nameof(Quest.Accept))]
    public static class Patch_Quest_Accept
    {
        private const string RoyalAscentQuestDefName = "EndGame_RoyalAscent";

        public static void Postfix(Quest __instance)
        {
            if (__instance?.root?.defName != RoyalAscentQuestDefName)
            {
                return;
            }

            Map map = __instance.QuestLookTargets.Select(t => t.Map).FirstOrDefault(m => m != null && m.IsPlayerHome)
                ?? Find.AnyPlayerHomeMap;
            string key = "Quest_" + __instance.id;
            GameComponent_EndingRaid.Notify_EndingStarted(key, map,
                new EndingRaidSource { key = key, kind = EndingRaidSourceKind.RoyalAscentQuest, quest = __instance });
        }
    }
}
