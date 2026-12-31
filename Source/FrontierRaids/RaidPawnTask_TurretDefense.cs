using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;

namespace FrontierRaids
{
    // 습격 17: 포탑 디펜스 진행 관리.
    // 2026-12-21 사용자 결정(진행 수정):
    //   - 건설 완료 여부와 상관없이 습격 발생 후 3시간마다 추가 자원 + 다음 단계 설계도(발전기 포함). 총 2회.
    //   - 습격 발생 1일 뒤 설치한 발전기를 들고 퇴각. 공격받아도 돌격하지 않음(LordJob_TurretSiege).
    // 0단계 발전기는 건설 담당이 공성 자리에 오면(또는 2시간 뒤) 놓이고, 추가 단계 발전기는 보급 때 바로 놓입니다.
    public class RaidPawnTask_TurretDefense : FrontierRaidPawnTask
    {
        private const int GeneratorFallbackTicks = GenDate.TicksPerHour * 2;
        private const int ResupplyIntervalTicks = GenDate.TicksPerHour * 3;
        private const int RetreatAfterTicks = GenDate.TicksPerDay;
        private const int MaxResupplies = 2;

        public Lord lord;
        public IntVec3 center;
        public float raidPoints; // 증원 호위대 계산용(이전 세이브는 0 → 증원 없음)
        private int stage;
        private bool generatorPlaced;
        private int stageStartTick = -1;
        private List<Thing> generators = new List<Thing>();
        private Map lastMap; // 끝날 때 청사진 정리용(저장 안 함, 틱마다 채움)
        private Faction raidFaction;

