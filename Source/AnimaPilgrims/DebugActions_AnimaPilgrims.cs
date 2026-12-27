using System.Linq;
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

        // 와 있는 순례자가 5번째 이야기의 마지막 의식을 바로 시작합니다.
        [DebugAction("Anima Pilgrims", "Pilgrim finale: start now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void FinaleNow()
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobsOn(Find.CurrentMap).FirstOrDefault();
            if (camp == null || !camp.StartFinaleNow())
            {
                Messages.Message("AnimaPilgrims_FinaleNowFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        // 영혼나무의 예고부터 시작합니다. 의식은 2시간 30분 뒤, 해적은 3시간 뒤입니다.
        [DebugAction("Anima Pilgrims", "Pilgrim finale: warn now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void OmenNow()
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobsOn(Find.CurrentMap).FirstOrDefault();
            if (camp == null || !camp.StartOmenNow())
            {
                Messages.Message("AnimaPilgrims_FinaleOmenFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        // 와 있는 순례자에게 쫓아온 해적을 바로 보냅니다.
        [DebugAction("Anima Pilgrims", "Pilgrim hunters: arrive now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void HuntersNow()
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobsOn(Find.CurrentMap).FirstOrDefault();
            if (camp == null || !PilgrimHunters.TryArrive(camp))
            {
                Messages.Message("AnimaPilgrims_HuntersFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }
    }
}