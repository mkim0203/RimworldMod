using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace FrontierRaids
{
    // 패치 대상: GameDataSaveLoader.SaveGame (수동 저장과 자동 저장 모두 거침)
    // 이유 (2026-12-20 게임 테스트): 저장 시 "Object with load ID Thing_Human… is referenced (xml node name: otherPawn)
    //   but is not deep-saved" 경고. otherPawn은 폰 관계(DirectPawnRelation)나 기억(Thought_Memory)이 가리키는 상대 폰인데,
    //   상대 폰이 이미 버려진(Discarded) 폰이라 저장되지 않음. 불러오면 게임이 관계를 지우면서 경고를 또 남김.
    // → 저장 직전에, 버려진 폰을 가리키는 관계·기억을 지웁니다(어느 습격·모드에서 생겼든 정리).
    //   2026-12-21부터 어디에도 속하지 않아 저장되지 않는 폰을 가리키는 관계·기억도 지웁니다(요약 로그 1줄).
    [HarmonyPatch(typeof(GameDataSaveLoader), nameof(GameDataSaveLoader.SaveGame))]
    public static class Patch_GameDataSaveLoader_SaveGame
    {
        public static void Prefix()
        {
            try
            {
                int removed = CleanReferencesToDiscardedPawns(true);
                if (removed > 0)
                {
                    Log.Message("[FrontierRaids] Removed " + removed + " relation/memory reference(s) to discarded or unsaved pawns before saving.");
                }
            }
            catch (System.Exception e)
            {
                Log.Warning("[FrontierRaids] Reference cleanup before saving failed: " + e);
            }
        }

        public static int CleanReferencesToDiscardedPawns(bool logDetails)
        {
            int removed = 0;
            foreach (Pawn pawn in PawnsFinder.AllMapsWorldAndTemporary_AliveOrDead.ToList())
            {
                if (pawn == null || pawn.Discarded)
                {
                    continue;
                }

                if (pawn.relations != null)
                {
                    foreach (DirectPawnRelation relation in pawn.relations.DirectRelations.ToList())
                    {
                        Pawn other = relation.otherPawn;
                        // 2026-12-21: 어디에도 속하지 않은(저장되지 않는) 폰도 지웁니다. 불러올 때 어차피 참조를 못 찾아
                        // 게임이 경고와 함께 지우는 관계입니다(습격 7, 8에서 쓰지 않은 폰이 남던 문제, 원인은 수정함).
                        if (other == null || !(other.Discarded || IsOrphan(other)))
                        {
                            continue;
                        }

                        if (logDetails && other.Discarded)
                        {
                            Log.Message("[FrontierRaids] Removing relation " + relation.def?.defName + " of " + Describe(pawn)
                                + " to discarded pawn " + Describe(other));
                        }

                        if (!pawn.relations.TryRemoveDirectRelation(relation.def, other))
                        {
                            pawn.relations.DirectRelations.Remove(relation);
                        }

                        removed++;
                    }
                }

                MemoryThoughtHandler memories = pawn.needs?.mood?.thoughts?.memories;
                if (memories != null)
                {
                    foreach (Pawn other in memories.Memories.Select(m => m.otherPawn).Where(o => o != null && (o.Discarded || IsOrphan(o))).Distinct().ToList())
                    {
                        if (logDetails && other.Discarded)
                        {
                            Log.Message("[FrontierRaids] Removing memories of " + Describe(pawn) + " about discarded pawn " + Describe(other));
                        }

                        int before = memories.Memories.Count;
                        memories.RemoveMemoriesWhereOtherPawnIs(other);
                        removed += before - memories.Memories.Count;
                    }
                }
            }

            return removed;
        }

        // 맵에도, 월드 폰에도, 어떤 보관처(캐러밴·운송선·시체 등)에도 없는 폰: 저장되지 않습니다.
        private static bool IsOrphan(Pawn pawn)
        {
            return !pawn.Spawned && pawn.ParentHolder == null && !Find.WorldPawns.Contains(pawn);
        }

        private static string Describe(Pawn pawn)
        {
            return pawn.LabelShort + " (" + pawn.GetUniqueLoadID() + ", " + (pawn.kindDef?.defName ?? "?") + ", "
                + (pawn.Faction?.Name ?? "no faction") + (pawn.Discarded ? ", discarded" : "") + ")";
        }
    }
}
