using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 2, 3 공통: 기존 적대 세력 중 하나(없으면 숨은 전용 세력)가 습격해 오고, 습격 폰의 5%(최소 1명, 최대 10명)를
    // 전문가로 만들고 옷을 선호색으로 염색한 뒤, 정해진 때에 전문가 능력을 사용하게 합니다. (Ideology 필요)
    // 2026-12-20 사용자 결정: 전문가 역할이 있는 이념을 가진 신규 1회성 세력으로 습격.
    //   → 세이브 안전을 위해 숨은 고정 세력 하나를 재사용하고, 습격마다 세력 이름을 새로 지어 1회성처럼 보이게 합니다.
    //   이 세력 전용 이념이라 사격·근접 전문가 역할이 없으면 넣어 둡니다(다른 세력의 이념은 건드리지 않음).
    public abstract class IncidentWorker_RaidSpecialist : IncidentWorker_FrontierRaid
    {
        private const float SelectFraction = 0.05f;
        private const int MaxSelected = 10;
        private const string SpecialistFactionDefName = "FrontierRaids_SpecialistBand";
        private static readonly string[] SpecialistRoleDefNames = { "IdeoRole_ShootingSpecialist", "IdeoRole_MeleeSpecialist" };

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            // 2026-12-21 사용자 결정(습격 2, 3): 숨은 세력 대신 기존 적대 세력 중 하나를 랜덤으로 골라 보냄(서로 적대인 세력끼리면 싸움).
            //   이념은 고른 세력의 것을 따르고 그 이념은 건드리지 않음 [해석]. 맞는 세력이 없으면 기존 숨은 세력으로 대체.
            // 2026-12-21 엔딩 습격: 엔딩 동시 습격이 세력을 지정했으면 그 세력으로.
            Faction hostile = FrontierRaidUtility.forcedFaction ?? (UseRandomHostileFaction ? FindRandomHostileFaction(parms) : null);
            if (hostile != null)
            {
                parms.faction = hostile;
            }
            else
            {
                Faction band = GetOrCreateSpecialistFaction();
                if (band != null)
                {
                    RenameForThisRaid(band);
                    parms.faction = band;
                }
            }

            // 2026-12-20 사용자 요청: 전문가가 나올 수 없는 편성(습격 2는 근접 전용, 습격 3은 원거리 전용)은 뽑지 않음.
            Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker.requiredGroup = GroupFits;
            try
            {
                return base.TryExecuteWorker(parms);
            }
            finally
            {
                Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker.requiredGroup = null;
            }
        }

        protected abstract bool GroupFits(PawnGroupMaker group);

        // true면 기존 적대 세력 중 랜덤으로 습격, false면 숨은 전문가 세력(2026-12-21부터 습격 2, 3 모두 true).
        protected virtual bool UseRandomHostileFaction => true;

        // 플레이어와 적대인 인간형 세력 중, 이 습격에 맞는 전투 편성이 있고 현재 포인트로 최소 편성을 채울 수 있는 세력.
        private Faction FindRandomHostileFaction(IncidentParms parms)
        {
            FactionDef bandDef = DefDatabase<FactionDef>.GetNamedSilentFail(SpecialistFactionDefName);
            return FrontierRaidUtility.RandomHostileHumanlikeFaction(this, parms, GroupFits, bandDef);
        }

        private static Faction GetOrCreateSpecialistFaction()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(SpecialistFactionDefName);
            if (def == null)
            {
                return null;
            }

            Faction faction = Find.FactionManager.FirstFactionOfDef(def);
            if (faction == null)
            {
                faction = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def, default, true));
                Find.FactionManager.Add(faction);

                // 이 세력만 쓰는 새 이념을 만들어 주 이념으로 둡니다(다른 세력과 이념을 공유하지 않게).
                if (ModsConfig.IdeologyActive)
                {
                    Ideo ideo = IdeoGenerator.GenerateIdeo(new IdeoGenerationParms(def));
                    Find.IdeoManager.Add(ideo);
                    faction.ideos.SetPrimary(ideo);
                }
            }

            EnsureSpecialistRoles(faction);
            return faction;
        }

        private static void EnsureSpecialistRoles(Faction faction)
        {
            Ideo ideo = faction.ideos?.PrimaryIdeo;
            if (ideo == null)
            {
                return;
            }

            // 2026-12-22 사용자 결정: 전문가용 이념 이름을 고정합니다(번역 키). 이전 버전에서 만든 이념도 다음 습격 때 이 이름으로 바뀝니다.
            ideo.name = "FrontierRaids_SpecialistIdeoName".Translate();

            foreach (string defName in SpecialistRoleDefNames)
            {
                PreceptDef roleDef = DefDatabase<PreceptDef>.GetNamedSilentFail(defName);
                if (roleDef != null && ideo.GetPrecept(roleDef) == null)
                {
                    ideo.AddPrecept(PreceptMaker.MakePrecept(roleDef), true, faction.def, null);
                }
            }
        }

        private static void RenameForThisRaid(Faction faction)
        {
            if (faction.def.factionNameMaker == null)
            {
                return;
            }

            List<string> usedNames = Find.FactionManager.AllFactions.Select(f => f.Name).ToList();
            faction.Name = NameGenerator.GenerateName(faction.def.factionNameMaker, usedNames, false, null);
        }

        protected abstract string RoleDefName { get; }
        protected abstract string AbilityDefName { get; }
        protected abstract int DelayAfterArrivalTicks { get; }
        protected abstract bool WaitUntilCombat { get; }
        protected abstract bool IsCandidate(Pawn pawn);

        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate)
        {
            return base.FactionCanBeGroupSource(f, parms, desperate) && f.def.humanlikeFaction;
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            PreceptDef roleDef = DefDatabase<PreceptDef>.GetNamedSilentFail(RoleDefName);
            AbilityDef abilityDef = DefDatabase<AbilityDef>.GetNamedSilentFail(AbilityDefName);
            if (abilityDef == null)
            {
                return;
            }

            List<Pawn> candidates = pawns
                .Where(p => !p.Dead && p.RaceProps.Humanlike && p.abilities != null
                    && !p.WorkTagIsDisabled(WorkTags.Violent) && IsCandidate(p))
                .ToList();
            int count = FrontierRaidUtility.CountByFraction(pawns.Count, SelectFraction, MaxSelected);

            foreach (Pawn pawn in candidates.InRandomOrder().Take(count))
            {
                FixRoleSkill(pawn, roleDef);
                if (!TryAssignRole(pawn, roleDef))
                {
                    pawn.abilities.GainAbility(abilityDef);
                    GameComponent_RaidEffects.Record(pawn, RaidEffectKind.Ability, abilityDef);
                }
                else
                {
                    GameComponent_RaidEffects.Record(pawn, RaidEffectKind.Role, roleDef);
                }

                FrontierRaidUtility.DyeApparelFavoriteColor(pawn);
                FrontierRaidUtility.RaidComp(map).AddTask(new RaidPawnTask_UseAbility
                {
                    pawn = pawn,
                    abilityDef = abilityDef,
                    delayAfterArrivalTicks = DelayAfterArrivalTicks,
                    waitUntilCombat = WaitUntilCombat
                });
            }
        }

        private static bool TryAssignRole(Pawn pawn, PreceptDef roleDef)
        {
            if (roleDef == null || pawn.ideo == null)
            {
                return false;
            }

            // 세력의 소수 이념을 받은 폰은 역할이 있는 주 이념으로 옮깁니다.
            Ideo primary = pawn.Faction?.ideos?.PrimaryIdeo;
            if (primary != null && pawn.Ideo != primary && primary.GetPrecept(roleDef) != null)
            {
                pawn.ideo.SetIdeo(primary);
            }

            // 2026-12-22 사용자 결정: 이념에 역할이 없으면 이 폰만 숨은 전문가 세력의 이념(모드가 만들고 역할을 넣어 둔 것)으로 바꿉니다.
            //   습격 세력의 이념은 건드리지 않습니다. 역할 조건이 안 맞는 폰(어린이 등)은 바꾸지 않고 능력만 줍니다.
            if (pawn.Ideo != null && pawn.Ideo.GetPrecept(roleDef) == null)
            {
                Ideo specialistIdeo = GetOrCreateSpecialistFaction()?.ideos?.PrimaryIdeo;
                if (specialistIdeo?.GetPrecept(roleDef) is Precept_Role specialistRole && MeetsRequirementsExceptIdeo(pawn, specialistRole))
                {
                    Ideo original = pawn.Ideo;
                    pawn.ideo.SetIdeo(specialistIdeo);
                    GameComponent_RaidEffects.RecordIdeo(pawn, original);
                }
            }

            if (pawn.Ideo?.GetPrecept(roleDef) is Precept_Role role)
            {
                // 게임이 매 틱 역할 조건을 다시 검사해(Precept_RoleMulti.RecacheActivity) 못 채운 폰의 역할을 바로 회수합니다.
                // 기술은 FixRoleSkill에서 맞춰 두었고, 그래도 조건이 안 맞으면(어린이 등) 능력만 줍니다.
                if (role.RequirementsMet(pawn))
                {
                    role.Assign(pawn, false);
                    return true;
                }
            }

            return false;
        }

        // Precept_Role.RequirementsMet과 같은 검사에서 '같은 이념'(RoleRequirement_SameIdeo)만 뺍니다.
        // 이념을 바꾸기 전에 RequirementsMet을 쓰면 이 조건 때문에 항상 실패합니다(2026-12-22 저장 파일로 확인).
        private static bool MeetsRequirementsExceptIdeo(Pawn pawn, Precept_Role role)
        {
            if (!role.def.roleCanBeChild && !RoleRequirement_NotChild.Requirement.Met(pawn, role))
            {
                return false;
            }

            return role.def.roleRequirements == null
                || role.def.roleRequirements.All(r => r is RoleRequirement_SameIdeo || r.Met(pawn, role));
        }

        // 2026-12-22 사용자 결정: 전문가로 뽑힌 폰(이념에 역할이 없어 능력만 받는 폰 포함)의 역할 기술(격투/사격)을 역할 조건 레벨(6)로 고정합니다(더 높아도 6).
        private static void FixRoleSkill(Pawn pawn, PreceptDef roleDef)
        {
            if (pawn.skills == null || roleDef?.roleRequirements == null)
            {
                return;
            }

            foreach (SkillRequirement requirement in roleDef.roleRequirements.OfType<RoleRequirement_MinSkillAny>().SelectMany(r => r.skills))
            {
                SkillRecord skill = pawn.skills.GetSkill(requirement.skill);
                if (skill.TotallyDisabled)
                {
                    continue;
                }

                // Level은 유전자 적성이 더해진 값이라, 실제 값(levelInt)을 0부터 올려 표시 레벨을 맞춥니다.
                skill.levelInt = 0;
                skill.xpSinceLastLevel = 0f;
                while (skill.Level < requirement.minLevel && skill.levelInt < SkillRecord.MaxLevel)
                {
                    skill.levelInt++;
                }
            }
        }
    }

    // 습격 2: 사격 전문가. 등장 5초(300틱) 후 사수 감독 사용.
    public class IncidentWorker_RaidShootingSpecialist : IncidentWorker_RaidSpecialist
    {
        protected override string RoleDefName => "IdeoRole_ShootingSpecialist";
        protected override string AbilityDefName => "MarksmanCommand";
        protected override int DelayAfterArrivalTicks => 300;
        protected override bool WaitUntilCombat => false;

        // 원거리 무기를 드는 폰 종류가 있는 편성만(근접 전용 편성 제외).
        protected override bool GroupFits(PawnGroupMaker group) => Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker.HasRangedKind(group);

        protected override bool IsCandidate(Pawn pawn)
        {
            return pawn.equipment?.Primary != null && pawn.equipment.Primary.def.IsRangedWeapon
                && !pawn.WorkTagIsDisabled(WorkTags.Shooting);
        }
    }

    // 습격 3: 근접 전문가. 전투가 시작되면 광폭화 사용.
    public class IncidentWorker_RaidMeleeSpecialist : IncidentWorker_RaidSpecialist
    {
        protected override string RoleDefName => "IdeoRole_MeleeSpecialist";
        protected override string AbilityDefName => "BerserkTrance";
        protected override int DelayAfterArrivalTicks => 0;
        protected override bool WaitUntilCombat => true;

        // 근접 무기나 맨손인 폰 종류가 있는 편성만(원거리 전용 편성 제외).
        protected override bool GroupFits(PawnGroupMaker group) => Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker.HasMeleeKind(group);

        // 근접 무기를 들었거나 맨손인 폰. 근접 전문가 역할은 원거리 무기를 금지하기 때문입니다.
        protected override bool IsCandidate(Pawn pawn)
        {
            ThingWithComps primary = pawn.equipment?.Primary;
            return primary == null || primary.def.IsMeleeWeapon;
        }
    }
}
