using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace FrontierRaids
{
    // 습격 17: 포탑 디펜스. (Royalty 필요: 발전기로 Royalty '불안정한 동력 전지' UnstablePowerCell 사용)
    // 2026-12-21 사용자 요구·결정:
    //   - 공성 가능한 적대 세력(canSiege)의 건설 가능한 폰 2~5명이 가장자리 드롭 포드로 옴. 남는 포인트로 더 뽑지 않음.
    //   - 바닐라 박격포 공성(LordJob_Siege)의 건설 AI를 그대로 쓰고, 박격포 대신 15×15 안에 발전기 1 + 미니 포탑 4 + 매립 전선(+ 모래주머니).
    //   - (진행 수정) 습격 발생 후 3시간마다 추가 자원(강철·부품·천, 발전기 1)을 받아 발전기 + 포탑 + 매립 전선 + 모래주머니를 지음. 총 2회.
    //   - (진행 수정) 발생 1일 뒤 발전기를 들고 퇴각. 공격받아도 돌격하지 않음(LordJob_TurretSiege). 모두 죽으면 추가 자원 없음.
    //   - (진행 수정) 모래주머니는 각 미니 포탑 둘레 8칸. 설치 못 하는 칸은 생략.
    //   - 보상: 처음 내려올 때 고급 부품 1개를 함께 떨어뜨림.
    // [해석] 발전기는 설치 대신 건설 담당이 자리에 도착하면(또는 2시간 뒤) 그 자리에 바로 놓임(RaidPawnTask_TurretDefense).
    // [해석] 추가 자원 1회당 포탑 4기.
    public class IncidentWorker_RaidTurretDefense : IncidentWorker_FrontierRaid
    {
        public const string GeneratorDefName = "UnstablePowerCell";
        private static readonly IntRange PawnCountRange = new IntRange(2, 5);

        // 공성 로드가 공성 자리에 도착해 설계도를 깔 때(LordToil_Siege.Init) 습격 17의 로드면 켜짐(Patch_LordToil_Siege_Init).
        public static bool placingTurretDefense;
        public static IntVec3 lastSiegeCenter = IntVec3.Invalid;
        // 습격 17 실행 중 공성 로드를 만들 때 켜짐 → 돌격하지 않는 LordJob_TurretSiege로 바꿈(Patch_RaidStrategyWorker_Siege_MakeLordJob).
        public static bool makingTurretSiege;

        private Faction raidFaction;
        private List<Pawn> arrivedPawns;

        // 2026-12-31 사용자 결정: 건설 담당과 별도로 습격 점수에 비례하는 호위대. 처음 30%, 보급 때마다 15%(RaidPawnTask_TurretDefense).
        public const float FirstGuardPointsFactor = 0.3f;
        public const float ReinforceGuardPointsFactor = 0.15f;
        private float raidPoints;
        private readonly List<Pawn> guardPawns = new List<Pawn>();

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (DefDatabase<ThingDef>.GetNamedSilentFail(GeneratorDefName) == null)
            {
                return false;
            }

            if (parms.faction == null || !FactionCanBeGroupSource(parms.faction, parms, false))
            {
                parms.faction = FrontierRaidUtility.RandomHostileHumanlikeFaction(this, parms);
            }

            if (parms.faction == null)
            {
                return false;
            }

            parms.raidStrategy = DefDatabase<RaidStrategyDef>.GetNamedSilentFail("Siege");
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeDrop;
            raidFaction = parms.faction;
            arrivedPawns = null;
            raidPoints = parms.points; // 게임이 공성 전략 계수로 줄이기 전의 습격 점수
            guardPawns.Clear();
            Patch_PawnGroupMakerUtility_GeneratePawns.replaceGenerator = GenerateRaidPawns;
            makingTurretSiege = true;
            bool result;
            try
            {
                result = base.TryExecuteWorker(parms);
            }
            finally
            {
                Patch_PawnGroupMakerUtility_GeneratePawns.replaceGenerator = null;
                makingTurretSiege = false;
                raidFaction = null;
            }

            // 로드는 PostProcessSpawnedPawns 다음(MakeLords)에 만들어지므로 여기서 등록합니다.
            Map map = parms.target as Map;
            if (result && map != null && arrivedPawns != null && arrivedPawns.Count > 0)
            {
                Lord lord = arrivedPawns.Select(p => p.GetLord()).FirstOrDefault(l => l != null);
                FrontierRaidUtility.RaidComp(map).AddTask(new RaidPawnTask_TurretDefense
                {
                    pawn = arrivedPawns[0], lord = lord, center = IntVec3.Invalid, raidPoints = raidPoints
                });
                if (lord?.LordJob is LordJob_TurretSiege siegeJob)
                {
                    foreach (Pawn guard in guardPawns)
                    {
                        siegeJob.AddGuard(guard);
                    }
                }

                // 보상: 고급 부품 1개를 습격자가 내린 곳 근처에 함께 떨어뜨림.
                IntVec3 drop = parms.spawnCenter.IsValid ? parms.spawnCenter : DropCellFinder.FindRaidDropCenterDistant(map);
                Thing advanced = ThingMaker.MakeThing(ThingDefOf.ComponentSpacer);
                DropPodUtility.DropThingsNear(drop, map, new[] { advanced }, 110, false, false, false, false, true, null);
            }

            arrivedPawns = null;
            guardPawns.Clear();
            return result;
        }

        // 바닐라 공성 문장("박격포로 정착지에 피해를 줄 작정…")은 빼고 습격 17 문구만 씁니다(2026-12-21 사용자 요청).
        protected override string GetLetterText(IncidentParms parms, List<Pawn> pawns)
        {
            string text = base.GetLetterText(parms, pawns);
            string strategyText = parms.raidStrategy?.arrivalTextEnemy;
            if (!strategyText.NullOrEmpty())
            {
                text = text.Replace("\n\n" + strategyText, "");
            }

            return text;
        }

        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate)
        {
            return base.FactionCanBeGroupSource(f, parms, desperate) && f.def.humanlikeFaction && f.def.canSiege;
        }

        public override bool TryResolveRaidArriveMode(IncidentParms parms)
        {
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeDrop;
            return true;
        }

        public override void ResolveRaidArriveMode(IncidentParms parms)
        {
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeDrop;
        }

        // 건설할 수 있고 싸울 수 있는 폰만 2~5명. 편성을 몇 번 다시 뽑아 모자란 인원을 채웁니다.
        private List<Pawn> GenerateRaidPawns(PawnGroupMakerParms groupParms)
        {
            if (groupParms?.faction == null || groupParms.faction != raidFaction || groupParms.groupKind != PawnGroupKindDefOf.Combat)
            {
                return null;
            }

            int wanted = PawnCountRange.RandomInRange;
            List<Pawn> kept = new List<Pawn>();
            // 2026-12-21 사용자 결정(속도): 편성 전체 폰을 만들지 않고, 게임과 같은 방법으로 고른 편성 순서대로
            // 필요한 인원이 찰 때까지만 폰을 만듭니다(포인트가 커도 빠름, 뽑히는 종류는 같음).
            for (int attempt = 0; attempt < 4 && kept.Count < wanted; attempt++)
            {
                List<PawnGenOptionWithXenotype> options;
                try
                {
                    options = Patch_PawnGroupMakerUtility_GeneratePawns.ChooseOptions(groupParms);
                }
                catch (System.Exception e)
                {
                    Log.Warning("[FrontierRaids] Turret defense raid: failed to choose pawns: " + e.Message);
                    break;
                }

                if (options == null)
                {
                    break;
                }

                foreach (PawnGenOptionWithXenotype option in options)
                {
                    if (kept.Count >= wanted)
                    {
                        break;
                    }

                    if (option.Option?.kind?.RaceProps?.Humanlike != true)
                    {
                        continue; // 동물·메카노이드는 만들지도 않음
                    }

                    Pawn p = Patch_PawnGroupMakerUtility_GeneratePawns.GenerateFromOption(option, groupParms);
                    if (p == null)
                    {
                        continue;
                    }

                    if (!p.WorkTypeIsDisabled(WorkTypeDefOf.Construction) && !p.WorkTagIsDisabled(WorkTags.Violent))
                    {
                        kept.Add(p);
                    }
                    else
                    {
                        Patch_PawnGroupMakerUtility_GeneratePawns.DiscardUnusedPawn(p, kept);
                    }
                }
            }

            if (kept.Count == 0)
            {
                return null;
            }

            if (raidPoints <= 0f)
            {
                raidPoints = groupParms.points;
            }

            guardPawns.Clear();
            guardPawns.AddRange(GenerateGuards(groupParms.faction, groupParms.tile, raidPoints * FirstGuardPointsFactor, groupParms));
            kept.AddRange(guardPawns);
            return kept;
        }

        // 호위대를 포인트만큼 만듭니다. 포인트가 편성 최소치보다 낮으면 1명만 만듭니다.
        public static List<Pawn> GenerateGuards(Faction faction, RimWorld.Planet.PlanetTile tile, float points, PawnGroupMakerParms template = null)
        {
            List<Pawn> guards = IncidentWorker_RaidRebelNoble.GenerateFighters(faction, tile, points, template);
            if (guards.Count == 0)
            {
                Pawn single = IncidentWorker_RaidRebelNoble.GenerateSingleFighter(faction, tile);
                if (single != null)
                {
                    guards.Add(single);
                }
            }

            return guards;
        }

        public const string TurretPackDefName = "Apparel_PackTurret";

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            arrivedPawns = pawns.ToList();

            // 2026-12-21 사용자 결정: Anomaly가 켜져 있으면 포탑 배낭을 소지품에 가져와, 공성 자리에 도착하면 먼저 펼치고 그다음 발전기를 놓음.
            // [해석] 건설 담당마다 1개씩, 호위대는 제외(RaidPawnTask_TurretDefense.DeployTurretPacks).
            ThingDef packDef = ModsConfig.AnomalyActive ? DefDatabase<ThingDef>.GetNamedSilentFail(TurretPackDefName) : null;
            if (packDef != null)
            {
                foreach (Pawn pawn in pawns.Where(p => !guardPawns.Contains(p)))
                {
                    pawn.inventory?.innerContainer.TryAdd(ThingMaker.MakeThing(packDef));
                }
            }
        }

        // 15×15(중심에서 ±7칸) 안의 단계별 배치. 0단계는 첫 건설, 1·2단계는 추가 자원.
        // 발전기는 매립 전선 줄(z=0, x=0, x=±5) 위를 피해 전선 옆 칸에 둡니다(같은 칸에 전송 건물 둘 → 전력망 경고, 2026-12-21 수정).
        public static readonly IntVec3[] GeneratorOffsets = { new IntVec3(0, 0, 0), new IntVec3(1, 0, 1), new IntVec3(-1, 0, -1) };

        public static readonly IntVec3[][] TurretOffsets =
        {
            new[] { new IntVec3(5, 0, 5), new IntVec3(-5, 0, 5), new IntVec3(5, 0, -5), new IntVec3(-5, 0, -5) },
            new[] { new IntVec3(0, 0, 6), new IntVec3(0, 0, -6), new IntVec3(6, 0, 0), new IntVec3(-6, 0, 0) },
            new[] { new IntVec3(3, 0, 3), new IntVec3(-3, 0, 3), new IntVec3(3, 0, -3), new IntVec3(-3, 0, -3) }
        };

        // 발전기에서 포탑 근처까지 매립 전선. 미니 포탑은 6칸 안의 전선에 자동으로 연결됩니다.
        public static IEnumerable<IntVec3> ConduitOffsets(int stage)
        {
            if (stage == 0)
            {
                for (int i = 1; i <= 5; i++)
                {
                    yield return new IntVec3(i, 0, 0);
                    yield return new IntVec3(-i, 0, 0);
                }

                foreach (int sx in new[] { 5, -5 })
                {
                    for (int j = 1; j <= 4; j++)
                    {
                        yield return new IntVec3(sx, 0, j);
                        yield return new IntVec3(sx, 0, -j);
                    }
                }
            }
            else if (stage == 1)
            {
                for (int j = 1; j <= 5; j++)
                {
                    yield return new IntVec3(0, 0, j);
                    yield return new IntVec3(0, 0, -j);
                }
            }
        }

        // 한 단계의 포탑·전선·모래주머니 설계도를 깝니다(발전기는 RaidPawnTask_TurretDefense가 직접 놓음).
        // 2026-12-21 사용자 결정: 모래주머니는 각 미니 포탑 둘레 8칸을 감싸고, 설치할 수 없는 칸은 생략.
        public static List<Blueprint> PlaceStageBlueprints(int stage, IntVec3 center, Map map, Faction faction)
        {
            List<Blueprint> placed = new List<Blueprint>();
            ThingDef turret = DefDatabase<ThingDef>.GetNamedSilentFail("Turret_MiniTurret");
            ThingDef conduit = DefDatabase<ThingDef>.GetNamedSilentFail("HiddenConduit");
            ThingDef sandbags = DefDatabase<ThingDef>.GetNamedSilentFail("Sandbags");
            List<IntVec3> turretCells = new List<IntVec3>();
            if (turret != null && stage < TurretOffsets.Length)
            {
                foreach (IntVec3 offset in TurretOffsets[stage])
                {
                    if (TryPlace(turret, center + offset, map, faction, placed))
                    {
                        turretCells.Add(center + offset);
                    }
                }
            }

            if (conduit != null)
            {
                foreach (IntVec3 offset in ConduitOffsets(stage))
                {
                    TryPlace(conduit, center + offset, map, faction, placed);
                }
            }

            if (sandbags != null)
            {
                foreach (IntVec3 turretCell in turretCells)
                {
                    foreach (IntVec3 around in GenAdj.AdjacentCells)
                    {
                        TryPlace(sandbags, turretCell + around, map, faction, placed);
                    }
                }
            }

            return placed;
        }

        private static bool TryPlace(ThingDef def, IntVec3 cell, Map map, Faction faction, List<Blueprint> placed)
        {
            if (!cell.InBounds(map) || !GenConstruct.CanPlaceBlueprintAt(def, cell, Rot4.North, map, false, null, null, null, false, false, false).Accepted)
            {
                return false;
            }

            // 모래주머니는 천(바닐라 공성과 같음), 그 밖의 재료가 필요한 건물은 강철.
            ThingDef stuff = !def.MadeFromStuff ? null : def.defName == "Sandbags" ? ThingDefOf.Cloth : ThingDefOf.Steel;
            Blueprint bp = GenConstruct.PlaceBlueprintForBuild(def, cell, map, Rot4.North, faction, stuff, null, null, true);
            if (bp != null)
            {
                placed.Add(bp);
            }

            return bp != null;
        }
    }

    // 공성 로드가 공성 자리에 도착해 설계도를 까는 순간(LordToil_Siege.Init). 습격 17의 로드이면 배치를 바꾸고 중심을 작업에 알려 줍니다.
    [HarmonyPatch(typeof(LordToil_Siege), nameof(LordToil_Siege.Init))]
    // 2026-12-21 사용자 테스트 수정: 가끔 박격포를 지음 → 진행 작업이 없어도 습격 17 로드(LordJob_TurretSiege)면 항상 포탑으로 바꿈.
    public static class Patch_LordToil_Siege_Init
    {
        public static void Prefix(LordToil_Siege __instance, out bool __state)
        {
            __state = false;
            Lord lord = __instance.lord;
            Map map = lord?.Map;
            if (map == null)
            {
                return;
            }

            MapComponent_FrontierRaids comp = FrontierRaidUtility.RaidComp(map);
            if (lord.LordJob is LordJob_TurretSiege || comp.Tasks.OfType<RaidPawnTask_TurretDefense>().Any(t => t.lord == lord))
            {
                __state = true;
                IncidentWorker_RaidTurretDefense.placingTurretDefense = true;
                IncidentWorker_RaidTurretDefense.lastSiegeCenter = IntVec3.Invalid;
            }
        }

        public static void Postfix(LordToil_Siege __instance, bool __state)
        {
            if (!__state)
            {
                return;
            }

            IncidentWorker_RaidTurretDefense.placingTurretDefense = false;

            // 2026-12-21 사용자 결정: 건설 가능한 습격자를 전부 건설에 투입(바닐라는 일부만 건설, 나머지는 방어).
            // 호위대는 Patch_LordToil_Siege_GuardNotBuilder에서 건설 담당 후보에서 빠집니다(2026-12-31).
            if (__instance.data is LordToilData_Siege data)
            {
                data.desiredBuilderFraction = 1f;
            }

            IntVec3 center = IncidentWorker_RaidTurretDefense.lastSiegeCenter;
            Map map = __instance.lord?.Map;
            if (!center.IsValid || map == null)
            {
                return;
            }

            MapComponent_FrontierRaids comp = FrontierRaidUtility.RaidComp(map);
            RaidPawnTask_TurretDefense task = comp.Tasks.OfType<RaidPawnTask_TurretDefense>().FirstOrDefault(t => t.lord == __instance.lord);
            if (task == null)
            {
                // 진행 작업이 먼저 끝났으면 다시 만들어 발전기·추가 자원도 이어서 진행합니다.
                Pawn any = __instance.lord.ownedPawns.FirstOrDefault();
                if (any == null)
                {
                    return;
                }

                task = new RaidPawnTask_TurretDefense { pawn = any, lord = __instance.lord };
                comp.AddTask(task);
            }

            task.center = center;
        }
    }

    // 습격 17 호위대는 건설 담당이 되지 않습니다(2026-12-31).
    [HarmonyPatch(typeof(LordToil_Siege), "CanBeBuilder")]
    public static class Patch_LordToil_Siege_GuardNotBuilder
    {
        public static void Postfix(Pawn p, ref bool __result)
        {
            if (__result && p?.GetLord()?.LordJob is LordJob_TurretSiege job && job.IsGuard(p))
            {
                __result = false;
            }
        }
    }

    // 습격 17 호위대는 공성 중심 대신 건설 구역 바깥의 자기 자리를 지킵니다(2026-12-31 사용자 결정: 건설을 막지 않게).
    [HarmonyPatch(typeof(LordToil_Siege), "SetAsDefender")]
    public static class Patch_LordToil_Siege_GuardPost
    {
        public static void Postfix(LordToil_Siege __instance, Pawn p)
        {
            Map map = __instance.lord?.Map;
            if (map == null || p?.mindState?.duty == null || !(__instance.lord.LordJob is LordJob_TurretSiege job) || !job.IsGuard(p))
            {
                return;
            }

            IntVec3 post = job.PostFor(p, __instance.FlagLoc, map);
            if (post.IsValid)
            {
                p.mindState.duty = new PawnDuty(DutyDefOf.Defend, post, LordJob_TurretSiege.GuardFightRadius)
                {
                    wanderRadius = LordJob_TurretSiege.GuardWanderRadius
                };
            }
        }
    }

    // 공성 로드가 박격포·모래주머니 설계도를 깔 때, 습격 17이면 포탑 디펜스 0단계 설계도(포탑 둘레 모래주머니 포함)로 바꿉니다.
    // 공성 로드는 깔린 설계도의 재료만큼 자원을 드롭 포드로 떨어뜨리므로 강철·부품·천이 자동으로 옵니다.
    [HarmonyPatch(typeof(SiegeBlueprintPlacer), nameof(SiegeBlueprintPlacer.PlaceBlueprints))]
    public static class Patch_SiegeBlueprintPlacer_PlaceBlueprints
    {
        public static bool Prefix(IntVec3 placeCenter, Map map, Faction placeFaction, ref IEnumerable<Blueprint> __result)
        {
            if (!IncidentWorker_RaidTurretDefense.placingTurretDefense)
            {
                return true;
            }

            IncidentWorker_RaidTurretDefense.lastSiegeCenter = placeCenter;
            __result = IncidentWorker_RaidTurretDefense.PlaceStageBlueprints(0, placeCenter, map, placeFaction);
            return false;
        }
    }

    // 습격 17 실행 중 만들어지는 공성 로드를 돌격하지 않는 LordJob_TurretSiege로 바꿉니다. 일반 공성 습격은 그대로.
    [HarmonyPatch(typeof(RaidStrategyWorker_Siege), "MakeLordJob")]
    public static class Patch_RaidStrategyWorker_Siege_MakeLordJob
    {
        public static void Postfix(ref LordJob __result)
        {
            if (!IncidentWorker_RaidTurretDefense.makingTurretSiege || !(__result is LordJob_Siege siege) || siege is LordJob_TurretSiege)
            {
                return;
            }

            Traverse t = Traverse.Create(siege);
            __result = new LordJob_TurretSiege(t.Field("faction").GetValue<Faction>(), t.Field("siegeSpot").GetValue<IntVec3>(),
                t.Field("blueprintPoints").GetValue<float>());
        }
    }
}
