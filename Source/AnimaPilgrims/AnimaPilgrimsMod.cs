using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace AnimaPilgrims
{
    [StaticConstructorOnStartup]
    public static class AnimaPilgrimsStartup
    {
        static AnimaPilgrimsStartup()
        {
            new Harmony("mhkim.animapilgrims").PatchAll(Assembly.GetExecutingAssembly());
        }
    }

    public class AnimaPilgrimsSettings : ModSettings
    {
        public bool enabled = true;
        public int intervalDays = 60;
        public IntRange people = new IntRange(4, 8);
        public int pointsPerExtra = 100;
        public int maxPeople = 20;
        public IntRange stayDays = new IntRange(10, 15);

        public void Reset()
        {
            enabled = true;
            intervalDays = 60;
            people = new IntRange(4, 8);
            pointsPerExtra = 100;
            maxPeople = 20;
            stayDays = new IntRange(10, 15);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref enabled, "enabled", true);
            Scribe_Values.Look(ref intervalDays, "intervalDays", 60);
            Scribe_Values.Look(ref people, "people", new IntRange(4, 8));
            Scribe_Values.Look(ref pointsPerExtra, "pointsPerExtra", 100);
            Scribe_Values.Look(ref maxPeople, "maxPeople", 20);
            Scribe_Values.Look(ref stayDays, "stayDays", new IntRange(10, 15));
        }
    }

    public class AnimaPilgrimsMod : Mod
    {
        public static AnimaPilgrimsSettings Settings;

        public AnimaPilgrimsMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<AnimaPilgrimsSettings>();
        }

        public override string SettingsCategory()
        {
            return Content.Name;
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);
            listing.CheckboxLabeled("AnimaPilgrims_SettingEnabled".Translate(), ref Settings.enabled);
            listing.GapLine();

            listing.Label("AnimaPilgrims_SettingInterval".Translate(Settings.intervalDays));
            Settings.intervalDays = Mathf.RoundToInt(listing.Slider(Settings.intervalDays, 20f, 180f) / 5f) * 5;

            listing.Label("AnimaPilgrims_SettingPeople".Translate(Settings.people.min, Settings.people.max));
            Settings.people.min = Mathf.RoundToInt(listing.Slider(Settings.people.min, 2f, 12f));
            Settings.people.max = Mathf.Max(Settings.people.min, Mathf.RoundToInt(listing.Slider(Settings.people.max, 2f, 12f)));

            listing.Label("AnimaPilgrims_SettingPoints".Translate(Settings.pointsPerExtra));
            Settings.pointsPerExtra = Mathf.RoundToInt(listing.Slider(Settings.pointsPerExtra, 25f, 500f) / 25f) * 25;

            listing.Label("AnimaPilgrims_SettingMax".Translate(Settings.maxPeople));
            Settings.maxPeople = Mathf.Max(Settings.people.max, Mathf.RoundToInt(listing.Slider(Settings.maxPeople, 2f, 20f)));

            listing.Label("AnimaPilgrims_SettingStay".Translate(Settings.stayDays.min, Settings.stayDays.max));
            Settings.stayDays.min = Mathf.RoundToInt(listing.Slider(Settings.stayDays.min, 5f, 25f));
            Settings.stayDays.max = Mathf.Max(Settings.stayDays.min, Mathf.RoundToInt(listing.Slider(Settings.stayDays.max, 5f, 25f)));

            listing.GapLine();
            if (listing.ButtonText("AnimaPilgrims_SettingReset".Translate()))
            {
                Settings.Reset();
            }

            Map map = Current.ProgramState == ProgramState.Playing ? Find.CurrentMap : null;
            if (map == null)
            {
                listing.Label("AnimaPilgrims_NotInGame".Translate());
            }
            else if (listing.ButtonText("AnimaPilgrims_FireNow".Translate()))
            {
                PilgrimUtility.TryFireWithMessage(map);
            }

            listing.End();
        }
    }

    // 주기(기본 60일 = 1년)마다 무작위 시점에 한 번 방문을 일으킵니다. 조건이 안 맞으면 그 주기가 끝날 때까지 하루마다 다시 시도합니다.
    public class GameComponent_AnimaPilgrims : GameComponent
    {
        private int periodEndTick = -1;
        private int visitTick = -1;
        private bool visited;

        public GameComponent_AnimaPilgrims(Game game)
        {
        }

        public override void LoadedGame()
        {
            Faction faction = Find.FactionManager.FirstFactionOfDef(PilgrimDefOf.AnimaPilgrims_Faction);
            if (faction != null)
            {
                PilgrimUtility.EnsureIdeo(faction);
            }
        }

        public override void GameComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % 2500 != 0 || !AnimaPilgrimsMod.Settings.enabled)
            {
                return;
            }

            if (periodEndTick < 0 || now >= periodEndTick)
            {
                int length = AnimaPilgrimsMod.Settings.intervalDays * GenDate.TicksPerDay;
                periodEndTick = now + length;
                visitTick = now + Rand.Range(0, length);
                visited = false;
            }

            if (visited || now < visitTick)
            {
                return;
            }

            foreach (Map map in Find.Maps.InRandomOrder())
            {
                if (map.IsPlayerHome && PilgrimUtility.TryFire(map))
                {
                    visited = true;
                    return;
                }
            }

            visitTick = now + GenDate.TicksPerDay;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref periodEndTick, "periodEndTick", -1);
            Scribe_Values.Look(ref visitTick, "visitTick", -1);
            Scribe_Values.Look(ref visited, "visited");
        }
    }
}
