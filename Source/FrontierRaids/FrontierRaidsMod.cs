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

            foreach (IncidentDef def in FrontierRaidUtility.AllRaidDefs())
            {
                FrontierRaidExtension ext = def.GetModExtension<FrontierRaidExtension>();
                bool modsActive = FrontierRaidUtility.RequiredModsActive(def);
                string label = ext.raidNumber + ". " + def.LabelCap;
                if (!modsActive)
                {
                    label += "FrontierRaids_DlcRequired".Translate(FrontierRaidUtility.MissingModsLabel(def));
                }

                Rect row = listing.GetRect(30f);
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
