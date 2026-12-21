using System.Collections.Generic;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 15: 메카니터(pawn)와 데려온 메카를 짝지어 기억합니다.
    // 2026-12-21 사용자 결정: 메카니터가 죽으면 연결이 끊겨, 살아 있는 메카가 피아 구분 없이 공격하는 폭주 상태
    // (게임의 메카 폭주 BerserkMechanoid, '공격성 판단 교란')가 됩니다. 게임 규칙상 적 메카니터에게는 실제 지휘 연결이 없어서
    // 모드가 짝을 따로 저장합니다(세이브에 저장됨). 메카니터가 죽으면 시체의 메크링크도 제거합니다.
    public class RaidPawnTask_MechanitorLink : FrontierRaidPawnTask
    {
        public List<Pawn> mechs = new List<Pawn>();

        // 2026-12-21 게임 테스트: 죽은 폰은 Destroyed가 되어 맵 컴포넌트가 이 작업을 바로 지워 메크링크 제거·폭주가 안 됨 → 죽은 뒤에도 실행.
        public override bool RunAfterDeath => true;

        // 메카가 모두 죽어도 메크링크 제거를 위해 메카니터가 죽거나 떠날 때까지 유지합니다.
        public override bool TickTask(Map map)
        {
            if (!(pawn?.IsHashIntervalTick(30) ?? true))
            {
                return false;
            }

            mechs.RemoveAll(m => m == null || m.Dead || m.Destroyed);

            if (pawn == null || pawn.Dead)
            {
                // 2026-12-21 사용자 결정: 죽는 순간 시체에서 메크링크를 없애 추출하지 못하게 합니다(산성화 장치는 이식물을 남김).
                Hediff mechlink = pawn?.health?.hediffSet?.GetFirstHediffOfDef(HediffDefOf.MechlinkImplant);
                if (mechlink != null)
                {
                    pawn.health.RemoveHediff(mechlink);
                }

                List<Pawn> berserk = new List<Pawn>();
                foreach (Pawn mech in mechs)
                {
                    if (mech.Spawned && mech.Map == map && !mech.Downed && !mech.InMentalState
                        && (mech.mindState?.mentalStateHandler?.TryStartMentalState(MentalStateDefOf.BerserkMechanoid, null, true) ?? false))
                    {
                        berserk.Add(mech);

                        // 2026-12-21 사용자 결정: 게임의 '통제 불능 메카' 붉은 깜빡임 효과.
                        FrontierRaidUtility.RaidComp(map).AddTask(new RaidPawnTask_MechUncontrolledEffect { pawn = mech });
                    }
                }

                // 2026-12-21 사용자 결정: 화면 상단 메시지.
                if (berserk.Count > 0)
                {
                    string name = pawn?.LabelShort ?? "";
                    Messages.Message("FrontierRaids_MechsBerserk".Translate(name, berserk.Count), new LookTargets(berserk),
                        MessageTypeDefOf.ThreatSmall, false);
                }

                return true;
            }

            // 메카니터가 살아서 맵을 떠났고 오래 지났으면 기억을 버립니다.
            return !pawn.Spawned && TicksSinceCreated > GenDate.TicksPerDay * 2;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref mechs, "mechs", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && mechs == null)
            {
                mechs = new List<Pawn>();
            }
        }
    }
}
