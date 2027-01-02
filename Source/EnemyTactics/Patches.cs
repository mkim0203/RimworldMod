using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace EnemyTactics
{
    // 적이 공격 대상을 찾는 곳. 정해 둔 대상이 있으면 게임의 대상 검색을 건너뜁니다(더 가벼움).
    [HarmonyPatch(typeof(JobGiver_AIFightEnemy), "FindAttackTarget")]
    public static class Patch_JobGiver_AIFightEnemy_FindAttackTarget
    {
        public static bool Prefix(JobGiver_AIFightEnemy __instance, Pawn pawn, ref Thing __result)
        {
            Thing target = CombatPlanner.TargetFor(__instance, pawn);
            if (target == null)
            {
                return true;
            }

            __result = target;
            return false;
        }

        // 달아나는 상대만 남았으면 대상을 비워 기지 공격 같은 다음 행동으로 넘어가게 합니다.
        public static void Postfix(JobGiver_AIFightEnemy __instance, Pawn pawn, ref Thing __result)
        {
            if (__result == null || !CombatPlanner.IsVanillaGiver(__instance))
            {
                return;
            }

            __result = CombatPlanner.IsIgnored(pawn, __result) ? null : CombatPlanner.FallbackTarget(pawn, __result);
        }
    }

    // 근접 공격은 원래 6~8초마다 대상을 다시 봅니다. 판단 간격에 맞춰 더 자주 보게 합니다.
    [HarmonyPatch(typeof(JobGiver_AIFightEnemy), "MeleeAttackJob")]
    public static class Patch_JobGiver_AIFightEnemy_MeleeAttackJob
    {
        private const int RandomTicks = 60; // 모두 같은 틱에 판단하지 않게 흩음

        public static void Postfix(JobGiver_AIFightEnemy __instance, Pawn __0, Job __result)
        {
            if (__result != null && CombatPlanner.IsVanillaGiver(__instance) && CombatPlanner.IsMeleeFighter(__0))
            {
                __result.expiryInterval = Mathf.Min(__result.expiryInterval,
                    EnemyTacticsMod.Settings.intervalTicks + Rand.Range(0, RandomTicks));
            }
        }
    }

    // 쏠 자리를 찾는 곳. 엄폐물이 없으면 조원 곁으로, 지금 자리에서 쏠 수 있는데 멀리 가려 하면 그 자리로 바꿉니다.
    [HarmonyPatch(typeof(JobGiver_AIFightEnemies), "TryFindShootingPosition")]
    public static class Patch_JobGiver_AIFightEnemies_TryFindShootingPosition
    {
        public static void Postfix(JobGiver_AIFightEnemies __instance, bool __result, Pawn __0, ref IntVec3 __1, Verb __2)
        {
            if (__result && __2 == null && CombatPlanner.IsVanillaGiver(__instance))
            {
                CombatPlanner.AdjustShootingCell(__0, ref __1);
            }
        }
    }

    // 자리를 잡고 쏠 때는 JobDriver_Wait가 대상을 따로 고르므로, 여기서도 조의 대상을 쓰게 합니다.
    [HarmonyPatch(typeof(AttackTargetFinder), nameof(AttackTargetFinder.BestShootTargetFromCurrentPosition))]
    public static class Patch_AttackTargetFinder_BestShootTargetFromCurrentPosition
    {
        public static bool Prefix(IAttackTargetSearcher __0, ref IAttackTarget __result)
        {
            if (!(__0 is Pawn pawn) || pawn.CurJobDef != JobDefOf.Wait_Combat
                || !(CombatPlanner.ShootTargetFor(pawn) is IAttackTarget target))
            {
                return true;
            }

            __result = target;
            return false;
        }
    }

    // 아직 쏠 수 있는 적이 없으면 각자 흩어지지 않고, 먼저 모인 뒤 조장을 따라갑니다.
    [HarmonyPatch(typeof(JobGiver_AIFightEnemy), "TryGiveJob")]
    public static class Patch_JobGiver_AIFightEnemy_TryGiveJob
    {
        public static void Postfix(JobGiver_AIFightEnemy __instance, Pawn __0, ref Job __result)
        {
            if (__instance.GetType() == typeof(JobGiver_AIFightEnemies))
            {
                __result = CombatPlanner.SquadMoveJob(__0, __result);
            }
        }
    }

    // 조원이 걷는 중에 목적지가 바뀌면 새 목적지로 가게 합니다.
    [HarmonyPatch(typeof(Pawn_JobTracker), "ShouldStartJobFromThinkTree")]
    public static class Patch_Pawn_JobTracker_ShouldStartJobFromThinkTree
    {
        public static void Postfix(ThinkResult __0, Pawn ___pawn, ref bool __result)
        {
            if (!__result && CombatPlanner.ShouldRedirect(___pawn, __0.Job))
            {
                __result = true;
            }
        }
    }

    // 접근하는 동안 조원끼리 걸음을 맞춥니다.
    [HarmonyPatch(typeof(Pawn_PathFollower), "CostToMoveIntoCell", typeof(Pawn), typeof(IntVec3))]
    public static class Patch_Pawn_PathFollower_CostToMoveIntoCell
    {
        public static void Postfix(Pawn __0, ref float __result)
        {
            __result *= CombatPlanner.PaceOf(__0);
        }
    }

    // 적 이름 아래에 조 번호를 적습니다.
    [HarmonyPatch(typeof(PawnUIOverlay), nameof(PawnUIOverlay.DrawPawnGUIOverlay))]
    public static class Patch_PawnUIOverlay_DrawPawnGUIOverlay
    {
        private const float LabelOffset = -1.05f;

        private static readonly Color[] Colors =
        {
            new Color(1f, 0.85f, 0.3f), new Color(0.4f, 0.85f, 1f), new Color(0.55f, 1f, 0.5f), new Color(1f, 0.6f, 0.9f),
            new Color(1f, 0.6f, 0.3f), new Color(0.75f, 0.65f, 1f)
        };

        public static void Postfix(Pawn ___pawn)
        {
            if (BattleTest.IsTestPawn(___pawn))
            {
                BattleTest.DrawSideLabel(___pawn, LabelOffset);
                return;
            }

            if (!EnemyTacticsMod.Settings.showSquads || ___pawn.Faction == null || ___pawn.Faction.IsPlayer
                || Find.CameraDriver.CurrentZoom == CameraZoomRange.Furthest)
            {
                return;
            }

            FireSquad squad = CombatPlanner.SquadOf(___pawn);
            if (squad != null && SquadDisplay.Visible(___pawn))
            {
                GenMapUI.DrawThingLabel(GenMapUI.LabelDrawPosFor(___pawn, LabelOffset),
                    "EnemyTactics_SquadLabel".Translate(squad.number), Colors[(squad.number - 1) % Colors.Length]);
            }
        }
    }

    // 적을 선택하면 조원(하늘색)과 노리는 대상(빨간색)을 선으로 잇습니다.
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.DrawExtraSelectionOverlays))]
    public static class Patch_Pawn_DrawExtraSelectionOverlays
    {
        public static void Postfix(Pawn __instance)
        {
            if (!EnemyTacticsMod.Settings.showSquads || __instance.Faction == null || __instance.Faction.IsPlayer)
            {
                return;
            }

            Fighter fighter = CombatPlanner.FighterOf(__instance);
            if (fighter == null || !SquadDisplay.Visible(__instance))
            {
                return;
            }

            if (fighter.squad != null)
            {
                foreach (Fighter mate in fighter.squad.members)
                {
                    if (mate != fighter && mate.pawn.Map == __instance.Map && SquadDisplay.Visible(mate.pawn))
                    {
                        GenDraw.DrawLineBetween(__instance.DrawPos, mate.pawn.DrawPos, SimpleColor.Cyan, 0.2f);
                    }
                }
            }

            Thing target = fighter.Target;
            if (target != null && target.Spawned && target.Map == __instance.Map)
            {
                GenDraw.DrawLineBetween(__instance.DrawPos, target.DrawPos, SimpleColor.Red, 0.2f);
            }
        }
    }

    public static class SquadDisplay
    {
        // 안개 속이나 투명한 적의 위치가 드러나지 않게 합니다.
        public static bool Visible(Pawn pawn)
        {
            return pawn.Spawned && (BattleTest.IsTestPawn(pawn) || !pawn.Position.Fogged(pawn.Map)) && !pawn.IsPsychologicallyInvisible();
        }
    }
}
