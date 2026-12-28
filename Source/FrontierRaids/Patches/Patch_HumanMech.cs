using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace FrontierRaids
{
    // 습격 23 보스 전용 패치 7개. 다른 폰에는 영향이 없습니다.

    // 재생량이 남아 있는 동안 쓰러지지 않습니다. 재생량이 다하면 원래 판정을 따르고,
    // 그때 쓰러질 상태면 폰 종류의 forceDeathOnDowned 때문에 바로 죽습니다(포획 불가).
    [HarmonyPatch(typeof(Pawn_HealthTracker), "ShouldBeDowned")]
    public static class Patch_HumanMech_ShouldBeDowned
    {
        public static void Postfix(Pawn ___pawn, ref bool __result)
        {
            if (__result && HumanMechUtility.IsBoss(___pawn) && HumanMechUtility.RegenLeft(___pawn) > 0f)
            {
                __result = false;
            }
        }
    }

    // 기절 면역.
    [HarmonyPatch(typeof(StunHandler), nameof(StunHandler.StunFor))]
    public static class Patch_HumanMech_StunFor
    {
        public static bool Prefix(StunHandler __instance)
        {
            return !(__instance.parent is Pawn pawn && HumanMechUtility.IsBoss(pawn));
        }
    }

    // 인간형 공통 AI는 붙은 적이 있으면 습격용 행동보다 먼저 근접전을 시작해 기술을 쓰지 못함(2026-12-28 게임 테스트).
    // 보스는 이 단계를 건너뛰고 JobGiver_HumanMech이 정하게 합니다.
    [HarmonyPatch(typeof(JobGiver_ReactToCloseMeleeThreat), "TryGiveJob")]
    public static class Patch_HumanMech_NoMeleeLock
    {
        public static bool Prefix(Pawn __0, ref Job __result)
        {
            if (!HumanMechUtility.IsBoss(__0))
            {
                return true;
            }

            __result = null;
            return false;
        }
    }

    // 길찾기 계산(PathGridDoorsBlockedJob)은 다른 스레드에서 폰의 curJob과 curDriver를 읽습니다. 폰이 작업을 바꾸는 순간에는
    // 둘 중 하나만 비어 있어 NullReferenceException이 남(2026-12-28 게임 테스트, 보스가 기술을 쓸 때).
    // 보스는 작업을 자주 바꾸므로, 바꾸기 직전에 진행 중인 계산을 끝냅니다(게임의 PathFinder.FindPathNow와 같은 방법).
    [HarmonyPatch]
    public static class Patch_HumanMech_FinishPathJobs
    {
        private static readonly System.Action<PathFinder> ForceComplete =
            AccessTools.MethodDelegate<System.Action<PathFinder>>(AccessTools.Method(typeof(PathFinder), "ForceCompleteScheduledJobs"));

        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.StartJob));
            yield return AccessTools.Method(typeof(Pawn_JobTracker), "CleanupCurrentJob");
        }

        public static void Prefix(Pawn ___pawn)
        {
            if (HumanMechUtility.IsBoss(___pawn))
            {
                PathFinder pathFinder = ___pawn.MapHeld?.pathFinder;
                if (pathFinder != null)
                {
                    ForceComplete(pathFinder);
                }
            }
        }
    }

    // 새 폰을 만들 때 게임이 살아 있거나 죽은 모든 인간형 폰에서 가족·배우자를 고름. 보스가 배우자로 뽑히면 이름이
    // NameTriple이 아니라서 SpouseRelationUtility.ResolveNameForSpouseOnGeneration에서 오류가 나고 외부 세력이 오지 못함
    // (2026-12-28 게임 테스트). 보스는 누구의 가족도 되지 않게 모든 관계의 확률을 0으로 합니다.
    [HarmonyPatch]
    public static class Patch_HumanMech_NoRelations
    {
        private static List<MethodBase> Targets()
        {
            return typeof(PawnRelationWorker).AllSubclasses().Concat(new[] { typeof(PawnRelationWorker) })
                .Select(t => t.GetMethod(nameof(PawnRelationWorker.GenerationChance),
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                .Where(m => m != null && !m.IsAbstract && !m.ContainsGenericParameters)
                .Cast<MethodBase>()
                .ToList();
        }

        public static bool Prepare() => Targets().Count > 0;

        public static IEnumerable<MethodBase> TargetMethods() => Targets();

        public static bool Prefix(Pawn __0, Pawn __1, ref float __result)
        {
            if (!HumanMechUtility.IsBoss(__0) && !HumanMechUtility.IsBoss(__1))
            {
                return true;
            }

            __result = 0f;
            return false;
        }
    }

    // 울음소리 없음(2026-12-28 사용자 요청): 맞거나 죽을 때 내는 사람 목소리를 막습니다. 기술 소리는 그대로입니다.
    [HarmonyPatch]
    public static class Patch_HumanMech_NoVoice
    {
        private static List<MethodBase> Targets()
        {
            return AccessTools.GetDeclaredMethods(typeof(LifeStageUtility))
                .Where(m => m.Name == nameof(LifeStageUtility.PlayNearestLifestageSound)
                    && m.GetParameters().FirstOrDefault()?.ParameterType == typeof(Pawn))
                .Cast<MethodBase>()
                .ToList();
        }

        public static bool Prepare() => Targets().Count > 0;

        public static IEnumerable<MethodBase> TargetMethods() => Targets();

        public static bool Prefix(Pawn __0)
        {
            return !HumanMechUtility.IsBoss(__0);
        }
    }

    // 선택했을 때 단계, 남은 재생량, 떠날 때까지 남은 시간을 표시합니다.
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetInspectString))]
    public static class Patch_HumanMech_GetInspectString
    {
        public static void Postfix(Pawn __instance, ref string __result)
        {
            if (!HumanMechUtility.IsBoss(__instance) || !__instance.Spawned)
            {
                return;
            }

            MapComponent_HumanMech comp = __instance.Map.GetComponent<MapComponent_HumanMech>();
            if (comp != null && comp.Boss == __instance)
            {
                __result = __result.NullOrEmpty() ? comp.StatusText() : __result + "\n" + comp.StatusText();
            }
        }
    }
}
