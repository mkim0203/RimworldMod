using LudeonTK;
using RimWorld;
using Verse;

namespace AnimaPilgrims
{
    // 개발자 모드 '디버그 작업' 메뉴의 Anima Pilgrims 항목.
    public static class DebugActions_AnimaPilgrims
    {
        [DebugAction("Anima Pilgrims", "Pilgrim visit: fire now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void VisitNow()
        {
            PilgrimUtility.TryFireWithMessage(Find.CurrentMap);
        }
    }
}