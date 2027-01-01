using LudeonTK;
using RimWorld;
using Verse;

namespace UntilIReturn
{
    // 개발자 모드 메뉴. 이름에는 내용을 드러내지 않습니다.
    public static class DebugActions_UntilIReturn
    {
        [DebugAction("Until I Return", "Start now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void StartNow()
        {
            if (!Story.Current.StartNow())
            {
                Messages.Message("UntilIReturn_StartFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        [DebugAction("Until I Return", "Skip waiting time", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void SkipWait()
        {
            Story.Current.SkipWait();
        }
    }
}
