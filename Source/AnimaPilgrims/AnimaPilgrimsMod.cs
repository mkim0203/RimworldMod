using System.Linq;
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

    // 지난 방문에서 설정한 간격(기본 60일 = 1년)의 75~125%가 지나면 방문을 일으킵니다. 조건이 안 맞으면 하루마다 다시 시도합니다.
    public class GameComponent_AnimaPilgrims : GameComponent
    {
        // 설정한 간격에 곱하는 범위. 기본 60일이면 다음 방문은 45~75일, 첫 방문은 15~45일.
        private static readonly FloatRange NextVisitFactor = new FloatRange(0.75f, 1.25f);
        private static readonly FloatRange FirstVisitFactor = new FloatRange(0.25f, 0.75f);

        private int nextVisitTick = -1;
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

            if (nextVisitTick < 0)
            {
                int last = LastVisitFromLetters();
                nextVisitTick = last < 0 ? now + RandomDelay(FirstVisitFactor) : last + RandomDelay(NextVisitFactor);
            }

            if (now < nextVisitTick)
            {
                return;
            }

            foreach (Map map in Find.Maps.InRandomOrder())
            {
                if (map.IsPlayerHome && PilgrimUtility.TryFire(map))
                {
                    return; // 다음 방문은 Notify_Visited가 정합니다.
                }
            }

            nextVisitTick = now + GenDate.TicksPerDay;
        }

        // 순례자가 도착할 때마다(수동 발생 포함) 다음 방문을 정합니다.
        public void Notify_Visited()
        {
            nextVisitTick = Find.TickManager.TicksGame + RandomDelay(NextVisitFactor);
        }

        private static int RandomDelay(FloatRange factor)
        {
            return Mathf.RoundToInt(AnimaPilgrimsMod.Settings.intervalDays * factor.RandomInRange * GenDate.TicksPerDay);
        }

        // 예전 방식으로 저장된 파일에는 지난 방문 시각이 없어, 남아 있는 도착 편지에서 찾습니다. 없으면 -1.
        private static int LastVisitFromLetters()
        {
            string label = "AnimaPilgrims_LetterLabel".Translate();
            int last = -1;
            foreach (Letter letter in Find.Archive.ArchivablesListForReading.OfType<Letter>())
            {
                if (letter.arrivalTick > last && letter.Label.ToString() == label)
                {
                    last = letter.arrivalTick;
                }
            }

            return last;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref nextVisitTick, "nextVisitTick", -1);
            Scribe_Deep.Look(ref story, "story");
            if (story == null)
            {
                story = new PilgrimStory(); // 이야기 기능이 없던 저장파일
            }
        }
    }
}
