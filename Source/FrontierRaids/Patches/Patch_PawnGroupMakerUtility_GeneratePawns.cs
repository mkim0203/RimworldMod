using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 패치 대상: PawnGroupMakerUtility.GeneratePawns (습격 폰 무리를 만드는 메서드)
    // 이유 1 (습격 7, 8): "습격자 딱 1명"이 필요해서, 이 모드의 습격 워커가 실행되는 동안만
    //   결과를 인간형 1명으로 줄입니다. 결과는 지연 실행 목록이라 나머지 폰은 아예 만들어지지 않습니다.
    // 이유 2 (습격 9): 숨은 혼합 세력의 습격 폰을 만들 때, 참여 세력마다 그 세력의 편성으로 폰을 만들어
    //   혼합 세력 소속으로 옮긴 목록으로 바꿉니다.
    // 이유 3 (습격 4, 13): 습격자 일부를 같은 세력의 다른 폰(크립조이너, 임프 생귀오파지)으로 바꿔치기합니다(인원 그대로).
    // 플래그가 꺼져 있으면(다른 모든 습격) 아무것도 바꾸지 않습니다.
    [HarmonyPatch(typeof(PawnGroupMakerUtility), nameof(PawnGroupMakerUtility.GeneratePawns))]
    public static class Patch_PawnGroupMakerUtility_GeneratePawns
    {
        public static bool limitToSingleHumanlike;

        public static Faction mixedFaction;
        public static List<MixedRaidSource> mixedSources;

        public static void Postfix(PawnGroupMakerParms parms, ref IEnumerable<Pawn> __result)
        {
            if (mixedSources != null && parms != null && parms.faction != null && parms.faction == mixedFaction)
            {
                List<MixedRaidSource> sources = mixedSources;
                mixedSources = null; // 안쪽 GeneratePawns 호출에 다시 걸리지 않게 잠시 끕니다.
                try
                {
                    __result = GenerateMixed(parms, sources);
                }
                finally
                {
                    mixedSources = sources;
                }

                return;
            }

            if (limitToSingleHumanlike && __result != null)
            {
                __result = __result.Where(p => p.RaceProps.Humanlike).Take(1);
            }

            if (swapFraction > 0f && swapFactory != null && __result != null && parms?.faction != null)
            {
                __result = SwapPawns(__result.ToList(), parms.faction);
            }
        }

        // 습격 4, 13: 이 비율(최소 1명, 최대 swapMax명)만큼 인간형 습격자를 swapFactory가 만든 폰으로 바꿉니다(인원 그대로).
        // swapFactory(원래 폰, 습격 세력)는 새 폰을 돌려주고, 실패하면 null을 돌려줍니다.
        public static float swapFraction;
        public static int swapMax;
        public static System.Func<Pawn, Faction, Pawn> swapFactory;

        public static void SetSwap(float fraction, int max, System.Func<Pawn, Faction, Pawn> factory)
        {
            swapFraction = fraction;
            swapMax = max;
            swapFactory = factory;
        }

        public static void ClearSwap()
        {
            swapFraction = 0f;
            swapFactory = null;
        }

        private static List<Pawn> SwapPawns(List<Pawn> pawns, Faction faction)
        {
            float fraction = swapFraction;
            int max = swapMax;
            System.Func<Pawn, Faction, Pawn> factory = swapFactory;
            int count = FrontierRaidUtility.CountByFraction(pawns.Count, fraction, max);
            List<int> indices = Enumerable.Range(0, pawns.Count)
                .Where(i => pawns[i].RaceProps.Humanlike)
                .InRandomOrder()
                .Take(count)
                .ToList();

            // 안쪽에서 폰을 만들 때 이 패치가 다시 걸리지 않게 잠시 끕니다.
            ClearSwap();
            try
            {
                foreach (int i in indices)
                {
                    Pawn replaced = pawns[i];

                    // 2026-12-20 게임 테스트: 습격 4가 가끔 발생하지 않음. 폰 생성은 다른 모드(이름 생성 등)와 겹쳐
                    // 실패하거나(예외 또는 null) 할 수 있고, 그 결과가 목록에 들어가면 습격 전체가 실패함.
                    // → 생성에 실패하면 원래 습격자를 그대로 둡니다.
                    Pawn replacement = null;
                    try
                    {
                        replacement = factory(replaced, faction);
                    }
                    catch (System.Exception e)
                    {
                        Log.Warning("[FrontierRaids] Raider replacement failed, keeping original raider: " + e.Message);
                    }

                    if (replacement == null || replacement.Destroyed || replacement == replaced)
                    {
                        continue;
                    }

                    pawns[i] = replacement;

                    // 2026-12-20 저장 경고(otherPawn) 대응: 버리기 전에 남은 습격자(아직 맵·월드에 없어 게임의 정리 대상이 아님)의
                    // 관계·기억에서 원래 폰을 지웁니다.
                    foreach (Pawn other in pawns)
                    {
                        if (other == replaced || other == null)
                        {
                            continue;
                        }

                        other.needs?.mood?.thoughts?.memories?.RemoveMemoriesWhereOtherPawnIs(replaced);
                    }

                    replaced.relations?.ClearAllRelations();
                    if (!replaced.Destroyed)
                    {
                        Find.WorldPawns.PassToWorld(replaced, RimWorld.Planet.PawnDiscardDecideMode.Discard);
                    }
                }
            }
            finally
            {
                SetSwap(fraction, max, factory);
            }

            return pawns;
        }

        private static List<Pawn> GenerateMixed(PawnGroupMakerParms parms, List<MixedRaidSource> sources)
        {
            List<Pawn> result = new List<Pawn>();
            float share = parms.points / sources.Count;
            foreach (MixedRaidSource source in sources)
            {
                PawnGroupMakerParms sourceParms = new PawnGroupMakerParms
                {
                    groupKind = source.groupKind,
                    tile = parms.tile,
                    faction = source.faction,
                    points = share,
                    generateFightersOnly = true,
                    dontUseSingleUseRocketLaunchers = parms.dontUseSingleUseRocketLaunchers,
                    raidAgeRestriction = parms.raidAgeRestriction
                };
                sourceParms.points = UnityEngine.Mathf.Max(share, source.faction.def.MinPointsToGeneratePawnGroup(source.groupKind, sourceParms));

                try
                {
                    foreach (Pawn pawn in PawnGroupMakerUtility.GeneratePawns(sourceParms, false))
                    {
                        SetFactionQuiet(pawn, parms.faction);
                        result.Add(pawn);
                    }
                }
                catch (System.Exception e)
                {
                    Log.Warning("[FrontierRaids] Mixed raid: failed to generate pawns for " + source.faction.Name + ": " + e.Message);
                }
            }

            return result;
        }

        // 혼합 세력은 비인간형 세력이라, 인간형 폰을 옮기면 Faction.Notify_PawnJoined가 오류 로그만 남깁니다(동작 영향 없음, IL 확인).
        // 옮기는 순간에만 humanlikeFaction을 켜서 그 로그를 피하고 바로 되돌립니다. 세력 정의·저장 데이터는 바뀌지 않습니다.
        private static void SetFactionQuiet(Pawn pawn, Faction faction)
        {
            FactionDef def = faction.def;
            bool original = def.humanlikeFaction;
            def.humanlikeFaction = true;
            try
            {
                pawn.SetFaction(faction);
            }
            finally
            {
                def.humanlikeFaction = original;
            }
        }
    }

    public class MixedRaidSource
    {
        public Faction faction;
        public PawnGroupKindDef groupKind;
    }
}
