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

            if (ModsConfig.AnomalyActive && pawn.abilities != null && pawn.HostileTo(Faction.OfPlayer))
            {
                AbilityDef ability = DeadlifeAbility;
                if (ability?.uiIcon != null && pawn.abilities.GetAbility(ability, true) != null)
                {
                    Draw(pawn, ability.uiIcon, Color.white);
                }
            }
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
