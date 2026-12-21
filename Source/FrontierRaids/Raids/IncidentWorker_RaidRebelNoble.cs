using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 16: 반란 제국군 귀족 습격. (Royalty 필요)
    // 2026-12-21 사용자 요구: 세력 없는(제국과 무관한) 적대 귀족이 와서 셔틀로 호위대를 부르는 습격.
    //   제국이 동맹이어도 발생하도록, 제국 폰 종류·칭호를 빌려 쓰는 숨은 적대 세력 "반란 제국군"(FrontierRaids_RebelEmpire)으로 보냄.
    //   초능력은 정착민이 쉽게 죽어서 쓰지 않음 → 귀족의 사이링크·사이캐스트를 지움.
    // [해석] 귀족 1명(기사·집정관·남작 중 하나) + 포인트 40%의 호위가 가장자리에서 걸어 들어옴.
    //   귀족이 다치거나(부상) 도착 6시간이 지나면 한 번, 나머지 60% 포인트의 호위대를 셔틀로 귀족 근처에 내림.
    //   귀족이 그 전에 쓰러지거나 죽으면 호위대는 오지 않음(RaidPawnTask_NobleCallEscort).
    public class IncidentWorker_RaidRebelNoble : IncidentWorker_FrontierRaid
    {
        public const string RebelFactionDefName = "FrontierRaids_RebelEmpire";
        private const float ArrivalPointsFraction = 0.4f;
        // 2026-12-21 사용자 결정: 셔틀 호위대는 포인트의 30%, 최대 20명. 남는 30%는 쓰지 않음 [해석: 인원을 줄이려는 요청].
        private const float EscortPointsFraction = 0.3f;
        public const int MaxEscorts = 20;
        public const int MinEscorts = 3; // 2026-12-21 사용자 결정: 셔틀 호위대 최소 3명(포인트가 모자라도 채움)

        private static readonly (string kind, float weight)[] NobleKinds =
        {
            ("Empire_Royal_Knight", 3f),
            ("Empire_Royal_Praetor", 2f),
            ("Empire_Royal_Baron", 1f)
        };

        private Faction raidFaction;
        private Pawn noble;
        private float escortPoints;

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Faction faction = GetOrCreateRebelFaction();
            if (faction == null)
            {
                return false;
            }

            parms.faction = faction;
            // 포인트가 낮으면 쓸 수 있는 전략이 없어 게임이 오류를 내므로, 바로 공격을 미리 정합니다(2026-12-21 낮은 포인트 오류 수정).
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
            raidFaction = faction;
            noble = null;
            escortPoints = parms.points * EscortPointsFraction;
            Patch_PawnGroupMakerUtility_GeneratePawns.replaceGenerator = GenerateRaidPawns;
            try
            {
                return base.TryExecuteWorker(parms);
            }
            finally
            {
                Patch_PawnGroupMakerUtility_GeneratePawns.replaceGenerator = null;
                raidFaction = null;
                noble = null;
            }
        }

        // 엔딩 습격 등에서 세력을 지정해도 이 습격은 항상 반란 제국군으로 옵니다.
        protected override bool TryResolveRaidFaction(IncidentParms parms)
        {
            parms.faction = GetOrCreateRebelFaction();
            return parms.faction != null;
        }

        public override bool TryResolveRaidArriveMode(IncidentParms parms)
        {
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            return true;
        }

        public override void ResolveRaidArriveMode(IncidentParms parms)
        {
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
        }

        public static Faction GetOrCreateRebelFaction()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(RebelFactionDefName);
            if (def == null)
            {
                return null;
            }

            Faction faction = Find.FactionManager.FirstFactionOfDef(def);
            if (faction == null)
            {
                faction = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def, default, true));
                Find.FactionManager.Add(faction);
            }

            return faction;
        }

        // 이 습격 세력의 전투 편성이면: 귀족 1명 + (포인트 40% - 귀족 몫)의 일반 호위.
        private List<Pawn> GenerateRaidPawns(PawnGroupMakerParms groupParms)
        {
            if (groupParms?.faction == null || groupParms.faction != raidFaction || groupParms.groupKind != PawnGroupKindDefOf.Combat)
            {
                return null;
            }

            PawnKindDef kind = NobleKinds
                .Select(k => (def: DefDatabase<PawnKindDef>.GetNamedSilentFail(k.kind), k.weight))
                .Where(k => k.def != null)
                .RandomElementByWeightWithFallback(k => k.weight).def;
            if (kind == null)
            {
                return null;
            }

            Pawn generated;
            try
            {
                generated = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, groupParms.faction, PawnGenerationContext.NonPlayer,
                    groupParms.tile, mustBeCapableOfViolence: true));
            }
            catch (System.Exception e)
            {
                Log.Warning("[FrontierRaids] Rebel noble raid: failed to generate noble: " + e.Message);
                return null;
            }

            RemovePsychicPowers(generated);

            // 2026-12-21 사용자 요청: 귀족이 사이링크 뉴로포머(초능력 증폭기, ThingDef PsychicAmplifier) 1개를 소지하고 옴.
            //   쓰러뜨리면 얻는 보상. 귀족 본인의 사이캐스트는 그대로 지운 상태.
            ThingDef neuroformer = DefDatabase<ThingDef>.GetNamedSilentFail("PsychicAmplifier");
            if (neuroformer != null && generated.inventory != null)
            {
                generated.inventory.innerContainer.TryAdd(ThingMaker.MakeThing(neuroformer));
            }

            noble = generated;
            List<Pawn> result = new List<Pawn> { generated };

            float arrivalPoints = groupParms.points * ArrivalPointsFraction - kind.combatPower;
            float min = groupParms.faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null);
            if (arrivalPoints > 0f && !float.IsInfinity(min) && min <= arrivalPoints)
            {
                result.AddRange(GenerateFighters(groupParms.faction, groupParms.tile, arrivalPoints, groupParms));
            }

            return result;
        }

        public static List<Pawn> GenerateFighters(Faction faction, RimWorld.Planet.PlanetTile tile, float points, PawnGroupMakerParms template = null)
        {
            PawnGroupMakerParms parms = new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                tile = tile,
                faction = faction,
                points = points,
                generateFightersOnly = true
            };
            if (template != null)
            {
                parms.raidStrategy = template.raidStrategy;
                parms.dontUseSingleUseRocketLaunchers = template.dontUseSingleUseRocketLaunchers;
                parms.raidAgeRestriction = template.raidAgeRestriction;
            }

            // 포인트가 편성 최소치보다 낮으면 게임이 오류 로그를 남기므로 미리 건너뜁니다(2026-12-21 낮은 포인트 오류 수정).
            float min = faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, parms);
            if (float.IsInfinity(min) || points < min)
            {
                return new List<Pawn>();
            }

            try
            {
                return PawnGroupMakerUtility.GeneratePawns(parms, false).ToList();
            }
            catch (System.Exception e)
            {
                Log.Warning("[FrontierRaids] Rebel noble raid: failed to generate escorts: " + e.Message);
                return new List<Pawn>();
            }
        }

        // 모자란 호위병을 세력의 전투 편성에 있는 전투원 종류에서 하나씩 만듭니다(셔틀 최소 인원용).
        public static Pawn GenerateSingleFighter(Faction faction, RimWorld.Planet.PlanetTile tile)
        {
            List<PawnGenOption> options = faction.def.pawnGroupMakers?
                .Where(m => m.kindDef == PawnGroupKindDefOf.Combat)
                .SelectMany(m => m.options)
                .Where(o => o.kind != null && o.kind.isFighter)
                .ToList();
            if (options == null || options.Count == 0)
            {
                return null;
            }

            PawnKindDef kind = options.RandomElementByWeight(o => o.selectionWeight).kind;
            try
            {
                return PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, tile,
                    mustBeCapableOfViolence: true));
            }
            catch (System.Exception e)
            {
                Log.Warning("[FrontierRaids] Rebel noble raid: failed to generate escort: " + e.Message);
                return null;
            }
        }

        // 2026-12-21 사용자 결정: 초능력 없음. 칭호로 생긴 사이링크와 사이캐스트를 지웁니다.
        private static void RemovePsychicPowers(Pawn pawn)
        {
            if (pawn.abilities?.abilities != null)
            {
                foreach (Ability ability in pawn.abilities.abilities.Where(a => a.def.IsPsycast).ToList())
                {
                    pawn.abilities.RemoveAbility(ability.def);
                }
            }

            Hediff psylink = pawn.health?.hediffSet?.GetFirstHediffOfDef(HediffDefOf.PsychicAmplifier);
            if (psylink != null)
            {
                pawn.health.RemoveHediff(psylink);
            }
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            if (noble != null && pawns.Contains(noble))
            {
                FrontierRaidUtility.RaidComp(map).MarkNoble(noble); // 아이콘은 이 귀족 1명에게만
                FrontierRaidUtility.RaidComp(map).AddTask(new RaidPawnTask_NobleCallEscort { pawn = noble, escortPoints = escortPoints });
            }
        }
    }
}
