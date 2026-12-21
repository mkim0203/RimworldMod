using System.Linq;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace FrontierRaids
{
    // 습격 폰 몸 중앙에 아이콘을 그립니다.
    // - 습격 2, 3: 전문가 세력 폰 중 이념 역할이 있는 폰 → 역할 아이콘(기본 게임 Precept_Role.DrawIcon과 같은 precept.Icon, ideo.Color).
    // - 습격 4: 플레이어 적대 폰 중 '모조생명 먼지 방출'(ReleaseDeadlifeDust) 능력이 있는 폰 → 그 능력 아이콘(AbilityDef.uiIcon, 흰색).
    public static class SpecialistIconDrawer
    {
        private const string SpecialistFactionDefName = "FrontierRaids_SpecialistBand";
        private const string DeadlifeAbilityDefName = "ReleaseDeadlifeDust";
        private const float IconSize = 0.6f;

        private static readonly Dictionary<(Texture2D, Color), Material> Materials = new Dictionary<(Texture2D, Color), Material>();
        private static AbilityDef deadlifeAbility;
        private static bool deadlifeAbilityResolved;

        public static void TryDraw(Pawn pawn)
        {
            if (pawn.Faction == null || pawn.Dead)
            {
                return;
            }

            if (ModsConfig.IdeologyActive && pawn.Faction.def.defName == SpecialistFactionDefName)
            {
                Ideo ideo = pawn.Ideo;
                Texture2D roleIcon = ideo?.GetRole(pawn)?.Icon;
                if (roleIcon != null)
                {
                    Draw(pawn, roleIcon, ideo.Color);
                    return;
                }
            }

            // 2026-12-21: 습격 2, 3이 기존 적대 세력으로도 오므로, 적대 폰 중 전문가 역할이 있거나
            // 습격이 직접 준 전문가 능력(이념에 역할이 없을 때)이 있는 폰에도 역할 아이콘을 그립니다.
            if (ModsConfig.IdeologyActive && pawn.HostileTo(Faction.OfPlayer) && TryDrawSpecialist(pawn))
            {
                return;
            }

            // 2026-12-21 사용자 결정(습격 12): 급속 재생(RapidRegeneration)을 가진 적대 폰 → Anomaly '부자연적 치유' 능력 아이콘을 파란색으로.
            if (ModsConfig.AnomalyActive && pawn.HostileTo(Faction.OfPlayer) && TryDrawRegeneration(pawn))
            {
                return;
            }

            if (ModsConfig.AnomalyActive && pawn.abilities != null && pawn.HostileTo(Faction.OfPlayer))
            {
                AbilityDef ability = DeadlifeAbility;
                if (ability?.uiIcon != null && pawn.abilities.GetAbility(ability, true) != null)
                {
                    Draw(pawn, ability.uiIcon, Color.white);
                }
            }
        }

        private static readonly (string role, string ability)[] SpecialistKinds =
        {
            ("IdeoRole_ShootingSpecialist", "MarksmanCommand"),
            ("IdeoRole_MeleeSpecialist", "BerserkTrance")
        };

        private static bool TryDrawSpecialist(Pawn pawn)
        {
            Precept_Role role = pawn.Ideo?.GetRole(pawn);
            foreach ((string roleName, string abilityName) in SpecialistKinds)
            {
                if (role != null && role.def.defName == roleName && role.Icon != null)
                {
                    Draw(pawn, role.Icon, pawn.Ideo.Color);
                    return true;
                }

                // 역할 없이 능력만 받은 폰(abilities 목록은 직접 받은 능력만 담음): 역할 Def의 아이콘을 흰색으로.
                if (pawn.abilities?.abilities != null && pawn.abilities.abilities.Any(a => a.def.defName == abilityName))
                {
                    Texture2D icon = DefDatabase<PreceptDef>.GetNamedSilentFail(roleName)?.Icon;
                    if (icon != null)
                    {
                        Draw(pawn, icon, Color.white);
                        return true;
                    }
                }
            }

            return false;
        }

        private const string RegenerationHediffDefName = "RapidRegeneration";
        private const string RegenerationIconPath = "UI/Abilities/UnnaturalHealing";
        private static readonly Color RegenerationIconColor = new Color(0.45f, 0.85f, 1f); // 하늘색(2026-12-21 사용자 결정, 파란색에서 변경)
        private static HediffDef regenerationHediff;
        private static Texture2D regenerationIcon;
        private static bool regenerationResolved;

        private static bool TryDrawRegeneration(Pawn pawn)
        {
            if (!regenerationResolved)
            {
                regenerationHediff = DefDatabase<HediffDef>.GetNamedSilentFail(RegenerationHediffDefName);
                regenerationIcon = ContentFinder<Texture2D>.Get(RegenerationIconPath, false);
                regenerationResolved = true;
            }

            if (regenerationHediff == null || regenerationIcon == null
                || pawn.health?.hediffSet?.GetFirstHediffOfDef(regenerationHediff) == null)
            {
                return false;
            }

            Draw(pawn, regenerationIcon, RegenerationIconColor);
            return true;
        }

        private static AbilityDef DeadlifeAbility
        {
            get
            {
                if (!deadlifeAbilityResolved)
                {
                    deadlifeAbility = DefDatabase<AbilityDef>.GetNamedSilentFail(DeadlifeAbilityDefName);
                    deadlifeAbilityResolved = true;
                }

                return deadlifeAbility;
            }
        }

        private static void Draw(Pawn pawn, Texture2D icon, Color color)
        {
            if (!Materials.TryGetValue((icon, color), out Material mat))
            {
                mat = MaterialPool.MatFrom(icon, ShaderDatabase.Transparent, color);
                Materials[(icon, color)] = mat;
            }

            Vector3 pos = pawn.DrawPos;
            pos.y = AltitudeLayer.MetaOverlays.AltitudeFor();
            Matrix4x4 matrix = Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(IconSize, 1f, IconSize));
            Graphics.DrawMesh(MeshPool.plane10, matrix, mat, 0);
        }
    }
}
