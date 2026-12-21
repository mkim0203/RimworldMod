using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 15: 메카니터를 잃고 폭주한 메카에 게임의 '통제 불능 메카' 효과(EffecterDef MechUncontrolled,
    // 몸 윤곽이 붉게 깜빡이는 효과)를 붙입니다. 2026-12-21 사용자 결정. 폭주가 풀리거나 죽으면 끝납니다.
    // 이 작업의 pawn은 메카입니다. 이펙터는 저장하지 않고, 불러온 뒤 다시 만듭니다.
    public class RaidPawnTask_MechUncontrolledEffect : FrontierRaidPawnTask
    {
        private const string EffecterDefName = "MechUncontrolled";
        private Effecter effecter;

        public override bool TickTask(Map map)
        {
            if (pawn.Dead || !pawn.Spawned || pawn.Map != map || !pawn.InMentalState)
            {
                return true;
            }

            if (effecter == null)
            {
                EffecterDef def = DefDatabase<EffecterDef>.GetNamedSilentFail(EffecterDefName);
                if (def == null)
                {
                    return true;
                }

                effecter = def.Spawn();
                effecter.Trigger(pawn, pawn);
            }

            effecter.EffectTick(pawn, pawn);
            return false;
        }

        public override void Finish()
        {
            effecter?.Cleanup();
            effecter = null;
        }
    }
}
