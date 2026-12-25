using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 15: 메크링크를 이식한 적대 메카니터가 메카노이드를 데리고 오는 습격. (Biotech 필요)
    // 2026-12-21 사용자 요구:
    //   - 기지 가치 10만 이상부터 발생(XML minColonyWealth, 스토리텔러 발생만 제한. 설정 창·개발자 메뉴 수동 발생은 제한 없음).
    //   - 메카니터 최대 5명. 메카니터마다 대역폭 6 기준 구성 5개 중 하나를 데려옴.
    //   - 메카니터는 선호색으로 옷 염색, 산성화 장치(DeathAcidifier) 이식.
    //   - 메카니터 분대를 만들고 남은 포인트는 그 세력의 일반 폰으로 채움.
    //   - 가장자리에서 걸어 들어오는 진입만(드롭 포드·중앙 드랍 없음).
    // 세력은 습격 2, 3, 12와 같이 플레이어 적대 인간형 세력 중 균등 랜덤 [해석].
    // 적 메카니터는 게임 규칙상 메카 지휘 기능(정착민 전용)이 없으므로, 메카는 같은 세력 습격자로 함께 움직입니다 [해석].
    public class IncidentWorker_RaidMechanitor : IncidentWorker_FrontierRaid
    {
        public const int MaxMechanitors = 5;
        private const string MechanitorKindDefName = "Mechanitor_Basic";

        // 대역폭 6 기준 구성(2026-12-21 사용자 지정). 대역폭: 밀리터 1, 리져너리 2, 센추리온 5, 사이더 2, 파이크맨 2.
        private static readonly (string kind, int count)[][] Squads =
        {
            new[] { ("Mech_Militor", 6) },
            new[] { ("Mech_Militor", 4), ("Mech_Legionary", 1) },
            new[] { ("Mech_Centurion", 1) }, // 2026-12-21 사용자 변경: 파라메딕 제외(습격 AI는 치료하지 않음)
            new[] { ("Mech_Scyther", 3) },
            new[] { ("Mech_Pikeman", 3) }
        };

        private Faction raidFaction;

        // 이번 습격에서 만든 메카니터와 그 메카(도착 후 RaidPawnTask_MechanitorLink로 등록).
        private readonly List<(Pawn mechanitor, List<Pawn> mechs)> links = new List<(Pawn, List<Pawn>)>();

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (parms.faction == null)
            {
                parms.faction = FrontierRaidUtility.RandomHostileHumanlikeFaction(this, parms);
            }

            raidFaction = parms.faction;
            links.Clear();
            Patch_PawnGroupMakerUtility_GeneratePawns.replaceGenerator = GenerateRaidPawns;
            try
            {
                return base.TryExecuteWorker(parms);
            }
            finally
            {
                Patch_PawnGroupMakerUtility_GeneratePawns.replaceGenerator = null;
                raidFaction = null;
                links.Clear();
            }
        }

        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate)
        {
            return base.FactionCanBeGroupSource(f, parms, desperate) && f.def.humanlikeFaction;
        }

        // 가장자리 걸어 들어오기만 허용.
        // 2026-12-25 사용자 요청: 궤도·소행성(진공 맵)에서도 발생. 게임은 궤도에서 가장자리 수송 포드(EdgeDrop)만 허용하므로
        //   진공 맵에서는 EdgeDrop으로 들어옴(중앙 드랍은 여전히 없음). 메카니터의 진공복은 게임이 맵 타일을 보고 자동으로 입힘.
        public override bool TryResolveRaidArriveMode(IncidentParms parms)
        {
            parms.raidArrivalMode = ArriveModeFor(parms);
            return true;
        }

        public override void ResolveRaidArriveMode(IncidentParms parms)
        {
            parms.raidArrivalMode = ArriveModeFor(parms);
        }

        private static PawnsArrivalModeDef ArriveModeFor(IncidentParms parms)
        {
            Map map = parms.target as Map;
            return map != null && map.Biome.inVacuum ? PawnsArrivalModeDefOf.EdgeDrop : PawnsArrivalModeDefOf.EdgeWalkIn;
        }

        // GeneratePawns 패치에서 호출. 이 습격 세력의 전투 편성일 때만 메카니터 분대 + 남은 포인트의 일반 폰으로 바꿉니다.
        // null을 돌려주면 원래 결과를 그대로 씁니다.
        private List<Pawn> GenerateRaidPawns(PawnGroupMakerParms groupParms)
        {
            if (groupParms?.faction == null || groupParms.faction != raidFaction || groupParms.groupKind != PawnGroupKindDefOf.Combat)
            {
                return null;
            }

            PawnKindDef mechanitorKind = DefDatabase<PawnKindDef>.GetNamedSilentFail(MechanitorKindDefName);
            if (mechanitorKind == null)
            {
                return null;
            }

            // 분대 구성을 먼저 정하고, 포인트가 허락하는 만큼(최소 1, 최대 5) 메카니터를 넣습니다.
            List<(string kind, int count)[]> chosen = new List<(string kind, int count)[]>();
            float used = 0f;
            for (int i = 0; i < MaxMechanitors; i++)
            {
                (string kind, int count)[] squad = Squads.RandomElement();
                float cost = mechanitorKind.combatPower + SquadCost(squad);
                if (chosen.Count > 0 && used + cost > groupParms.points)
                {
                    break;
                }

                chosen.Add(squad);
                used += cost;
            }

            List<Pawn> result = new List<Pawn>();
            foreach ((string kind, int count)[] squad in chosen)
            {
                Pawn mechanitor = TryGeneratePawn(mechanitorKind, groupParms.faction, groupParms.tile);
                if (mechanitor == null)
                {
                    continue;
                }

                PrepareMechanitor(mechanitor);
                result.Add(mechanitor);
                List<Pawn> squadMechs = new List<Pawn>();
                links.Add((mechanitor, squadMechs));
                foreach ((string kindName, int count) in squad)
                {
                    PawnKindDef mechKind = DefDatabase<PawnKindDef>.GetNamedSilentFail(kindName);
                    for (int n = 0; mechKind != null && n < count; n++)
                    {
                        Pawn mech = TryGeneratePawn(mechKind, groupParms.faction, groupParms.tile);
                        if (mech != null)
                        {
                            result.Add(mech);
                            squadMechs.Add(mech);
                        }
                    }
                }
            }

            // 남은 포인트로 일반 폰. 세력의 최소 편성 포인트보다 적게 남으면 추가하지 않습니다.
            float remaining = groupParms.points - used;
            float min = groupParms.faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null);
            if (remaining > 0f && !float.IsInfinity(min) && min <= remaining)
            {
                PawnGroupMakerParms rest = new PawnGroupMakerParms
                {
                    groupKind = groupParms.groupKind,
                    tile = groupParms.tile,
                    faction = groupParms.faction,
                    points = remaining,
                    raidStrategy = groupParms.raidStrategy,
                    generateFightersOnly = groupParms.generateFightersOnly,
                    dontUseSingleUseRocketLaunchers = groupParms.dontUseSingleUseRocketLaunchers,
                    raidAgeRestriction = groupParms.raidAgeRestriction,
                    seed = groupParms.seed
                };

                try
                {
                    result.AddRange(PawnGroupMakerUtility.GeneratePawns(rest, false));
                }
                catch (System.Exception e)
                {
                    Log.Warning("[FrontierRaids] Mechanitor raid: failed to generate extra raiders: " + e.Message);
                }
            }

            return result.Count > 0 ? result : null;
        }

        private static float SquadCost((string kind, int count)[] squad)
        {
            float cost = 0f;
            foreach ((string kindName, int count) in squad)
            {
                PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail(kindName);
                if (kind != null)
                {
                    cost += kind.combatPower * count;
                }
            }

            return cost;
        }

        private static Pawn TryGeneratePawn(PawnKindDef kind, Faction faction, RimWorld.Planet.PlanetTile tile)
        {
            try
            {
                PawnGenerationRequest request = new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer, tile,
                    mustBeCapableOfViolence: kind.RaceProps.Humanlike);
                return PawnGenerator.GeneratePawn(request);
            }
            catch (System.Exception e)
            {
                Log.Warning("[FrontierRaids] Mechanitor raid: failed to generate " + kind.defName + ": " + e.Message);
                return null;
            }
        }

        // 메크링크(없으면 추가)와 산성화 장치를 이식하고, 옷을 선호색으로 염색합니다.
        private static void PrepareMechanitor(Pawn pawn)
        {
            HediffDef mechlink = HediffDefOf.MechlinkImplant;
            if (mechlink != null && !pawn.health.hediffSet.HasHediff(mechlink))
            {
                BodyPartRecord brain = pawn.health.hediffSet.GetBrain();
                if (brain != null)
                {
                    pawn.health.AddHediff(mechlink, brain);
                    GameComponent_RaidEffects.Record(pawn, RaidEffectKind.Hediff, mechlink);
                }
            }

            FrontierRaidUtility.InstallDeathAcidifier(pawn);
            FrontierRaidUtility.DyeApparelFavoriteColor(pawn);
        }

        // 메카니터가 죽으면 메카가 폭주하도록 짝을 등록합니다.
        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            foreach ((Pawn mechanitor, List<Pawn> mechs) in links)
            {
                List<Pawn> arrived = mechs.FindAll(m => pawns.Contains(m));
                if (pawns.Contains(mechanitor))
                {
                    FrontierRaidUtility.RaidComp(map).AddTask(new RaidPawnTask_MechanitorLink { pawn = mechanitor, mechs = arrived });
                }
            }
        }
    }
}