        // 2026-12-21 사용자 요청: 습격 세력이 전멸하거나 도망가면(작업이 끝나면) 남은 청사진을 지웁니다.
        public override void Finish()
        {
            Faction faction = raidFaction ?? lord?.faction ?? pawn?.Faction;
            lastMap = lastMap ?? lord?.Map ?? Find.CurrentMap; // 불러온 직후 바로 끝나는 경우
            if (lastMap == null || !center.IsValid || faction == null)
            {
                return;
            }

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, 9f, true))
            {
                if (!cell.InBounds(lastMap))
                {
                    continue;
                }

                List<Thing> things = cell.GetThingList(lastMap);
                for (int i = things.Count - 1; i >= 0; i--)
                {
                    if (things[i] is Blueprint && things[i].Faction == faction)
                    {
                        things[i].Destroy(DestroyMode.Cancel);
                    }
                }
            }
        }

        public override bool RunAfterDeath => true;

        public override bool TickTask(Map map)
        {
            lastMap = map;
            if (raidFaction == null)
            {
                raidFaction = lord?.faction ?? pawn?.Faction;
            }

            if (Find.TickManager.TicksGame % 120 != 0)
            {
                return false;
            }

            if (lord == null && pawn != null && !pawn.Dead)
            {
                lord = pawn.GetLord();
            }

            if (lord == null || !map.lordManager.lords.Contains(lord))
            {
                return lord != null || TicksSinceCreated > GenDate.TicksPerDay;
            }

            List<Pawn> alive = lord.ownedPawns.Where(p => p.Spawned && !p.Dead && !p.Downed).ToList();
            if (alive.Count == 0)
            {
                return true;
            }

            LordJob_TurretSiege siegeJob = lord.LordJob as LordJob_TurretSiege;
            List<Pawn> builders = alive.Where(p => siegeJob == null || !siegeJob.IsGuard(p)).ToList();

            // 발생 1일 뒤: 발전기를 들고 퇴각(건설 담당이 먼저 듦).
            if (TicksSinceCreated >= RetreatAfterTicks)
            {
                Retreat(map, builders.Concat(alive.Except(builders)).ToList());
                return true;
            }

            // 공성 자리로 이동 중(중심은 LordToil_Siege.Init 패치가 채움). 이동 중 공격받아 제자리 방어로 바뀌어도 기다립니다.
            if (!center.IsValid)
            {
                return lord.CurLordToil is LordToil_ExitMap;
            }

            if (!(lord.CurLordToil is LordToil_Siege))
            {
                return true;
            }

            if (stageStartTick < 0)
            {
                stageStartTick = Find.TickManager.TicksGame;
            }

            if (!generatorPlaced)
            {
                bool builderArrived = builders.Any(p => p.Position.InHorDistOf(center, 4f));
                if (builderArrived || Find.TickManager.TicksGame - stageStartTick >= GeneratorFallbackTicks)
                {
                    if (stage == 0)
                    {
                        DeployTurretPacks(map, builders); // Anomaly: 포탑 배낭 먼저
                    }

                    PlaceGenerator(map);
                }
            }

            // 발생 후 3시간마다 보급(건설 완료와 무관). 이동이 늦어 시간이 지났으면 도착한 뒤 한 번에 하나씩.
            // [해석, 2026-12-31] 건설 담당이 모두 죽거나 쓰러져 있으면 보급과 증원이 오지 않습니다.
            if (builders.Count > 0 && stage < MaxResupplies && TicksSinceCreated >= ResupplyIntervalTicks * (stage + 1))
            {
                Resupply(map);
            }

            return false;
        }

        private void PlaceGenerator(Map map)
        {
            generatorPlaced = true;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(IncidentWorker_RaidTurretDefense.GeneratorDefName);
            if (def == null || stage >= IncidentWorker_RaidTurretDefense.GeneratorOffsets.Length)
            {
                return;
            }

            IntVec3 cell = center + IncidentWorker_RaidTurretDefense.GeneratorOffsets[stage];
            if (!CanPutGenerator(cell, map))
            {
                // 자리가 막혔으면 중심 4칸 안에서 건물·설계도·전선이 없는 빈 칸을 찾습니다.
                cell = GenRadial.RadialCellsAround(center, 4f, true).FirstOrDefault(c => CanPutGenerator(c, map));
                if (!cell.IsValid || cell == default)
                {
                    return;
                }
            }

            Thing generator = ThingMaker.MakeThing(def);
            generator.SetFaction(lord.faction);
            GenSpawn.Spawn(generator, cell, map, Rot4.North, WipeMode.VanishOrMoveAside);
            generators.Add(generator);
            FleckMaker.ThrowDustPuffThick(cell.ToVector3Shifted(), map, 2f, UnityEngine.Color.white);
        }

        // 소지품에 포탑 배낭이 있는 습격자마다, 배낭 캡슐을 기지 안 빈 칸(중심 2~6칸)으로 쏘고 배낭을 소모합니다.
        // 캡슐이 떨어지면 쏜 폰의 세력으로 포탑이 생깁니다(습격 5와 같은 방식).
        private void DeployTurretPacks(Map map, List<Pawn> alive)
        {
            List<IntVec3> used = new List<IntVec3>();
            foreach (Pawn p in alive)
            {
                Thing pack = p.inventory?.innerContainer.FirstOrDefault(t => t.def.defName == IncidentWorker_RaidTurretDefense.TurretPackDefName);
                VerbProperties verbProps = pack != null && pack.def.Verbs.Count > 0 ? pack.def.Verbs[0] : null;
                ThingDef projectileDef = verbProps?.defaultProjectile;
                if (projectileDef == null)
                {
                    continue;
                }

                IntVec3 target = GenRadial.RadialCellsAround(center, 6f, true)
                    .Where(c => c.DistanceTo(center) >= 2f && !used.Any(u => u.InHorDistOf(c, 1.5f)) && CanPutGenerator(c, map))
                    .InRandomOrder()
                    .FirstOrDefault();
                if (!target.IsValid || target == default)
                {
                    continue;
                }

                used.Add(target);
                Projectile projectile = (Projectile)GenSpawn.Spawn(projectileDef, p.Position, map);
                projectile.Launch(p, p.DrawPos, target, target, ProjectileHitFlags.IntendedTarget, false, pack, null);
                verbProps.soundCast?.PlayOneShot(new TargetInfo(p.Position, map));
                pack.Destroy();
            }
        }

        // 다른 건물(전선·발전기 포함)이나 설계도·프레임이 없는 서 있을 수 있는 칸만.
        private static bool CanPutGenerator(IntVec3 cell, Map map)
        {
            if (!cell.InBounds(map) || !cell.Standable(map))
            {
                return false;
            }

            List<Thing> things = cell.GetThingList(map);
            for (int i = 0; i < things.Count; i++)
            {
                if (things[i].def.category == ThingCategory.Building || things[i] is Blueprint || things[i] is Frame)
                {
                    return false;
                }
            }

            return true;
        }

        // 다음 단계 설계도(포탑·전선·모래주머니)를 깔고, 그 재료만큼 강철·부품·천을 중심 근처에 떨어뜨리고, 발전기를 놓습니다.
        private void Resupply(Map map)
        {
            if (!generatorPlaced)
            {
                PlaceGenerator(map); // 이전 단계 발전기가 아직이면 먼저
            }

            stage++;
            generatorPlaced = false;
            stageStartTick = Find.TickManager.TicksGame;

            List<Blueprint> blueprints = IncidentWorker_RaidTurretDefense.PlaceStageBlueprints(stage, center, map, lord.faction);
            Dictionary<ThingDef, int> costs = new Dictionary<ThingDef, int>();
            foreach (Blueprint bp in blueprints)
            {
                foreach (ThingDefCountClass cost in bp.TotalMaterialCost())
                {
                    costs.TryGetValue(cost.thingDef, out int have);
                    costs[cost.thingDef] = have + cost.count;
                }
            }

            List<Thing> supplies = new List<Thing>();
            foreach (KeyValuePair<ThingDef, int> pair in costs)
            {
                int left = pair.Value;
                while (left > 0)
                {
                    Thing t = ThingMaker.MakeThing(pair.Key);
                    t.stackCount = System.Math.Min(left, pair.Key.stackLimit);
                    left -= t.stackCount;
                    supplies.Add(t);
                }
            }

            if (supplies.Count > 0)
            {
                DropPodUtility.DropThingsNear(center, map, supplies, 110, false, false, true, false, true, null);
            }

            PlaceGenerator(map);
            DropReinforcements(map);
            Messages.Message("FrontierRaids_TurretDefenseResupply".Translate(lord.faction.Name), new TargetInfo(center, map),
                MessageTypeDefOf.ThreatSmall);
        }

        // 보급 때마다 습격 점수의 15%만큼 호위대가 각자 지킬 자리에 드롭 포드로 내려 무리에 합류합니다(2026-12-31 사용자 결정).
        private void DropReinforcements(Map map)
        {
            if (raidPoints <= 0f || !(lord.LordJob is LordJob_TurretSiege job))
            {
                return;
            }

            List<Pawn> guards = IncidentWorker_RaidTurretDefense.GenerateGuards(lord.faction, map.Tile,
                raidPoints * IncidentWorker_RaidTurretDefense.ReinforceGuardPointsFactor);
            foreach (Pawn guard in guards)
            {
                job.AddGuard(guard);
            }

            foreach (Pawn guard in guards)
            {
                IntVec3 post = job.PostFor(guard, center, map);
                DropPodUtility.DropThingsNear(post.IsValid ? post : center, map, new Thing[] { guard }, 110, false, false, true, false, true, null);
                lord.AddPawn(guard);
            }
        }

        // 발생 1일 뒤 퇴각(2026-12-21 사용자 결정). 남아 있는 발전기는 살아 있는 습격자가 나눠 들고 갑니다
        // [해석: 걸어가서 줍는 대신 그 자리에서 바로 인벤토리에 넣음. 퇴각 중 죽이면 떨어뜨림]. 지은 포탑은 남습니다.
        private void Retreat(Map map, List<Pawn> alive)
        {
            int carrier = 0;
            foreach (Thing generator in generators)
            {
                if (generator == null || generator.Destroyed || !generator.Spawned || generator.Map != map || generator.Faction != lord.faction)
                {
                    continue;
                }

                Pawn pawn = alive[carrier % alive.Count];
                carrier++;
                MinifiedThing minified = MinifyUtility.MakeMinified(generator, DestroyMode.Vanish);
                if (minified != null && !pawn.inventory.innerContainer.TryAdd(minified))
                {
                    GenPlace.TryPlaceThing(minified, pawn.Position, map, ThingPlaceMode.Near);
                }
            }

            List<Pawn> pawns = lord.ownedPawns.ToList();
            lord.RemovePawns(pawns);
            List<Pawn> leaving = pawns.Where(p => p.Spawned && !p.Dead).ToList();
            if (leaving.Count > 0)
            {
                LordMaker.MakeNewLord(leaving[0].Faction, new LordJob_ExitMapBest(LocomotionUrgency.Jog), map, leaving);
            }

            Messages.Message("FrontierRaids_TurretDefenseRetreat".Translate(), new TargetInfo(center.IsValid ? center : alive[0].Position, map),
                MessageTypeDefOf.NeutralEvent);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref lord, "lord");
            Scribe_References.Look(ref raidFaction, "raidFaction");
            Scribe_Values.Look(ref center, "center", IntVec3.Invalid);
            Scribe_Values.Look(ref raidPoints, "raidPoints");
            Scribe_Values.Look(ref stage, "stage");
            Scribe_Values.Look(ref generatorPlaced, "generatorPlaced");
            Scribe_Values.Look(ref stageStartTick, "stageStartTick", -1);
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                generators.RemoveAll(g => g == null || g.Destroyed); // 터진 발전기 참조는 저장하지 않음
            }

            Scribe_Collections.Look(ref generators, "generators", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (generators == null)
                {
                    generators = new List<Thing>();
                }

                generators.RemoveAll(g => g == null);
            }
        }
    }

    // 습격 17 공성 로드: 바닐라 공성과 같지만 공성 중 돌격으로 바뀌는 전환을 뺍니다(2026-12-21 사용자 결정: 공격받아도 돌격 안 함).
    // 클래스 이름으로 저장되므로 불러와도 그대로 유지됩니다.
    // 호위대(2026-12-31): 건설 구역(중심 약 9칸)을 비우고 바깥 고리에 한 명씩 자리를 정해 지킵니다.
    public class LordJob_TurretSiege : LordJob_Siege
    {
        public const float GuardFightRadius = 12f; // 싸울 때 자리에서 벗어날 수 있는 거리
        public const float GuardWanderRadius = 3f; // 평소 자리 주변을 도는 거리(고리 안쪽 12칸 - 3칸 = 9칸)
        private const float GuardRingInner = 12f;
        private const float GuardRingOuter = 20f;
        private const float GuardRingOuterLarge = 25f;
        private const int LargeGuardCount = 20;

        private List<TurretGuardPost> guards = new List<TurretGuardPost>();

        public void AddGuard(Pawn pawn)
        {
            if (pawn != null && !IsGuard(pawn))
            {
                guards.Add(new TurretGuardPost { pawn = pawn });
            }
        }

        public bool IsGuard(Pawn pawn)
        {
            return guards.Any(g => g.pawn == pawn);
        }

        // 호위병의 자리. 처음 물을 때 정하고 계속 씁니다. 다른 호위병과 가장 멀리 떨어진 칸을 골라 둘러싸게 합니다.
        public IntVec3 PostFor(Pawn pawn, IntVec3 center, Map map)
        {
            TurretGuardPost guard = guards.FirstOrDefault(g => g.pawn == pawn);
            if (guard == null || guard.cell.IsValid)
            {
                return guard?.cell ?? IntVec3.Invalid;
            }

            List<IntVec3> used = guards.Where(g => g.cell.IsValid && g.pawn != null && !g.pawn.Dead).Select(g => g.cell).ToList();
            float outer = guards.Count(g => g.pawn != null && !g.pawn.Dead) > LargeGuardCount ? GuardRingOuterLarge : GuardRingOuter;
            List<IntVec3> candidates = GenRadial.RadialCellsAround(center, outer, true)
                .Where(c => c.InBounds(map) && !c.InHorDistOf(center, GuardRingInner) && c.Standable(map) && !c.Fogged(map))
                .InRandomOrder()
                .Where(c => map.reachability.CanReach(c, center, PathEndMode.Touch, TraverseParms.For(TraverseMode.NoPassClosedDoors)))
                .Take(60)
                .ToList();
            if (candidates.Count > 0)
            {
                guard.cell = used.Count == 0 ? candidates[0] : candidates.MaxBy(c => used.Min(u => u.DistanceToSquared(c)));
            }

            return guard.cell;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                guards.RemoveAll(g => g.pawn == null || g.pawn.Dead || g.pawn.Destroyed);
            }

            Scribe_Collections.Look(ref guards, "turretGuards", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                guards = guards ?? new List<TurretGuardPost>();
                guards.RemoveAll(g => g?.pawn == null);
            }
        }

        public LordJob_TurretSiege()
        {
        }

        public LordJob_TurretSiege(Faction faction, IntVec3 siegeSpot, float blueprintPoints) : base(faction, siegeSpot, blueprintPoints)
        {
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = base.CreateGraph();
            graph.transitions.RemoveAll(t => t.target is LordToil_AssaultColony && t.sources.Any(s => s is LordToil_Siege));
            return graph;
        }
    }

    // 호위병 한 명과 지킬 자리(세이브).
    public class TurretGuardPost : IExposable
    {
        public Pawn pawn;
        public IntVec3 cell = IntVec3.Invalid;

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref cell, "cell", IntVec3.Invalid);
        }
    }
}
