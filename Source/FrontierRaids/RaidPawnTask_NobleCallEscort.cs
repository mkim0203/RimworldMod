using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace FrontierRaids
{
    // 습격 16: 반란 제국군 귀족(pawn)이 다치거나 도착 6시간이 지나면 한 번, 셔틀로 호위대를 부릅니다.
    // 셔틀은 귀족 근처에 내려 호위대를 내리고 떠납니다. 내린 호위대는 습격 무리(공격 로드)에 합류합니다.
    // 귀족이 부르기 전에 쓰러지거나 죽으면 호위대는 오지 않습니다.
    public class RaidPawnTask_NobleCallEscort : FrontierRaidPawnTask
    {
        private const int CallAfterTicks = GenDate.TicksPerHour * 6;
        private const int GiveUpAfterCallTicks = GenDate.TicksPerDay;
        private const float LandingRadius = 15f;

        public float escortPoints;
        private bool called;
        private int callTick;
        private List<Pawn> escorts = new List<Pawn>();

        public override bool RunAfterDeath => true; // 부른 뒤 귀족이 죽어도 호위대는 무리에 합류시킴

        public override bool TickTask(Map map)
        {
            if (!(pawn?.IsHashIntervalTick(60) ?? true))
            {
                return false;
            }

            if (!called)
            {
                if (pawn == null || pawn.Dead || pawn.Downed || !pawn.Spawned || pawn.Map != map)
                {
                    return true; // 부르기 전에 쓰러지거나 죽음 → 호위대 없음
                }

                // 정신 이상(정신 분열창의 광폭화 등) 중에는 부르지 않고, 풀린 뒤 조건을 다시 확인합니다(2026-12-24 사용자 보고).
                if (pawn.InMentalState)
                {
                    return false;
                }

                bool hurt = pawn.health.hediffSet.hediffs.Any(h => h is Hediff_Injury injury && !injury.IsPermanent()); // 오래된 흉터는 제외
                if (hurt || Find.TickManager.TicksGame - createdTick >= CallAfterTicks)
                {
                    CallEscort(map);
                }

                return false;
            }

            JoinArrivedEscorts(map);
            escorts.RemoveAll(e => e == null || e.Dead || e.Destroyed || (e.Spawned && e.GetLord() != null));
            return escorts.Count == 0 || Find.TickManager.TicksGame - callTick >= GiveUpAfterCallTicks;
        }

        private void CallEscort(Map map)
        {
            called = true;
            callTick = Find.TickManager.TicksGame;
            List<Pawn> generated = IncidentWorker_RaidRebelNoble.GenerateFighters(pawn.Faction, map.Tile, escortPoints);
            // 최소 인원(3명)이 안 되면 전투원을 하나씩 더 만들어 채웁니다.
            for (int attempt = 0; generated.Count < IncidentWorker_RaidRebelNoble.MinEscorts && attempt < 10; attempt++)
            {
                Pawn extra = IncidentWorker_RaidRebelNoble.GenerateSingleFighter(pawn.Faction, map.Tile);
                if (extra != null)
                {
                    generated.Add(extra);
                }
            }

            // 최대 인원을 넘는 호위병은 버립니다(2026-12-21 사용자 결정: 최대 20명).
            while (generated.Count > IncidentWorker_RaidRebelNoble.MaxEscorts)
            {
                Pawn extra = generated[generated.Count - 1];
                generated.RemoveAt(generated.Count - 1);
                Patch_PawnGroupMakerUtility_GeneratePawns.DiscardUnusedPawn(extra, generated);
            }

            if (generated.Count == 0)
            {
                return;
            }

            IntVec3 cell = FindLandingCell(map);
            if (!cell.IsValid)
            {
                return;
            }

            TransportShip ship = TransportShipMaker.MakeTransportShip(TransportShipDefOf.Ship_Shuttle, generated, null);
            ship.ArriveAt(cell, map.Parent);
            ship.AddJobs(ShipJobDefOf.Unload, ShipJobDefOf.FlyAway);
            escorts.AddRange(generated);

            Messages.Message("FrontierRaids_NobleCalledEscort".Translate(pawn.LabelShort, generated.Count),
                new LookTargets(pawn, new TargetInfo(cell, map)), MessageTypeDefOf.ThreatBig);
        }

        private IntVec3 FindLandingCell(Map map)
        {
            ThingDef shuttleDef = TransportShipDefOf.Ship_Shuttle.shipThing;
            foreach (IntVec3 c in GenRadial.RadialCellsAround(pawn.Position, LandingRadius, true).InRandomOrder())
            {
                if (c.InBounds(map) && RoyalTitlePermitWorker_CallShuttle.ShuttleCanLandHere(c, map, shuttleDef, null).Accepted)
                {
                    return c;
                }
            }

            return DropCellFinder.GetBestShuttleLandingSpot(map, pawn.Faction);
        }

        // 셔틀에서 내린 호위대를 습격 무리에 넣습니다. 무리가 없으면 새 공격 로드를 만듭니다.
        private void JoinArrivedEscorts(Map map)
        {
            List<Pawn> arrived = escorts.Where(e => e != null && e.Spawned && e.Map == map && !e.Dead && e.GetLord() == null).ToList();
            if (arrived.Count == 0)
            {
                return;
            }

            Lord lord = (pawn != null && !pawn.Dead ? pawn.GetLord() : null)
                ?? map.lordManager.lords.FirstOrDefault(l => l.faction == arrived[0].Faction && l.LordJob is LordJob_AssaultColony);
            if (lord == null)
            {
                LordMaker.MakeNewLord(arrived[0].Faction, new LordJob_AssaultColony(arrived[0].Faction), map, arrived);
                return;
            }

            foreach (Pawn escort in arrived)
            {
                lord.AddPawn(escort);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref escortPoints, "escortPoints");
            Scribe_Values.Look(ref called, "called");
            Scribe_Values.Look(ref callTick, "callTick");
            Scribe_Collections.Look(ref escorts, "escorts", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && escorts == null)
            {
                escorts = new List<Pawn>();
            }
        }
    }
}
