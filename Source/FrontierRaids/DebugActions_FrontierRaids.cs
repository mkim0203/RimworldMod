using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 개발자 메뉴 "Frontier Raids" 묶음. 습격을 고르면 포인트 목록이 나오고, 고른 포인트로 현재 맵에 실행합니다
    // (기본 게임 "Execute raid with points"와 같은 포인트 목록). 테스트용이라 설정에서 꺼 둔 습격도 실행할 수 있고, DLC가 없는 습격만 뺍니다.
    public static class DebugActions_FrontierRaids
    {
        [DebugAction("Frontier Raids", "Execute frontier raid with points...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static List<DebugActionNode> ExecuteFrontierRaidWithPoints()
        {
            List<DebugActionNode> raids = new List<DebugActionNode>();
            foreach (IncidentDef def in FrontierRaidUtility.AllRaidDefs())
            {
                if (!FrontierRaidUtility.RequiredModsActive(def))
                {
                    continue;
                }

                int number = def.GetModExtension<FrontierRaidExtension>().raidNumber;
                string label = number + ". " + def.LabelCap + (FrontierRaidsMod.Settings.IsEnabled(def) ? "" : "FrontierRaids_Off".Translate().ToString());
                DebugActionNode raidNode = new DebugActionNode(label);
                IncidentDef localDef = def;
                foreach (float points in DebugActionsUtility.PointsOptions(true))
                {
                    float localPoints = points;
                    raidNode.AddChild(new DebugActionNode(points + " points", DebugActionType.Action,
                        () => FrontierRaidUtility.Execute(localDef, Find.CurrentMap, localPoints)));
                }

                raids.Add(raidNode);
            }

            return raids;
        }

        // 엔딩 습격 테스트: 엔딩을 진행하지 않고 바로 동시 습격(3개)을 현재 맵에 발생.
        [DebugAction("Frontier Raids", "Ending raid: fire now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void EndingRaidFireNow()
        {
            GameComponent_EndingRaid.FireEndingRaids(Find.CurrentMap);
        }

        // 엔딩 습격 테스트: 엔딩이 지금 시작된 것처럼 일정 등록(1일 뒤 경고, 7일 뒤 습격).
        [DebugAction("Frontier Raids", "Ending raid: schedule as if ending started", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void EndingRaidSchedule()
        {
            GameComponent_EndingRaid.Notify_EndingStarted("Debug_" + Find.TickManager.TicksGame, Find.CurrentMap);
        }

        // 세계 지도 연출 테스트: 습격 없이 '대규모 습격대' 표시 3개만 만들어 1, 2, 3시간 뒤 현재 맵에 도착시킴.
        [DebugAction("Frontier Raids", "Ending raid: world markers only (1h/2h/3h)", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void EndingRaidMarkersTest()
        {
            RimWorld.Planet.PlanetTile home = Find.CurrentMap.Tile;
            if (!WorldObject_EndingRaidMarker.TryFindStartTile(home, out RimWorld.Planet.PlanetTile start))
            {
                Messages.Message("No start tile found", RimWorld.MessageTypeDefOf.RejectInput, false);
                return;
            }

            int now = Find.TickManager.TicksGame;
            for (int i = 1; i <= 3; i++)
            {
                WorldObject_EndingRaidMarker.Spawn("DebugMarker_" + now, start, home, now + GenDate.TicksPerHour * i);
            }
        }
    }
}
