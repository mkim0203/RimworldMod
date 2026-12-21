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
    }
}
