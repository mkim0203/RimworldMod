using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 폰이 조건을 만족하면 능력(예: 사수 감독, 광폭화)을 자기 자신에게 바로 사용합니다.
    // AI에게 능력 사용 작업을 시키면 무시될 수 있어(습격 5 테스트 결과 참고) Ability.Activate를 직접 부릅니다.
    public class RaidPawnTask_UseAbility : FrontierRaidPawnTask
    {
        public AbilityDef abilityDef;
        public int delayAfterArrivalTicks;
        public bool waitUntilCombat;
        private int arrivedTick = -1;

        public override bool TickTask(Map map)
        {
            if (pawn.Dead)
            {
                return true;
            }

            if (!pawn.Spawned || pawn.Map != map)
            {
                return TicksSinceCreated > GenDate.TicksPerHour * 6;
            }

            if (pawn.Downed || !pawn.IsHashIntervalTick(15))
            {
                return false;
            }

            int now = Find.TickManager.TicksGame;
            if (arrivedTick < 0)
            {
                arrivedTick = now;
            }

            if (now - arrivedTick < delayAfterArrivalTicks)
            {
                return false;
            }

            if (waitUntilCombat && !InCombat(now))
            {
                // 전투가 시작되지 않았으면 기다립니다. 하루가 지나도 전투가 없으면 포기합니다.
                return now - arrivedTick > GenDate.TicksPerDay;
            }

            Ability ability = pawn.abilities?.GetAbility(abilityDef, true);
            if (ability == null)
            {
                pawn.abilities?.GainAbility(abilityDef);
                ability = pawn.abilities?.GetAbility(abilityDef, true);
            }

            if (ability == null)
            {
                Log.Warning("[FrontierRaids] " + pawn.LabelShort + " has no ability " + abilityDef.defName + ".");
                return true;
            }

            ability.Activate(new LocalTargetInfo(pawn), new LocalTargetInfo(pawn));
            return true;
        }

        // 최근 2초 안에 공격당했거나 공격했으면, 또는 노리는 적이 12칸 안에 있으면 전투 시작으로 봅니다.
        private bool InCombat(int now)
        {
            const int window = 120;
            const float engageRange = 12f;
            Thing enemy = pawn.mindState.enemyTarget;
            return now - pawn.mindState.lastHarmTick < window
                || now - pawn.mindState.lastAttackTargetTick < window
                || (enemy != null && enemy.Spawned && enemy.Map == pawn.Map && pawn.Position.InHorDistOf(enemy.Position, engageRange));
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref abilityDef, "abilityDef");
            Scribe_Values.Look(ref delayAfterArrivalTicks, "delayAfterArrivalTicks");
            Scribe_Values.Look(ref waitUntilCombat, "waitUntilCombat");
            Scribe_Values.Look(ref arrivedTick, "arrivedTick", -1);
        }
    }
}
