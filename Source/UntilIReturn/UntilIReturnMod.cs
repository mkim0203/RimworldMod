// 스포일러 주의: 이 모드의 코드에는 이야기 내용이 들어 있습니다.
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace UntilIReturn
{
    [StaticConstructorOnStartup]
    public static class UntilIReturnStartup
    {
        static UntilIReturnStartup()
        {
            new Harmony("mhkim.untilireturn").PatchAll(Assembly.GetExecutingAssembly());
        }
    }

    public class UntilIReturnSettings : ModSettings
    {
        public bool enabled = true;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref enabled, "enabled", true);
        }
    }

    public class UntilIReturnMod : Mod
    {
        public static UntilIReturnSettings Settings;

        public UntilIReturnMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<UntilIReturnSettings>();
        }

        public override string SettingsCategory()
        {
            return "UntilIReturn_ModName".Translate();
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);
            listing.CheckboxLabeled("UntilIReturn_SettingEnabled".Translate(), ref Settings.enabled);
            listing.GapLine();

            Story story = Current.ProgramState == ProgramState.Playing ? Story.Current : null;
            if (story == null)
            {
                listing.Label("UntilIReturn_NotInGame".Translate());
            }
            else
            {
                string state = story.phase == Phase.Waiting ? "UntilIReturn_StateWaiting"
                    : story.phase == Phase.Done ? "UntilIReturn_StateDone" : "UntilIReturn_StateRunning";
                listing.Label(state.Translate());
                if ((story.phase == Phase.Waiting || story.phase == Phase.Done) && listing.ButtonText("UntilIReturn_StartNow".Translate()))
                {
                    if (!story.StartNow())
                    {
                        Messages.Message("UntilIReturn_StartFailed".Translate(), MessageTypeDefOf.RejectInput, false);
                    }
                }
            }

            listing.End();
        }
    }

    [DefOf]
    public static class StoryDefOf
    {
        public static ThingDef UntilIReturn_Box;
        public static ThingDef UntilIReturn_Copy;
        public static ThingDef UntilIReturn_Sprout;
        public static FactionDef UntilIReturn_Travelers;
        public static FactionDef UntilIReturn_Wounded;
        public static DutyDef UntilIReturn_TakeBox;
        public static DutyDef UntilIReturn_NearBox;
        public static JobDef UntilIReturn_Talk;
        public static JobDef UntilIReturn_HandOver;
        public static JobDef UntilIReturn_ForceOpen;
        public static JobDef UntilIReturn_OpenCopy;
        public static JobDef UntilIReturn_PullSprout;
        public static HediffDef UntilIReturn_Dressing;
        public static HediffDef UntilIReturn_Unfinished;
        public static LetterDef UntilIReturn_DawnLetter;
        public static LetterDef UntilIReturn_FinalLetter;
        public static ThoughtDef UntilIReturn_BadDream;
        public static ThoughtDef UntilIReturn_GoodDream;
        public static ThoughtDef UntilIReturn_Wail;

        static StoryDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(StoryDefOf));
        }
    }
}
