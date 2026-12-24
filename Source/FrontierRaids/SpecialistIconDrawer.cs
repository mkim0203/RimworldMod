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
    [StaticConstructorOnStartup] // 텍스처 필드가 있어 메인 스레드에서 초기화되도록(게임 경고 대응)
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
            if (pawn.Faction == null || pawn.Dead || FrontierRaidsMod.Settings?.showIcons == false)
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

            // 2026-12-24 사용자 결정(습격 22): 복제술사 → 복제 오벨리스크의 '복제' 명령 아이콘(흰색). 다른 아이콘보다 먼저 표시.
            if (ModsConfig.AnomalyActive && pawn.HostileTo(Faction.OfPlayer) && pawn.Map != null
                && FrontierRaidUtility.RaidComp(pawn.Map).IsMarkedDuplicator(pawn))
            {
                if (!duplicatorIconResolved)
                {
                    duplicatorIcon = ContentFinder<Texture2D>.Get(DuplicatorIconPath, false);
                    duplicatorIconResolved = true;
                }

                if (duplicatorIcon != null)
                {
                    Draw(pawn, duplicatorIcon, Color.white);
                    return;
                }
            }

            // 2026-12-21 사용자 결정(습격 12): 급속 재생(RapidRegeneration)을 가진 적대 폰 → Anomaly '부자연적 치유' 능력 아이콘을 파란색으로.
            if (ModsConfig.AnomalyActive && pawn.HostileTo(Faction.OfPlayer) && TryDrawRegeneration(pawn))
            {
                return;
            }

            // 2026-12-21 습격 16: 습격이 지정한 귀족 1명 → 명예(Royal favor) 아이콘을 금색으로.
            // 제국 전투원도 기본으로 칭호가 있어서, 칭호 유무가 아니라 습격이 표시한 폰만 봅니다(사용자 지적 수정).
            if (ModsConfig.RoyaltyActive && pawn.Faction.def.defName == IncidentWorker_RaidRebelNoble.RebelFactionDefName
                && pawn.Map != null && FrontierRaidUtility.RaidComp(pawn.Map).IsMarkedNoble(pawn))
            {
                if (!nobleIconResolved)
                {
                    nobleIcon = ContentFinder<Texture2D>.Get(NobleIconPath, false);
                    nobleIconResolved = true;
                }

                if (nobleIcon != null)
                {
                    Draw(pawn, nobleIcon, NobleIconColor);
                    return;
                }
            }

            // 2026-12-21 사용자 결정(습격 15): 메크링크를 가진 적대 폰 → 메크링크 아이템 아이콘(흰색).
            if (ModsConfig.BiotechActive && pawn.HostileTo(Faction.OfPlayer) && HediffDefOf.MechlinkImplant != null
                && pawn.health?.hediffSet != null && pawn.health.hediffSet.HasHediff(HediffDefOf.MechlinkImplant))
            {
                Texture2D mechlinkIcon = DefDatabase<ThingDef>.GetNamedSilentFail("Mechlink")?.uiIcon;
                if (mechlinkIcon != null && mechlinkIcon != BaseContent.BadTex)
                {
                    Draw(pawn, mechlinkIcon, Color.white);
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

        private const string NobleIconPath = "UI/Icons/RoyalFavor";
        private static readonly Color NobleIconColor = new Color(1f, 0.82f, 0.3f); // 금색
        private static Texture2D nobleIcon;
        private static bool nobleIconResolved;

        private const string DuplicatorIconPath = "UI/Commands/TriggerDuplicatorObelisk";
        private static Texture2D duplicatorIcon;
        private static bool duplicatorIconResolved;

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

        // 2026-12-21 사용자 결정: 아이콘 위치(머리 위·중앙·아래)와 배경 원(색·투명도)을 모드 설정에서 정함(모든 습격 공통).
        // 배경 원은 직접 만든 흰 원 텍스처를 설정 색으로 칠해 씁니다. 투명도 0이면 배경 없음.
        private const float TopOffsetZ = 0.95f;
        private const float BottomOffsetZ = -0.75f;
        private const float BackgroundSize = 0.85f;
        private const float OutlineWidth = 0.06f;
        private static Texture2D backgroundTex;
        private static bool backgroundResolved;

        private static void Draw(Pawn pawn, Texture2D icon, Color color)
        {
            FrontierRaidsSettings settings = FrontierRaidsMod.Settings;
            Vector3 pos = pawn.DrawPos;
            pos.y = AltitudeLayer.MetaOverlays.AltitudeFor();
            if (settings != null)
            {
                if (settings.iconPosition == IconPosition.Top)
                {
                    pos.z += TopOffsetZ;
                }
                else if (settings.iconPosition == IconPosition.Bottom)
                {
                    pos.z += BottomOffsetZ;
                }

                Color bgColor = settings.IconBackground;
                if (bgColor.a > 0.001f)
                {
                    if (!backgroundResolved)
                    {
                        backgroundTex = MakeCircleTexture(64);
                        backgroundResolved = true;
                    }

                    if (backgroundTex != null)
                    {
                        Matrix4x4 bg = Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(BackgroundSize, 1f, BackgroundSize));
                        Graphics.DrawMesh(MeshPool.plane10, bg, GetMaterial(backgroundTex, bgColor), 0);
                    }
                }
            }

            pos.y += 0.01f; // 배경 위에 그리기

            // 2026-12-21 사용자 결정: 외곽선. 아이콘을 외곽선 색으로 16방향으로 조금씩 밀어 그린 뒤 원래 아이콘을 위에 그립니다.
            if (settings != null && settings.iconOutline)
            {
                Material outline = GetMaterial(icon, settings.IconOutline);
                for (int i = 0; i < 16; i++)
                {
                    float angle = i * Mathf.PI / 8f;
                    Vector3 shifted = pos + new Vector3(Mathf.Cos(angle) * OutlineWidth, 0f, Mathf.Sin(angle) * OutlineWidth);
                    Matrix4x4 m = Matrix4x4.TRS(shifted, Quaternion.identity, new Vector3(IconSize, 1f, IconSize));
                    Graphics.DrawMesh(MeshPool.plane10, m, outline, 0);
                }

                pos.y += 0.01f;
            }
            Matrix4x4 matrix = Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(IconSize, 1f, IconSize));
            Graphics.DrawMesh(MeshPool.plane10, matrix, GetMaterial(icon, color), 0);
        }

        // 2026-12-21: 게임의 원 텍스처는 알파가 꽉 차 있어 투명도 100%에서 사각형으로 보였음 → 가장자리가 부드러운 흰 원을 직접 만듭니다.
        private static Texture2D MakeCircleTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float r = size / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r)) / r;
                    float a = Mathf.Clamp01((1f - d) / 0.08f); // 가장자리 8%만 부드럽게
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            tex.Apply();
            return tex;
        }

        private static Material GetMaterial(Texture2D tex, Color color)
        {
            if (!Materials.TryGetValue((tex, color), out Material mat))
            {
                mat = MaterialPool.MatFrom(tex, ShaderDatabase.Transparent, color);
                Materials[(tex, color)] = mat;
            }

            return mat;
        }
    }
}
