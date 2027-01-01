using System.Linq;
using LudeonTK;
using RimWorld;
using Verse;

namespace NomadVillage
{
    // 개발자 모드 '디버그 작업' 메뉴의 Nomad Village 항목.
    public static class DebugActions_NomadVillage
    {
        [DebugAction("Nomad Village", "Nomads: ask to settle", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void RequestNow()
        {
            NomadArrival.RequestWithMessage(Find.CurrentMap, true);
        }

        // 허락을 묻지 않고 바로 도착합니다.
        [DebugAction("Nomad Village", "Nomads: arrive now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void ArriveNow()
        {
            if (!NomadArrival.TryArrive(Find.CurrentMap, true))
            {
                Messages.Message("NomadVillage_RequestFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }

        // 머무는 기간을 끝내고 짐을 싸게 합니다.
        [DebugAction("Nomad Village", "Nomads: pack up now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void LeaveNow()
        {
            LordJob_NomadVillage camp = NomadUtility.JobsOn(Find.CurrentMap).FirstOrDefault();
            if (camp == null || !camp.LeaveNow())
            {
                Messages.Message("NomadVillage_LeaveNowFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }
    }
}
