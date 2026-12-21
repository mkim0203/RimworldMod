using System.Collections.Generic;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    public enum IconPosition
    {
        Top,
        Center,
        Bottom
    }

    public class FrontierRaidsSettings : ModSettings
    {
        // 사용자가 직접 바꾼 값만 저장합니다. 없으면 DLC 유무로 기본값을 정합니다.
        public Dictionary<string, bool> raidEnabled = new Dictionary<string, bool>();

        // 2026-12-21 사용자 결정: 습격 폰 아이콘 표시 설정(모든 습격 공통). 기본값은 머리 위 + 반투명 검은 원.
        public bool showIcons = true;
        public IconPosition iconPosition = IconPosition.Top;
        public int iconBackgroundColor; // IconBackgroundColors 번호(0 = 검정)
        public float iconBackgroundAlpha = 0.6f;
        public bool iconOutline = true;
        public int iconOutlineColor; // IconBackgroundColors 번호(0 = 검정)

        // 2026-12-21 사용자 결정: 도망간 습격자의 특수 효과 유지(기본 켬). 끄면 월드로 갈 때 모드 효과를 지움(GameComponent_RaidEffects).
        public bool keepFledRaiderEffects = true;

        public bool IsEnabled(IncidentDef def)
        {
            if (!FrontierRaidUtility.RequiredModsActive(def))
            {
                return false;
            }

            return !raidEnabled.TryGetValue(def.defName, out bool enabled) || enabled;
        }

        public void SetEnabled(IncidentDef def, bool enabled)
        {
            raidEnabled[def.defName] = enabled;
        }

        // 아이콘 배경색 선택지(번역 키 FrontierRaids_IconColor_<이름>).
        public static readonly (string key, UnityEngine.Color color)[] IconBackgroundColors =
        {
            ("Black", new UnityEngine.Color(0f, 0f, 0f)),
            ("Gray", new UnityEngine.Color(0.45f, 0.45f, 0.45f)),
            ("White", new UnityEngine.Color(1f, 1f, 1f)),
            ("Red", new UnityEngine.Color(0.75f, 0.1f, 0.1f)),
            ("Blue", new UnityEngine.Color(0.15f, 0.3f, 0.8f)),
            ("Green", new UnityEngine.Color(0.15f, 0.6f, 0.2f)),
            ("Yellow", new UnityEngine.Color(0.9f, 0.8f, 0.15f))
        };

        public UnityEngine.Color IconBackground
        {
            get
            {
                int index = UnityEngine.Mathf.Clamp(iconBackgroundColor, 0, IconBackgroundColors.Length - 1);
                UnityEngine.Color c = IconBackgroundColors[index].color;
                c.a = UnityEngine.Mathf.Clamp01(iconBackgroundAlpha);
                return c;
            }
        }

        public UnityEngine.Color IconOutline => IconBackgroundColors[UnityEngine.Mathf.Clamp(iconOutlineColor, 0, IconBackgroundColors.Length - 1)].color;

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref raidEnabled, "raidEnabled", LookMode.Value, LookMode.Value);
            Scribe_Values.Look(ref showIcons, "showIcons", true);
            Scribe_Values.Look(ref iconPosition, "iconPosition", IconPosition.Top);
            Scribe_Values.Look(ref iconBackgroundColor, "iconBackgroundColor", 0);
            Scribe_Values.Look(ref iconBackgroundAlpha, "iconBackgroundAlpha", 0.6f);
            Scribe_Values.Look(ref iconOutline, "iconOutline", true);
            Scribe_Values.Look(ref iconOutlineColor, "iconOutlineColor", 0);
            Scribe_Values.Look(ref keepFledRaiderEffects, "keepFledRaiderEffects", true);
            if (raidEnabled == null)
            {
                raidEnabled = new Dictionary<string, bool>();
            }
        }
    }
}
