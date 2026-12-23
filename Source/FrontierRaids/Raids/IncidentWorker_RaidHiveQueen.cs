using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace FrontierRaids
{
    // 습격 20 (2026-12-23 사용자 요청, docs/tasks/RAID20.md): 군락 여왕 발견. (Odyssey 필요)
    //   게임의 곤충 군락 이벤트처럼 군락이 솟아나고, 붉은 군락 1개가 추가로 생깁니다. 장소는 산 지붕 아래 또는 오염지대.
    //   5일 뒤 붉은 군락에서 군락 여왕이 태어나면 맵의 모든 곤충이 정착지를 공격합니다. 그 전에 부수면 취소됩니다.
    public class IncidentWorker_RaidHiveQueen : IncidentWorker_FrontierRaid
    {
        private const int MaxHivesOnMap = 30; // 게임 원본(IncidentWorker_Infestation)과 같은 값
        private const int MinPollutedCells = 30;
        private const float PollutedCheckRadius = 5.9f;

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return base.CanFireNowSub(parms)
                && parms.target is Map map
                && Faction.OfInsects != null
                && HiveUtility.TotalSpawnedHivesCount(map, false) < MaxHivesOnMap
                && !QueenHiveActive(map)
                && TryFindSpot(map, false, out _, out _);
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            ThingDef tunnelDef = DefDatabase<ThingDef>.GetNamedSilentFail(QueenHive.TunnelDefName);
            if (map == null || tunnelDef == null || Faction.OfInsects == null || QueenHiveActive(map)
                || !TryFindSpot(map, parms.forced, out IntVec3 root, out bool polluted))
            {
                return false;
            }

            // 일반 군락 수는 게임 원본과 같은 계산.
            float points = parms.points * IncidentWorker_Infestation.PointsFactorCurve.Evaluate(parms.points);
            int hiveCount = Mathf.Max(GenMath.RoundRandom(points / IncidentWorker_Infestation.HivePoints), 1);
            InfestationUtility.SpawnTunnels(hiveCount, map, false, polluted, null, root, null);

            CompProperties_SpawnerHives hiveProps = ThingDefOf.Hive.GetCompProperties<CompProperties_SpawnerHives>();
            IntVec3 queenLoc = CompSpawnerHives.FindChildHiveLocation(root, map, ThingDefOf.Hive, hiveProps, polluted, true);
            if (!queenLoc.IsValid)
            {
                queenLoc = CellFinder.RandomClosewalkCellNear(root, map, 6, c => c.GetEdifice(map) == null && c != root);
            }

            Thing tunnel = GenSpawn.Spawn(ThingMaker.MakeThing(tunnelDef), queenLoc, map);
            Find.LetterStack.ReceiveLetter(def.LabelCap, "FrontierRaids_HiveQueenLetterText".Translate(QueenHive.HatchDays),
                LetterDefOf.ThreatBig, new LookTargets(tunnel));
            Find.TickManager.slower.SignalForceNormalSpeedShort();
            return true;
        }

        private static bool QueenHiveActive(Map map)
        {
            return map.listerThings.AllThings.Any(t => t is QueenHive || t is QueenHiveTunnel);
        }

        // 산 지붕(게임 원본의 장소 찾기)과 오염지대가 모두 가능하면 반반으로 고릅니다 [해석].
        // forced(옵션·개발자 메뉴 수동 발생)이면 게임의 까다로운 자리 조건을 못 채워도 산 지붕 아래 빈칸이면 허용합니다.
        private static bool TryFindSpot(Map map, bool forced, out IntVec3 cell, out bool polluted)
        {
            polluted = Rand.Bool;
            if (TryFindSpotOfKind(map, polluted, out cell))
            {
                return true;
            }

            polluted = !polluted;
            if (TryFindSpotOfKind(map, polluted, out cell))
            {
                return true;
            }

            polluted = false;
            return forced && TryFindAnyMountainRoofCell(map, out cell);
        }

        // 게임 원본(InfestationCellFinder)은 산 지붕 말고도 깊이·밝기·온도·정착지 건물과의 거리까지 점수로 따져서,
        // 얕게 판 곳이나 작은 산에서는 산 지붕이 있어도 자리를 못 찾습니다.
        private static bool TryFindAnyMountainRoofCell(Map map, out IntVec3 result)
        {
            return map.AllCells
                .Where(c => (c.GetRoof(map)?.isThickRoof ?? false) && c.Standable(map) && !c.Fogged(map)
                    && c.GetEdifice(map) == null && c.GetFirstPawn(map) == null && map.reachability.CanReachColony(c))
                .TryRandomElement(out result);
        }

        public override string ManualFailReason(Map map)
        {
            if (Faction.OfInsects == null)
            {
                return "FrontierRaids_HiveQueenFailNoInsects".Translate();
            }

            return QueenHiveActive(map)
                ? "FrontierRaids_HiveQueenFailActive".Translate()
                : "FrontierRaids_HiveQueenFailNoSpot".Translate();
        }

        private static bool TryFindSpotOfKind(Map map, bool polluted, out IntVec3 cell)
        {
            return polluted ? TryFindPollutedCell(map, out cell) : InfestationCellFinder.TryFindCell(out cell, map);
        }

        private static bool TryFindPollutedCell(Map map, out IntVec3 result)
        {
            result = IntVec3.Invalid;
            PollutionGrid grid = map.pollutionGrid;
            if (!ModsConfig.BiotechActive || grid.TotalPollution < MinPollutedCells)
            {
                return false;
            }

            foreach (IntVec3 c in grid.AllPollutableCells.Where(grid.IsPolluted).InRandomOrder())
            {
                if (c.Standable(map) && !c.Fogged(map) && c.GetEdifice(map) == null
                    && GenRadial.RadialCellsAround(c, PollutedCheckRadius, true).Count(x => x.InBounds(map) && grid.IsPolluted(x)) >= MinPollutedCells
                    && map.reachability.CanReachColony(c))
                {
                    result = c;
                    return true;
                }
            }

            return false;
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
        }
    }

    // 붉은 군락이 솟아나기 전의 굴(일반 군락 굴과 같은 연출).
    public class QueenHiveTunnel : GroundSpawner
    {
        protected override void Spawn(Map map, IntVec3 loc)
        {
            ThingDef hiveDef = DefDatabase<ThingDef>.GetNamed(QueenHive.HiveDefName);
            QueenHive hive = (QueenHive)GenSpawn.Spawn(ThingMaker.MakeThing(hiveDef), loc, map);
            hive.SetFaction(Faction.OfInsects);
            hive.StartCountdown();
            hive.CompDormant.WakeUp();
        }
    }

    // 군락 여왕용 붉은 군락. 5일 뒤 여왕이 태어나고, 그 전에 부서지면 아무 일도 없습니다. 새 군락은 만들지 않습니다(Def에서 뺌).
    public class QueenHive : Hive
    {
        public const string HiveDefName = "FrontierRaids_QueenHive";
        public const string TunnelDefName = "FrontierRaids_QueenHiveTunnel";
        public const string QueenKindDefName = "HiveQueen";
        public const int HatchDays = 5;

        private int hatchTick = -1;
        private bool hatching;

        public void StartCountdown()
        {
            hatchTick = Find.TickManager.TicksGame + GenDate.TicksPerDay * HatchDays;
        }

        protected override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (Spawned && hatchTick >= 0 && Find.TickManager.TicksGame >= hatchTick)
            {
                Hatch();
            }
        }

        private void Hatch()
        {
            Map map = Map;
            IntVec3 loc = Position;
            hatchTick = -1;
            PawnKindDef queenKind = DefDatabase<PawnKindDef>.GetNamedSilentFail(QueenKindDefName);
            if (queenKind == null)
            {
                return; // Odyssey를 끈 저장 파일
            }

            hatching = true;
            Destroy(DestroyMode.Vanish);
            Pawn queen = PawnGenerator.GeneratePawn(queenKind, Faction.OfInsects);
            GenSpawn.Spawn(queen, CellFinder.RandomClosewalkCellNear(loc, map, 2), map);
            StartAssault(map);
            Find.LetterStack.ReceiveLetter("FrontierRaids_HiveQueenBornLabel".Translate(), "FrontierRaids_HiveQueenBornText".Translate(),
                LetterDefOf.ThreatBig, new LookTargets(queen));
            Find.TickManager.slower.SignalForceNormalSpeedShort();
        }

        // 맵의 모든 곤충(여왕 포함)을 하나의 공격 무리로 묶습니다. 도망·시간 제한 없이 죽을 때까지 싸웁니다.
        // 아직 발견하지 못한 곳(안개 속 고대 유적 등)의 곤충은 뺍니다 [해석].
        private static void StartAssault(Map map)
        {
            List<Pawn> insects = map.mapPawns.SpawnedPawnsInFaction(Faction.OfInsects)
                .Where(p => !p.Dead && !p.Downed && !p.InMentalState && !p.Position.Fogged(map))
                .ToList();
            foreach (Pawn insect in insects)
            {
                insect.GetLord()?.Notify_PawnLost(insect, PawnLostCondition.ForcedToJoinOtherLord, null);
            }

            LordMaker.MakeNewLord(Faction.OfInsects,
                new LordJob_AssaultColony(Faction.OfInsects, false, false, false, false, false, false, false), map, insects);
            foreach (Pawn insect in insects)
            {
                insect.jobs?.EndCurrentJob(JobCondition.InterruptForced); // 자거나 군락을 돌보던 곤충도 바로 출발
            }
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            bool cancelled = Spawned && !hatching && hatchTick >= 0 && mode != DestroyMode.Vanish;
            Map map = Map;
            IntVec3 loc = Position;
            base.Destroy(mode);
            if (cancelled)
            {
                Messages.Message("FrontierRaids_HiveQueenCancelled".Translate(), new TargetInfo(loc, map), MessageTypeDefOf.PositiveEvent);
            }
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            if (hatchTick < 0)
            {
                return text;
            }

            string line = "FrontierRaids_HiveQueenCountdown".Translate(
                Mathf.Max(0, hatchTick - Find.TickManager.TicksGame).ToStringTicksToPeriod());
            return text.NullOrEmpty() ? line : text + "\n" + line;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref hatchTick, "frontierRaidsHatchTick", -1);
        }
    }

    // 게임의 군락 방어 AI는 일반 군락(ThingDefOf.Hive)만 찾습니다. 일반 군락이 없으면 붉은 군락을 지키게 합니다.
    [HarmonyPatch(typeof(LordToil_HiveRelated), "FindClosestHive")]
    public static class Patch_LordToil_HiveRelated_FindClosestHive
    {
        public static void Postfix(Pawn pawn, ref Hive __result)
        {
            if (__result != null || pawn == null || !pawn.Spawned)
            {
                return;
            }

            ThingDef hiveDef = DefDatabase<ThingDef>.GetNamedSilentFail(QueenHive.HiveDefName);
            if (hiveDef != null)
            {
                __result = pawn.Map.listerThings.ThingsOfDef(hiveDef)
                    .FirstOrDefault(t => t.Position.InHorDistOf(pawn.Position, 30f) && pawn.CanReach(t, PathEndMode.Touch, Danger.Deadly)) as Hive;
            }
        }
    }
}
