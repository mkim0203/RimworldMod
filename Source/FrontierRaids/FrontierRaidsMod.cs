using System.Reflection;
using HarmonyLib;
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
        public FrontierRaidsMod(ModContentPack content) : base(content)
        {
        }
    }
}
