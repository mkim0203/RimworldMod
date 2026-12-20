using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 4: 모조먼지 방출 능력을 가진 습격 폰이 3초(180틱)마다 주변 시체 수를 세고,
    // 되살릴 수 있는 시체가 3구 이상이고 능력을 쓸 수 있으면 바로 방출합니다.
    // 능력 재사용 대기(하루)가 끝나면 다시 씁니다. 방출된 모조먼지는 사용자 세력의 망자를 만듭니다(게임 원본 동작).
    public class RaidPawnTask_DeadlifeDust : FrontierRaidPawnTask
    {
        private const int CheckInterval = 180;
        private const int MinCorpses = 3;
        private const float CorpseRadius = 4.9f;

        public AbilityDef abilityDef;
        private bool wasSpawned;

        public override bool TickTask(Map map)
        {
            if (pawn.Dead)
            {
                return true;
            }

            if (!pawn.Spawned || pawn.Map != map)
            {
                // 맵을 떠났으면 끝. 아직 도착 전이면 기다립니다.
                return wasSpawned || TicksSinceCreated > GenDate.TicksPerHour * 6;
            }

            wasSpawned = true;
            if (pawn.Downed || !pawn.IsHashIntervalTick(CheckInterval))
            {
                return false;
            }

            Ability ability = pawn.abilities?.GetAbility(abilityDef, true);
            if (ability == null || !ability.CanCast)
            {
                return false;
            }

            int corpses = GenRadial.RadialDistinctThingsAround(pawn.Position, map, CorpseRadius, true)
                .OfType<Corpse>()
                .Count(c => c.InnerPawn != null && c.GetRotStage() != RotStage.Dessicated);
            if (corpses >= MinCorpses)
            {
                ability.Activate(new LocalTargetInfo(pawn), new LocalTargetInfo(pawn));
            }

            return false;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref abilityDef, "abilityDef");
            Scribe_Values.Look(ref wasSpawned, "wasSpawned");
        }
    }
}
