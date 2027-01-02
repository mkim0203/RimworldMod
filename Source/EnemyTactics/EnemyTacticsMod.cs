using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace EnemyTactics
{
    [StaticConstructorOnStartup]
    public static class EnemyTacticsStartup
    {
        static EnemyTacticsStartup()
        {
            new Harmony("mhkim.enemytactics").PatchAll(Assembly.GetExecutingAssembly());
        }
    }

    public class EnemyTacticsSettings : ModSettings
    {
        private const int DefaultSquadSize = 4;
        private const int DefaultMeleePerTarget = 2;
        private const int DefaultIntervalTicks = 120;

        public bool rangedEnabled = true;
        public int squadSize = DefaultSquadSize;
        public bool meleeEnabled = true;
        public int meleePerTarget = DefaultMeleePerTarget;
        public int intervalTicks = DefaultIntervalTicks; // 60틱 = 1초
        public bool holdEnabled = true;
        public bool kiteEnabled = true;
        public bool encircleEnabled = true;
        public bool showSquads = true;

        public void Reset()
        {
            rangedEnabled = true;
            squadSize = DefaultSquadSize;
            meleeEnabled = true;
            meleePerTarget = DefaultMeleePerTarget;
            intervalTicks = DefaultIntervalTicks;
            holdEnabled = true;
            kiteEnabled = true;
            encircleEnabled = true;
            showSquads = true;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref rangedEnabled, "rangedEnabled", true);
            Scribe_Values.Look(ref squadSize, "squadSize", DefaultSquadSize);
            Scribe_Values.Look(ref meleeEnabled, "meleeEnabled", true);
            Scribe_Values.Look(ref meleePerTarget, "meleePerTarget", DefaultMeleePerTarget);
            Scribe_Values.Look(ref intervalTicks, "intervalTicks", DefaultIntervalTicks);
            Scribe_Values.Look(ref holdEnabled, "holdEnabled", true);
            Scribe_Values.Look(ref kiteEnabled, "kiteEnabled", true);
            Scribe_Values.Look(ref encircleEnabled, "encircleEnabled", true);
            Scribe_Values.Look(ref showSquads, "showSquads", true);
        }
    }

    public class EnemyTacticsMod : Mod
    {
        public static EnemyTacticsSettings Settings;

        public EnemyTacticsMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<EnemyTacticsSettings>();
        }

        public override string SettingsCategory()
        {
            return Content.Name;
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);
            listing.CheckboxLabeled("EnemyTactics_SettingRanged".Translate(), ref Settings.rangedEnabled, "EnemyTactics_SettingRangedDesc".Translate());
            if (Settings.rangedEnabled)
            {
                listing.Label("EnemyTactics_SettingSquadSize".Translate(Settings.squadSize));
                Settings.squadSize = Mathf.RoundToInt(listing.Slider(Settings.squadSize, 2f, 8f));
                listing.CheckboxLabeled("EnemyTactics_SettingKite".Translate(), ref Settings.kiteEnabled, "EnemyTactics_SettingKiteDesc".Translate());
            }

            listing.GapLine();
            listing.CheckboxLabeled("EnemyTactics_SettingMelee".Translate(), ref Settings.meleeEnabled, "EnemyTactics_SettingMeleeDesc".Translate());
            if (Settings.meleeEnabled)
            {
                listing.Label("EnemyTactics_SettingMeleePerTarget".Translate(Settings.meleePerTarget));
                Settings.meleePerTarget = Mathf.RoundToInt(listing.Slider(Settings.meleePerTarget, 1f, 4f));
                listing.CheckboxLabeled("EnemyTactics_SettingHold".Translate(), ref Settings.holdEnabled, "EnemyTactics_SettingHoldDesc".Translate());
            }

            listing.GapLine();
            listing.CheckboxLabeled("EnemyTactics_SettingEncircle".Translate(), ref Settings.encircleEnabled, "EnemyTactics_SettingEncircleDesc".Translate());

            listing.GapLine();
            listing.Label("EnemyTactics_SettingInterval".Translate((Settings.intervalTicks / 60f).ToString("0.#")));
            Settings.intervalTicks = Mathf.RoundToInt(listing.Slider(Settings.intervalTicks, 60f, 600f) / 30f) * 30;
            listing.Label("EnemyTactics_SettingIntervalDesc".Translate());

            listing.GapLine();
            listing.CheckboxLabeled("EnemyTactics_SettingShowSquads".Translate(), ref Settings.showSquads, "EnemyTactics_SettingShowSquadsDesc".Translate());

            listing.GapLine();
            if (listing.ButtonText("EnemyTactics_SettingReset".Translate()))
            {
                Settings.Reset();
            }

            listing.End();
        }
    }
}
