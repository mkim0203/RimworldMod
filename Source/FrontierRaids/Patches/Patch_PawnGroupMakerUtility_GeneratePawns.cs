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

        // 이유 4 (습격 15): 결과 전체를 다른 생성 함수의 결과로 바꿉니다. 함수가 null을 돌려주면 원래 결과 그대로.
        public static System.Func<PawnGroupMakerParms, List<Pawn>> replaceGenerator;

        public static void Postfix(PawnGroupMakerParms parms, ref IEnumerable<Pawn> __result)
        {
            if (replaceGenerator != null && parms != null)
            {
                System.Func<PawnGroupMakerParms, List<Pawn>> generator = replaceGenerator;
                replaceGenerator = null; // 안쪽 GeneratePawns 호출(남은 포인트의 일반 폰)에 다시 걸리지 않게 잠시 끕니다.
                try
                {
                    List<Pawn> replaced = generator(parms);
                    if (replaced != null)
                    {
                        __result = replaced;
                        return;
                    }
                }
                finally
                {
                    replaceGenerator = generator;
                }
            }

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
                // 2026-12-21 저장 경고 수정: 게임은 편성 하나의 폰을 한꺼번에 만든 뒤 하나씩 내주므로, Take(1)만 하면
                // 나머지 폰이 맵에도 월드에도 없이 남고, 이들과 관계가 생긴 정착민이 저장 시 "will not be saved" 경고를 냄.
                // → 전부 만든 뒤 첫 인간형 1명만 쓰고 나머지는 관계·기억을 정리해 버립니다.
                __result = KeepSingleHumanlike(__result.ToList());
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

        private static List<Pawn> KeepSingleHumanlike(List<Pawn> pawns)
        {
            Pawn kept = pawns.FirstOrDefault(p => p != null && p.RaceProps.Humanlike);
            List<Pawn> result = kept != null ? new List<Pawn> { kept } : new List<Pawn>();
            foreach (Pawn pawn in pawns)
            {
                if (pawn != null && pawn != kept)
                {
                    DiscardUnusedPawn(pawn, result);
                }
            }

            return result;
        }

        // 만들었지만 쓰지 않는 습격 폰을 버립니다. 남은 습격자의 기억과 양쪽 관계(정착민 등)를 먼저 지워,
        // 저장되지 않는 폰을 가리키는 참조가 남지 않게 합니다.
        public static void DiscardUnusedPawn(Pawn unused, IEnumerable<Pawn> remaining)
        {
            foreach (Pawn other in remaining)
            {
                if (other != null && other != unused)
                {
                    other.needs?.mood?.thoughts?.memories?.RemoveMemoriesWhereOtherPawnIs(unused);
                }
            }

            unused.relations?.ClearAllRelations();
            if (!unused.Destroyed)
            {
                Find.WorldPawns.PassToWorld(unused, RimWorld.Planet.PawnDiscardDecideMode.Discard);
            }
        }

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
                    DiscardUnusedPawn(replaced, pawns);
                }
            }
            finally
            {
                SetSwap(fraction, max, factory);
            }

            return pawns;
        }

        // 혼합 습격에서 한 세력에 줄 수 있는 최소 포인트 상한(이보다 비싼 세력은 비정상으로 보고 건너뜀).
        private const float MaxSourcePoints = 100000f;

        // 세력 편성의 최소 포인트. parms 없이 구해 실제 포인트와 상관없는 값을 얻습니다. 비정상 값이면 -1.
        public static float MinPointsFor(MixedRaidSource source)
        {
            float minPoints = source.faction.def.MinPointsToGeneratePawnGroup(source.groupKind, null);
            if (float.IsNaN(minPoints) || float.IsInfinity(minPoints) || minPoints > MaxSourcePoints)
            {
                return -1f;
            }

            return minPoints;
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
                // 2026-12-21 게임 테스트: 낮은 포인트에서 게임이 멈춤(IL 확인).
                // MinPointsToGeneratePawnGroup에 parms를 넘기면 parms.points(=share)로 정한 "폰 1명 최대 비용" 안에서만 최솟값을 찾고,
                // 포인트가 너무 낮아 고를 폰이 없으면 float.MaxValue를 돌려줌. 그 값을 포인트로 쓰면 포인트가 줄지 않아 폰 생성이 끝나지 않음.
                // → parms 없이(게임이 100000 포인트 기준으로 계산) 최소 포인트를 구하고, 비정상 값이면 그 세력은 건너뜁니다.
                float minPoints = MinPointsFor(source);
                if (minPoints < 0f)
                {
                    Log.Warning("[FrontierRaids] Mixed raid: skipped " + source.faction.Name + " (minimum points " + minPoints + ").");
                    continue;
                }

                sourceParms.points = UnityEngine.Mathf.Max(share, minPoints);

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
