using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace SquadOrders
{
    [StaticConstructorOnStartup]
    public static class SquadOrdersStartup
    {
        static SquadOrdersStartup()
        {
            new Harmony("mhkim.squadorders").PatchAll(Assembly.GetExecutingAssembly());
        }
    }

    public class SquadOrdersSettings : ModSettings
    {
        private const float DefaultDrugIconSize = 0.6f;

        public bool useHomeArea = true;
        public bool drugIcons = true;
        public bool drugIconsDraftedOnly;
        public float drugIconSize = DefaultDrugIconSize; // 지도 한 칸에 대한 비율

        public void Reset()
        {
            useHomeArea = true;
            drugIcons = true;
            drugIconsDraftedOnly = false;
            drugIconSize = DefaultDrugIconSize;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref useHomeArea, "useHomeArea", true);
            Scribe_Values.Look(ref drugIcons, "drugIcons", true);
            Scribe_Values.Look(ref drugIconsDraftedOnly, "drugIconsDraftedOnly", false);
            Scribe_Values.Look(ref drugIconSize, "drugIconSize", DefaultDrugIconSize);
        }
    }

    public class SquadOrdersMod : Mod
    {
        public static SquadOrdersSettings Settings;

        public SquadOrdersMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<SquadOrdersSettings>();
        }

        public override string SettingsCategory()
        {
            return Content.Name;
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);
            listing.CheckboxLabeled("SquadOrders_SettingHomeArea".Translate(), ref Settings.useHomeArea, "SquadOrders_SettingHomeAreaDesc".Translate());
            listing.GapLine();
            listing.CheckboxLabeled("SquadOrders_SettingDrugIcons".Translate(), ref Settings.drugIcons, "SquadOrders_SettingDrugIconsDesc".Translate());
            if (Settings.drugIcons)
            {
                listing.CheckboxLabeled("SquadOrders_SettingDrugIconsDraftedOnly".Translate(), ref Settings.drugIconsDraftedOnly);
                listing.Label("SquadOrders_SettingDrugIconSize".Translate(Mathf.RoundToInt(Settings.drugIconSize * 100f)));
                Settings.drugIconSize = Mathf.RoundToInt(listing.Slider(Settings.drugIconSize, 0.3f, 1.5f) * 20f) / 20f;
            }

            listing.GapLine();
            if (listing.ButtonText("SquadOrders_SettingReset".Translate()))
            {
                Settings.Reset();
            }

            listing.End();
        }
    }
}