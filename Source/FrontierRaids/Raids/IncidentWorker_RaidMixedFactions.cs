using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 9: 숨은 고정 적대 세력(혼합 습격대) 하나를 재사용하는 혼합 습격.
    // 플레이어·곤충·이 숨은 세력을 뺀, 전투 편성이 있는 모든 세력 중 2개~전부(랜덤)가 참여합니다(적대 여부 무관).
    // Anomaly 존재 세력은 Combat 편성이 없어 괴물 편성(살덩이 괴물, 망자 등) 중 하나를 씁니다.
    // 포인트는 참여 세력끼리 균등 분배하고, 폰은 각 세력의 기본 습격 편성으로 만든 뒤 숨은 세력 소속으로 옮깁니다.
    // 참여 가능한 세력이 1개 이하면 게임 기본 습격(전체 포인트)으로 대신합니다.
    public class IncidentWorker_RaidMixedFactions : IncidentWorker_FrontierRaid
    {
        private const string MixedFactionDefName = "FrontierRaids_MixedHorde";
        private const string MetalhorrorKind = "Metalhorrors";

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            FactionDef mixedDef = DefDatabase<FactionDef>.GetNamedSilentFail(MixedFactionDefName);
            List<MixedRaidSource> candidates = FindSources(mixedDef);
            if (mixedDef == null || candidates.Count <= 1)
            {
                return FireVanillaRaid(parms);
            }

            int count = Rand.RangeInclusive(2, candidates.Count);
            List<MixedRaidSource> chosen = candidates.InRandomOrder().Take(count).ToList();

            // 2026-12-21 사용자 결정: 나눈 포인트가 최소 편성 포인트보다 작은 세력은 뺍니다.
            // 빼면 나머지 몫이 커지므로 더 뺄 세력이 없을 때까지 반복. 남은 세력이 1개 이하면 전체 포인트로 게임 기본 습격.
            RemoveUnaffordableSources(chosen, parms.points);
            if (chosen.Count <= 1)
            {
                return FireVanillaRaid(parms);
            }

            Faction mixed = GetOrCreateMixedFaction(mixedDef);
            parms.faction = mixed;

            Patch_PawnGroupMakerUtility_GeneratePawns.mixedFaction = mixed;
            Patch_PawnGroupMakerUtility_GeneratePawns.mixedSources = chosen;
            try
            {
                bool ok = base.TryExecuteWorker(parms);
                if (ok)
                {
                    Messages.Message(def.LabelCap + ": " + string.Join(", ", chosen.Select(s => s.faction.Name)),
                        MessageTypeDefOf.ThreatBig, false);
                }

                return ok;
            }
            finally
            {
                Patch_PawnGroupMakerUtility_GeneratePawns.mixedSources = null;
                Patch_PawnGroupMakerUtility_GeneratePawns.mixedFaction = null;
            }
        }

        private static bool FireVanillaRaid(IncidentParms parms)
        {
            IncidentParms fallback = new IncidentParms
            {
                target = parms.target,
                points = parms.points,
                forced = true,
                // 엔딩 습격이 정한 진입 방식·위치(가장자리 걸어서 진입)를 그대로 넘김(2026-12-21).
                raidArrivalMode = parms.raidArrivalMode,
                spawnCenter = parms.spawnCenter
            };
            return IncidentDefOf.RaidEnemy.Worker.TryExecute(fallback);
        }

        private static void RemoveUnaffordableSources(List<MixedRaidSource> chosen, float totalPoints)
        {
            bool removed = true;
            while (removed && chosen.Count > 1)
            {
                float share = totalPoints / chosen.Count;
                removed = chosen.RemoveAll(s =>
                {
                    float min = Patch_PawnGroupMakerUtility_GeneratePawns.MinPointsFor(s);
                    return min < 0f || min > share;
                }) > 0;
            }
        }

        private static List<MixedRaidSource> FindSources(FactionDef mixedDef)
        {
            List<MixedRaidSource> result = new List<MixedRaidSource>();
            foreach (Faction faction in Find.FactionManager.AllFactions)
            {
                if (faction.IsPlayer || faction.defeated || faction.def == mixedDef || faction.def == FactionDefOf.Insect
                    || faction.def.pawnGroupMakers.NullOrEmpty())
                {
                    continue;
                }

                PawnGroupKindDef kind = null;
                if (faction.def.pawnGroupMakers.Any(m => m.kindDef == PawnGroupKindDefOf.Combat))
                {
                    kind = PawnGroupKindDefOf.Combat;
                }
                else if (ModsConfig.AnomalyActive && faction.def == FactionDefOf.Entities)
                {
                    // 금속공포(Metalhorrors)는 다른 폰 몸 안에 숨는 괴물이라 습격 편성에서 뺍니다.
                    kind = faction.def.pawnGroupMakers
                        .Select(m => m.kindDef)
                        .Where(k => k != null && k.defName != MetalhorrorKind)
                        .Distinct()
                        .RandomElementWithFallback();
                }

                if (kind != null)
                {
                    result.Add(new MixedRaidSource { faction = faction, groupKind = kind });
                }
            }

            return result;
        }

        private static Faction GetOrCreateMixedFaction(FactionDef mixedDef)
        {
            Faction faction = Find.FactionManager.FirstFactionOfDef(mixedDef);
            if (faction != null)
            {
                return faction;
            }

            faction = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(mixedDef, default, true));
            Find.FactionManager.Add(faction);
            return faction;
        }

        // 섞인 무리라 공성·잠입 같은 전략 대신 바로 공격하는 전략으로 고정합니다.
        public override void ResolveRaidStrategy(IncidentParms parms, PawnGroupKindDef groupKind)
        {
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
        }
    }
}
