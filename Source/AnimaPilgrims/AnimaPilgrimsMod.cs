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
        public IntRange stayDays = new IntRange(5, 7);

        public void Reset()
        {
            enabled = true;
            intervalDays = 60;
            stayDays = new IntRange(5, 7);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref enabled, "enabled", true);
            Scribe_Values.Look(ref intervalDays, "intervalDays", 60);
            Scribe_Values.Look(ref stayDays, "stayDays", new IntRange(5, 7));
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
        public PilgrimStory story = new PilgrimStory();

        public GameComponent_AnimaPilgrims(Game game)
        {
        }

        public override void LoadedGame()
        {
            PilgrimStory.RepairLetters();
            Faction faction = Find.FactionManager.FirstFactionOfDef(PilgrimDefOf.AnimaPilgrims_Faction);
            if (faction != null)
            {
                PilgrimUtility.EnsureIdeo(faction);
                story.AdoptPresent();
            }
        }

        public override void GameComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % 2500 != 0)
            {
                return;
            }

            story.Refresh();
            story.DressPresent();
            if (!AnimaPilgrimsMod.Settings.enabled)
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
            Scribe_Deep.Look(ref story, "story");
            if (story == null)
            {
                story = new PilgrimStory(); // 이야기 기능이 없던 저장파일
            }
        }
    }
}
