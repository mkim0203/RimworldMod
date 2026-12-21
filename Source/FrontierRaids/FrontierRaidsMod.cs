using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace FrontierRaids
{
    [StaticConstructorOnStartup]
    public static class FrontierRaidsStartup
    {
        static FrontierRaidsStartup()
        {
            new Harmony("mhkim.frontierraids").PatchAll(Assembly.GetExecutingAssembly());
        }
    }

    public class FrontierRaidsMod : Mod
    {
        public static FrontierRaidsSettings Settings;

        public FrontierRaidsMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<FrontierRaidsSettings>();
        }

        public override string SettingsCategory()
        {
            return Content.Name;
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);
            listing.Label("FrontierRaids_SettingsDesc1".Translate());
            listing.Label("FrontierRaids_SettingsDesc2".Translate());
            listing.GapLine();
            DoIconSettings(listing);
            // 2026-12-21 사용자 결정: 도망간 습격자의 특수 효과 유지(기본 켬).
            listing.CheckboxLabeled("FrontierRaids_KeepFledRaiderEffects".Translate(), ref Settings.keepFledRaiderEffects,
                "FrontierRaids_KeepFledRaiderEffectsDesc".Translate());
            listing.GapLine();
            float headerHeight = listing.CurHeight;
            listing.End();

            // 2026-12-21 사용자 요청: 습격이 많아 목록이 잘리므로, 위 설명·아이콘 설정은 고정하고 습격 목록만 스크롤합니다.
            List<IncidentDef> raids = FrontierRaidUtility.AllRaidDefs().ToList();
            Rect outRect = new Rect(inRect.x, inRect.y + headerHeight, inRect.width, inRect.height - headerHeight);
            Rect viewRect = new Rect(0f, 0f, outRect.width - 16f, raids.Count * (RaidRowHeight + 4f) + 4f);
            Widgets.BeginScrollView(outRect, ref raidScrollPosition, viewRect);
            listing = new Listing_Standard();
            listing.Begin(viewRect);

            foreach (IncidentDef def in raids)
            {
                FrontierRaidExtension ext = def.GetModExtension<FrontierRaidExtension>();
                bool modsActive = FrontierRaidUtility.RequiredModsActive(def);
                string label = ext.raidNumber + ". " + def.LabelCap;
                if (!modsActive)
                {
                    label += "FrontierRaids_DlcRequired".Translate(FrontierRaidUtility.MissingModsLabel(def));
                }

                Rect row = listing.GetRect(RaidRowHeight);
                Rect checkRect = new Rect(row.x, row.y, row.width * 0.62f, row.height);
                Rect iconArea = new Rect(checkRect.xMax + 8f, row.y, row.width * 0.1f, row.height);
                Rect buttonRect = new Rect(row.xMax - row.width * 0.25f, row.y, row.width * 0.25f, row.height);
                DrawDlcIcons(iconArea, ext);

                bool enabled = Settings.IsEnabled(def);
                bool before = enabled;
                Widgets.CheckboxLabeled(checkRect, label, ref enabled, !modsActive);
                if (modsActive && enabled != before)
                {
                    Settings.SetEnabled(def, enabled);
                }

                if (!def.description.NullOrEmpty())
                {
                    TooltipHandler.TipRegion(checkRect, def.description);
                }

                // 꺼진 습격(또는 게임 밖)은 버튼을 흐리게 그리고 클릭도 막습니다.
                bool canFire = FrontierRaidUtility.CanFireManually(def);
                if (!canFire)
                {
                    GUI.color = DisabledColor;
                }

                bool clicked = Widgets.ButtonText(buttonRect, "FrontierRaids_FireNow".Translate(), true, canFire, canFire ? Color.white : Color.gray, canFire);
                GUI.color = Color.white;
                if (clicked && canFire)
                {
                    FrontierRaidUtility.FireNow(def);
                }

                listing.Gap(4f);
            }

            listing.End();
            Widgets.EndScrollView();
        }

        private const float RaidRowHeight = 30f;
        private static Vector2 raidScrollPosition;

        // 2026-12-21 사용자 결정: 습격 폰 아이콘의 위치, 배경색, 배경 투명도(모든 습격 공통).
        private static void DoIconSettings(Listing_Standard listing)
        {
            Rect row = listing.GetRect(30f);
            float third = row.width / 3f;

            Rect posRect = new Rect(row.x, row.y, third - 8f, row.height);
            string posLabel = "FrontierRaids_IconPosition".Translate() + ": " + ("FrontierRaids_IconPosition_" + Settings.iconPosition).Translate();
            if (Widgets.ButtonText(posRect, posLabel))
            {
                List<FloatMenuOption> options = new List<FloatMenuOption>();
                foreach (IconPosition position in System.Enum.GetValues(typeof(IconPosition)))
                {
                    IconPosition chosen = position;
                    options.Add(new FloatMenuOption(("FrontierRaids_IconPosition_" + chosen).Translate(), () => Settings.iconPosition = chosen));
                }

                Find.WindowStack.Add(new FloatMenu(options));
            }

            Rect colorRect = new Rect(row.x + third, row.y, third - 8f, row.height);
            int colorIndex = Mathf.Clamp(Settings.iconBackgroundColor, 0, FrontierRaidsSettings.IconBackgroundColors.Length - 1);
            string colorLabel = "FrontierRaids_IconBackground".Translate() + ": "
                + ("FrontierRaids_IconColor_" + FrontierRaidsSettings.IconBackgroundColors[colorIndex].key).Translate();
            if (Widgets.ButtonText(colorRect, colorLabel))
            {
                List<FloatMenuOption> options = new List<FloatMenuOption>();
                for (int i = 0; i < FrontierRaidsSettings.IconBackgroundColors.Length; i++)
                {
                    int chosen = i;
                    options.Add(new FloatMenuOption(("FrontierRaids_IconColor_" + FrontierRaidsSettings.IconBackgroundColors[i].key).Translate(),
                        () => Settings.iconBackgroundColor = chosen));
                }

                Find.WindowStack.Add(new FloatMenu(options));
            }

            Rect alphaRect = new Rect(row.x + third * 2f, row.y, third, row.height);
            string alphaLabel = "FrontierRaids_IconBackgroundAlpha".Translate() + ": " + Mathf.RoundToInt(Settings.iconBackgroundAlpha * 100f) + "%";
            float alpha = Widgets.HorizontalSlider(alphaRect, Settings.iconBackgroundAlpha, 0f, 1f, true, alphaLabel);
            Settings.iconBackgroundAlpha = Mathf.Round(alpha * 20f) / 20f; // 5% 단위

            // 2026-12-21 사용자 결정: 아이콘 외곽선 켜기/끄기와 색.
            Rect row2 = listing.GetRect(30f);
            Rect outlineCheck = new Rect(row2.x, row2.y, third - 8f, row2.height);
            Widgets.CheckboxLabeled(outlineCheck, "FrontierRaids_IconOutline".Translate(), ref Settings.iconOutline);

            Rect outlineColorRect = new Rect(row2.x + third, row2.y, third - 8f, row2.height);
            int outlineIndex = Mathf.Clamp(Settings.iconOutlineColor, 0, FrontierRaidsSettings.IconBackgroundColors.Length - 1);
            string outlineLabel = "FrontierRaids_IconOutlineColor".Translate() + ": "
                + ("FrontierRaids_IconColor_" + FrontierRaidsSettings.IconBackgroundColors[outlineIndex].key).Translate();
            if (Widgets.ButtonText(outlineColorRect, outlineLabel, true, true, Settings.iconOutline))
            {
                List<FloatMenuOption> options = new List<FloatMenuOption>();
                for (int i = 0; i < FrontierRaidsSettings.IconBackgroundColors.Length; i++)
                {
                    int chosen = i;
                    options.Add(new FloatMenuOption(("FrontierRaids_IconColor_" + FrontierRaidsSettings.IconBackgroundColors[i].key).Translate(),
                        () => Settings.iconOutlineColor = chosen));
                }

                Find.WindowStack.Add(new FloatMenu(options));
            }

            // 2026-12-21 사용자 결정: 습격 폰 아이콘 전체 켜기/끄기.
            Rect showRect = new Rect(row2.x + third * 2f, row2.y, third, row2.height);
            Widgets.CheckboxLabeled(showRect, "FrontierRaids_ShowIcons".Translate(), ref Settings.showIcons);
        }

        private static readonly Color DisabledColor = new Color(1f, 1f, 1f, 0.35f);
        private const float DlcIconSize = 24f;

        // 습격에 필요한 DLC 아이콘(게임의 확장팩 아이콘). DLC가 꺼져 있으면 흐리게, 마우스를 올리면 DLC 이름을 보여 줍니다.
        private static void DrawDlcIcons(Rect area, FrontierRaidExtension ext)
        {
            if (ext?.requiredPackageIds == null)
            {
                return;
            }

            float x = area.x;
            foreach (string packageId in ext.requiredPackageIds)
            {
                ExpansionDef expansion = ModLister.AllExpansions.FirstOrDefault(e =>
                    string.Equals(e.linkedMod, packageId, System.StringComparison.OrdinalIgnoreCase));
                Texture2D icon = expansion?.Icon;
                if (icon == null)
                {
                    continue;
                }

                Rect iconRect = new Rect(x, area.y + (area.height - DlcIconSize) / 2f, DlcIconSize, DlcIconSize);
                bool active = ModsConfig.IsActive(packageId);
                GUI.color = active ? Color.white : DisabledColor;
                GUI.DrawTexture(iconRect, icon);
                GUI.color = Color.white;
                TooltipHandler.TipRegion(iconRect, expansion.LabelCap + (active ? "" : "FrontierRaids_Off".Translate().ToString()));
                x += DlcIconSize + 4f;
            }
        }
    }
}
