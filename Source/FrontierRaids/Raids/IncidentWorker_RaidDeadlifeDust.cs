using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 4: 습격 폰의 5%(최소 1명, 최대 10명)를 같은 세력의 크립조이너 폰으로 바꿔치기합니다(인원·규모는 그대로).
    // 크립조이너는 '망자의 군주'의 모조먼지 방출 능력을 가지고, 주변에 시체가 3구 이상이면 씁니다(3초마다 확인). (Anomaly 필요)
    // 크립조이너 폰은 크립조이너 형태(외형·배경)만 쓰고, 합류 이벤트용 장단점(배신 등)은 붙이지 않습니다.
    public class IncidentWorker_RaidDeadlifeDust : IncidentWorker_FrontierRaid
    {
        private const float SelectFraction = 0.05f;
        private const int MaxSelected = 10;

        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate)
        {
            return base.FactionCanBeGroupSource(f, parms, desperate) && f.def.humanlikeFaction;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Patch_PawnGroupMakerUtility_GeneratePawns.SetSwap(SelectFraction, MaxSelected, MakeCreepjoiner);
            try
            {
                return base.TryExecuteWorker(parms);
            }
            finally
            {
                Patch_PawnGroupMakerUtility_GeneratePawns.ClearSwap();
            }
        }

        // 원래 습격자 대신 같은 세력의 크립조이너 폰(형태는 CanOccurRandomly, Weight 가중)을 만듭니다.
        private static Pawn MakeCreepjoiner(Pawn original, Faction faction)
        {
            List<CreepJoinerFormKindDef> forms = DefDatabase<CreepJoinerFormKindDef>.AllDefs.Where(f => f.CanOccurRandomly).ToList();
            if (forms.Count == 0)
            {
                return null;
            }

            Pawn creepjoiner = PawnGenerator.GeneratePawn(forms.RandomElementByWeight(f => f.Weight), faction, null);
            CreepjoinerRaiderUtility.Prepare(creepjoiner);
            return creepjoiner;
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            Patch_PawnGroupMakerUtility_GeneratePawns.ClearSwap();

            AbilityDef abilityDef = DefDatabase<AbilityDef>.GetNamedSilentFail("ReleaseDeadlifeDust");
            if (abilityDef == null)
            {
                return;
            }

            List<Pawn> users = pawns.Where(p => !p.Dead && p.kindDef is CreepJoinerFormKindDef && p.abilities != null).ToList();
            if (users.Count == 0)
            {
                // 바꿔치기가 안 된 경우(전략이 폰을 따로 만드는 등) 일반 습격자에게 능력을 줍니다.
                int count = FrontierRaidUtility.CountByFraction(pawns.Count, SelectFraction, MaxSelected);
                users = pawns.Where(p => !p.Dead && p.RaceProps.Humanlike && p.abilities != null).InRandomOrder().Take(count).ToList();
            }

            foreach (Pawn pawn in users)
            {
                if (pawn.abilities.GetAbility(abilityDef, true) == null)
                {
                    pawn.abilities.GainAbility(abilityDef);
                    GameComponent_RaidEffects.Record(pawn, RaidEffectKind.Ability, abilityDef);
                }

                FrontierRaidUtility.RaidComp(map).AddTask(new RaidPawnTask_DeadlifeDust
                {
                    pawn = pawn,
                    abilityDef = abilityDef
                });
            }
        }
    }
}
