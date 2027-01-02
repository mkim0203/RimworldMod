using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace EnemyTactics
{
    // 사거리로 나눈 무기 종류. 같은 종류끼리 조를 짜야 한 자리에서 같은 대상을 쏠 수 있습니다.
    public enum WeaponClass
    {
        Melee,
        Short,
        Medium,
        Long
    }

    // 원거리 조. 조원은 한 대상을 함께 쏩니다.
    public class FireSquad
    {
        public int number; // 화면에 보이는 조 번호
        public WeaponClass weaponClass;
        public readonly List<Fighter> members = new List<Fighter>();
        public Thing target;
        public IntVec3 gatherCell = IntVec3.Invalid; // 엄폐물이 없을 때 모이는 자리
        public int gatherTick;

        // 적에게 다가갈 때 옆으로 펼친 전열에서 이 조가 맡은 자리. 전열을 만들 때가 아니면 Invalid.
        public IntVec3 lineCell = IntVec3.Invalid;
        public Vector2 lineForward; // 적이 있는 방향

        // 조가 생기면 먼저 이 자리에 모입니다. 다 모이거나, 시간이 지나거나, 싸움이 시작되면 끝납니다.
        public bool mustering;
        public IntVec3 musterCell;
        public int musterUntil;

        // 이동할 때 나머지가 따라가는 사람. 쓰러지면 다음 사람이 이어받습니다.
        public Fighter Leader => members[0];
    }

    // 전투 중인 적 한 명의 기록
    public class Fighter
    {
        public Pawn pawn;
        public JobGiver_AIFightEnemy giver;
        public int lastSeenTick;
        public WeaponClass weaponClass;
        public FireSquad squad;
        public Thing meleeTarget;

        public IntVec3 shootCell = IntVec3.Invalid; // 쏘려고 가는 자리
        public int spreadUntil;                     // 이때까지는 자리를 다시 벌리지 않음
        public string decision;                     // 마지막 이동 판단(비교 전투 기록용)
        public bool rethinking;                     // 지금 작업의 재판단 간격을 잠깐 줄여 둠

        // 조원과 걸음을 맞추는 배율(1보다 크면 느려짐)
        public float pace = 1f;
        public int paceUntil;

        // 근거리: 원거리 옆을 지키며 기다리는 중
        public bool holding;
        public IntVec3 guardCell = IntVec3.Invalid;

        // 빠른 정착민을 감싸러 가는 자리. 감싸는 중이 아니면 Invalid.
        public IntVec3 encircleCell = IntVec3.Invalid;

        // 원거리: 다가오는 근거리를 피해 물러나는 중
        public IntVec3 kiteCell = IntVec3.Invalid;
        public int kiteUntil;
        public int nextKiteTick;

        // 끌려다니는지 확인하는 값
        public Thing chased;
        public IntVec3 chasedFrom;
        public float closest;
        public int progressTick;
        public Thing ignored;
        public int ignoredUntil;

        public bool Melee => weaponClass == WeaponClass.Melee;

        public Thing Target => Melee ? meleeTarget : squad?.target;

        public float DistanceTo(Thing t)
        {
            return pawn.Position.DistanceTo(t.Position);
        }
    }

    // 맵마다 하나. 적이 공격 대상을 찾을 때만 불리고, 정한 간격마다 세력별로 한 번에 계산합니다.
    // 저장하지 않습니다(불러온 뒤 다시 계산). MapComponent로 만들면 모드를 뺄 때 저장 파일에 흔적이 남습니다.
    public class CombatPlanner
    {
        private const int FirstPlanDelay = 30;       // 처음 만난 적이 모두 등록될 시간
        private const int ForgetTicks = 900;         // 이 시간 동안 싸울 상대를 찾지 않으면 제외
        private const float ShortRange = 20f;
        private const float MediumRange = 32f;
        private const float SquadJoinRadius = 20f;
        private const float SquadLeaveRadius = 30f;
        private const float FollowRadius = 5f;       // 조장과 이 거리 안이면 함께 있는 것으로 봄
        private const int FollowTicks = 180;
        private const float AheadDistance = 5f;      // 맨 뒤보다 이만큼 앞서면 더 천천히 걸음
        private const float AheadPace = 1.15f;
        private const float MaxPace = 1.3f;
        private const float StragglerPace = 1.2f; // 조의 보통 걸음보다 이만큼 느리면 기다리지 않음
        private const int SquadCandidates = 8;
        private const int StopCandidates = 3;
        private const float OtherSquadPenalty = 30f; // 다른 조가 노리는 대상은 3명분 낮게(한 명에게 화력이 몰려 낭비되지 않게)
        private const float ShotLaneWidth = 0.8f;    // 사선에서 이 거리 안의 아군은 맞을 수 있음
        private const float ShotLaneSpread = 0.03f;  // 멀수록 탄이 더 벌어지므로 한 칸마다 이만큼 넓힘
        private const int ClearCandidates = 12;
        private const float ShotLaneStart = 5f;      // 게임 규칙: 쏘는 사람에게서 5칸 안의 아군은 맞지 않음
        private const float SpreadDistance = 2.3f;   // 쏘는 자리는 아군과 한 칸 이상 비움
        private const float SpreadSearchRadius = 7f;
        private const float HoldEnemyRadius = 60f;   // 원거리에게서 이 안에 적 근거리가 있으면 기다림
        private const float CounterDistance = 20f;   // 적 근거리가 이만큼 오면 마주 나가 받아침
        private const int HoldTicks = 600;           // 오래 기다리기만 하지 않게 한 번에 10초까지
        private const int HoldCooldownTicks = 7500;  // 돌격한 뒤 싸움 도중에 다시 물러나 기다리지 않게 길게 둠
        private const int GuardWaitTicks = 45;
        private const float GuardRadius = 3f;
        private const float GuardCrowdPenalty = 4f;
        private const float MeleeThreatBonus = 30f;  // 적 근거리를 먼저 쏘게 3명분 높게
        private const float KiteDistance = 16f;
        private const float KiteDistanceShort = 10f;
        private const float KiteDistanceLong = 22f;
        private const float KiteAlwaysDistance = 12f; // 이보다 멀면 나를 노리는 상대만 피함
        private const float LongRangeSetback = 8f;    // 긴 사거리는 전열보다 이만큼 뒤
        private const float LongRangeKeep = 0.75f;    // 긴 사거리는 사거리의 이 비율보다 가까이 다가가지 않음
        private const int QuickPlanDivisor = 4;       // 물러나기와 받아치기는 판단 간격의 1/4마다 확인
        private const float KiteMinDistance = 3f;    // 이미 붙었으면 등을 보이지 않음
        private const float KiteSupportRadius = 15f;
        private const int KiteTicks = 300;
        private const int KiteCooldownTicks = 420;
        private const float FastRatio = 1.25f;        // 습격자의 보통 걸음보다 이만큼 빠르면 감싸기(고주스는 이동 능력 +50%)
        private const int EncircleMinUnits = 3;
        private const float EncircleRadius = 70f;     // 이 안의 습격자만 감싸기에 참여
        private const float EncircleHalfAngle = 110f; // 양쪽 끝 사람은 상대의 옆뒤로 감
        private const float EncircleShrink = 0.6f;    // 지금 거리의 이 비율만큼 떨어진 자리를 목표로 하며 점점 좁힘
        private const float EncircleMinRadius = 6f;
        private const float EncircleAttackDistance = 10f;
        private const float EncircleRefresh = 5f;
        private const float EncircleArrived = 1.5f;
        private const int EncircleTicks = 1200;       // 끝없이 끌려다니지 않게 20초까지
        private const int EncircleCooldownTicks = 1800;
        private static readonly int[] KiteSteps = { 12, 10, 8, 6 };
        private static readonly float[] KiteAngles = { 0f, 30f, -30f, 60f, -60f };
        private const float TargetSplash = 1.6f;     // 노린 적에 붙어 있는 아군도 빗나간 탄에 맞음
        private const float MeleeChargeDistance = 25f;
        private const float MeleeAheadDistance = 4f;
        private const float MeleeAheadPace = 1.6f;
        private const int SideStepMax = 10;          // 쏠 자리를 옆으로 찾는 최대 칸 수
        private const float LineStartDistance = 120f; // 적과 이만큼 가까워지면 옆으로 펼침
        private const float LineAdvance = 25f;       // 전열은 이만큼 앞을 목표로 계속 나아감
        private const float LineMaxWidth = 60f;
        private const int LineWaitTicks = 60;
        private const float OutrangedMargin = 5f;    // 적의 사거리가 조보다 이만큼 길면 줄을 맞추려고 기다리지 않음
        private const float OutrangedAdvance = 15f;
        private const float LineSpacing = 2.5f;      // 사람 사이
        private const int LineEnemies = 5;
        private const int SpreadTicks = 600;
        private const float CrowdPenalty = 6f;       // 이미 맡은 사람 한 명당 이만큼 멀게 봄
        private const float SwitchMargin = 0.3f;     // 지금 상대보다 이 비율(최소 2칸)만큼 더 가까워야 바꿈
        private const float SenseRadius = 12f;       // 이 안이면 시야가 막혀도 맡음
        private const int MeleeTries = 6;
        private const float SupportRadius = 15f;
        private const float GatherRadius = 4f;       // 이동할 때
        private const float GatherMaxDistance = 15f;
        private const float MaxCoverRun = 12f;       // 지금 자리에서 쏠 수 있으면 이보다 먼 엄폐물로 뛰지 않음
        private const int HarmedTicks = 300;
        private const int MusterTicks = 720;
        private const float MusterRadius = 4f;
        private const int MusterWaitTicks = 45;
        private const int RethinkTicks = 15;
        private const int NormalExpiryTicks = 240;
        private const float RedirectMinRemaining = 12f; // 거의 다 왔으면 그대로 도착함
        private const float RedirectDistance = 8f;      // 새 목적지가 이보다 멀면 방향을 바꿈
        private const int GatherTicks = 900;
        private const int DragTicks = 600;
        private const int IgnoreTicks = 1200;
        private const float DragTargetMoved = 5f;
        private const float IgnoreMinDistance = 6f;

        private static readonly AccessTools.FieldRef<JobGiver_AIFightEnemy, float> AcquireRadius =
            AccessTools.FieldRefAccess<JobGiver_AIFightEnemy, float>("targetAcquireRadius");

        private static readonly AccessTools.FieldRef<JobGiver_AIFightEnemy, bool> IgnoreNonCombatants =
            AccessTools.FieldRefAccess<JobGiver_AIFightEnemy, bool>("ignoreNonCombatants");

        private static readonly Func<JobGiver_AIFightEnemy, Pawn, Thing, bool> ExtraTargetValidator =
            AccessTools.MethodDelegate<Func<JobGiver_AIFightEnemy, Pawn, Thing, bool>>(
                AccessTools.Method(typeof(JobGiver_AIFightEnemy), "ExtraTargetValidator"));

        private static readonly ConditionalWeakTable<Map, CombatPlanner> Planners = new ConditionalWeakTable<Map, CombatPlanner>();

        private class FactionPlan
        {
            public int nextTick;
            public int nextQuickTick;
            public readonly List<Fighter> fighters = new List<Fighter>();
            public readonly List<FireSquad> squads = new List<FireSquad>();
            public List<Thing> targets = new List<Thing>(); // 마지막 계산 때의 적
        }

        private readonly Dictionary<Pawn, Fighter> fighters = new Dictionary<Pawn, Fighter>();
        private readonly Dictionary<Faction, FactionPlan> plans = new Dictionary<Faction, FactionPlan>();
        private readonly Dictionary<(int, Thing), int> encircleStarts = new Dictionary<(int, Thing), int>(); // 무리와 상대별로 감싸기 시작한 틱
        private readonly Dictionary<int, int> holdStarts = new Dictionary<int, int>(); // 무리(Lord)별로 기다리기 시작한 틱

        private static EnemyTacticsSettings Settings => EnemyTacticsMod.Settings;

        private static CombatPlanner For(Map map)
        {
            return Planners.GetValue(map, _ => new CombatPlanner());
        }

        // 게임 기본 전투 AI만 바꿉니다. 이를 물려받은 다른 모드의 AI(변경계 습격 등)는 자기 규칙대로 싸웁니다.
        public static bool IsVanillaGiver(JobGiver_AIFightEnemy giver)
        {
            Type type = giver.GetType();
            return type == typeof(JobGiver_AIFightEnemies) || type == typeof(JobGiver_AIDefendPoint);
        }

        private static bool IsEnemyFighter(Pawn pawn)
        {
            if (!pawn.Spawned || pawn.Dead || pawn.Downed || pawn.InMentalState
                || pawn.Faction == null || pawn.Faction == Faction.OfPlayer || pawn.HostFaction != null)
            {
                return false;
            }

            // 비교 전투 참가자는 플레이어와의 관계와 상관없이 정해진 한쪽에만 적용합니다.
            return BattleTest.IsTestPawn(pawn) ? BattleTest.Applies(pawn) : pawn.Faction.HostileTo(Faction.OfPlayer);
        }

        // 전투 AI가 대상을 찾을 때. null이면 게임 기본 방식으로 찾습니다.
        public static Thing TargetFor(JobGiver_AIFightEnemy giver, Pawn pawn)
        {
            if (!IsVanillaGiver(giver) || !IsEnemyFighter(pawn) || IgnoreNonCombatants(giver))
            {
                return null;
            }

            CombatPlanner planner = For(pawn.Map);
            if (!TryClassify(pawn, out WeaponClass weaponClass))
            {
                planner.Remove(pawn);
                return null;
            }

            Fighter fighter = planner.Register(pawn, giver, weaponClass);
            if (fighter.rethinking)
            {
                // 같은 작업을 이어 가게 되더라도 계속 자주 판단하지 않도록 되돌립니다.
                fighter.rethinking = false;
                if (pawn.CurJob != null)
                {
                    pawn.CurJob.expiryInterval = NormalExpiryTicks;
                }
            }

            planner.PlanIfDue(pawn.Faction);

            Thing target = fighter.Target;
            if (fighter.Melee)
            {
                return target != null && IsValidTarget(fighter, target) && CanReach(fighter, target) ? target : null;
            }

            // 원거리는 지금 아군을 피해 쏠 수 있는 적이 있을 때만 바로 정합니다. 없으면 게임이 고릅니다(FallbackTarget).
            return planner.ClearTarget(fighter);
        }

        // 게임이 고른 대상(found)도 지금 쏠 수 없으면, 어차피 걸어가야 하므로 조의 대상 쪽으로 갑니다.
        public static Thing FallbackTarget(Pawn pawn, Thing found)
        {
            Fighter fighter = FighterOf(pawn);
            Thing target = fighter?.squad?.target;
            return found == null || target == null || target == found || CanHit(fighter, found)
                || !IsValidTarget(fighter, target) || !CanReach(fighter, target) ? found : target;
        }

        // 서서 쏘는 중에 대상을 고를 때. 지금 자리에서 아군을 피해 쏠 수 있는 적만 돌려줍니다.
        public static Thing ShootTargetFor(Pawn pawn)
        {
            if (!Settings.rangedEnabled || pawn.Faction == null || pawn.Faction == Faction.OfPlayer || !pawn.Spawned
                || !Planners.TryGetValue(pawn.Map, out CombatPlanner planner)
                || !planner.fighters.TryGetValue(pawn, out Fighter fighter) || fighter.Melee || !IsEnemyFighter(pawn))
            {
                return null;
            }

            // 조의 대상이 쓰러졌으면 다음 계산 때 조 전체가 함께 넘어갑니다.
            planner.PlanIfDue(pawn.Faction);
            return planner.ClearTarget(fighter);
        }

        // 조의 대상을 먼저, 아군에 가리면 아군을 피해 쏠 수 있는 가장 가까운 적. 조가 없으면 게임이 고르게 둡니다.
        private Thing ClearTarget(Fighter fighter)
        {
            Thing target = fighter.squad?.target;
            if (target == null)
            {
                return null;
            }

            if (IsValidTarget(fighter, target) && CanShootClear(fighter, target))
            {
                return target;
            }

            return plans.TryGetValue(fighter.pawn.Faction, out FactionPlan plan)
                ? plan.targets.Where(t => t is Pawn && t.Spawned).OrderBy(t => fighter.DistanceTo(t)).Take(ClearCandidates)
                    .FirstOrDefault(t => IsValidTarget(fighter, t) && CanShootClear(fighter, t))
                : null;
        }

        // 계속 달아나서 쫓기를 그만둔 상대인지
        public static bool IsIgnored(Pawn pawn, Thing target)
        {
            return Settings.meleeEnabled && pawn.Spawned && Planners.TryGetValue(pawn.Map, out CombatPlanner planner)
                && planner.fighters.TryGetValue(pawn, out Fighter fighter) && IsIgnored(fighter, target);
        }

        private static bool IsIgnored(Fighter fighter, Thing target)
        {
            return fighter.Melee && fighter.ignored == target && Find.TickManager.TicksGame < fighter.ignoredUntil
                && fighter.DistanceTo(target) > IgnoreMinDistance;
        }

        public static bool IsMeleeFighter(Pawn pawn)
        {
            return Settings.meleeEnabled && pawn.Spawned && Planners.TryGetValue(pawn.Map, out CombatPlanner planner)
                && planner.fighters.TryGetValue(pawn, out Fighter fighter) && fighter.Melee;
        }

        // 게임이 고른 쏠 자리(dest)를 다듬습니다.
        public static void AdjustShootingCell(Pawn pawn, ref IntVec3 dest)
        {
            Fighter fighter = FighterOf(pawn);
            Thing target = pawn.mindState.enemyTarget;
            if (fighter == null || fighter.Melee || target == null)
            {
                return;
            }

            CombatPlanner planner = For(pawn.Map);
            int now = Find.TickManager.TicksGame;
            bool canShootHere = CanHit(fighter, target)
                && pawn.Map.pawnDestinationReservationManager.CanReserve(pawn.Position, pawn, false);
            bool cover = CoverUtility.CalculateOverallBlockChance(dest, target.Position, pawn.Map) > 0.01f;

            // 지금 자리에서 쏠 수 있으면 가까운 엄폐물로만 움직입니다.
            if (canShootHere && (!cover || !dest.InHorDistOf(pawn.Position, MaxCoverRun)))
            {
                dest = pawn.Position;
            }

            // 긴 사거리는 쏠 수 있는데 더 다가가지 않습니다.
            if (canShootHere && fighter.weaponClass == WeaponClass.Long
                && dest.DistanceTo(target.Position) < Mathf.Min(pawn.CurrentEffectiveVerb.EffectiveRange * LongRangeKeep, fighter.DistanceTo(target)))
            {
                dest = pawn.Position;
            }

            // 고른 자리가 아군과 붙어 있거나 사선에 아군이 있으면 가까운 곳에서 벌려 설 자리를 찾습니다.
            if (now >= fighter.spreadUntil && (AllyInLane(pawn, dest, target.Position) || planner.IsCrowded(pawn, dest)))
            {
                fighter.spreadUntil = now + SpreadTicks;
                planner.SpreadOut(fighter, target, canShootHere ? pawn.Position : planner.SquadSpot(fighter, dest), ref dest);
            }

            fighter.shootCell = dest;
        }

        // 아직 쏠 수 없는 조원은 조가 자리 잡은 곳 근처에서 찾습니다.
        private IntVec3 SquadSpot(Fighter fighter, IntVec3 dest)
        {
            FireSquad squad = fighter.squad;
            if (squad == null)
            {
                return dest;
            }

            int now = Find.TickManager.TicksGame;
            if (!squad.gatherCell.IsValid || now - squad.gatherTick > GatherTicks)
            {
                squad.gatherCell = dest;
                squad.gatherTick = now;
            }

            return squad.gatherCell.InHorDistOf(fighter.pawn.Position, GatherMaxDistance) ? squad.gatherCell : dest;
        }

        private void SpreadOut(Fighter fighter, Thing target, IntVec3 center, ref IntVec3 dest)
        {
            Pawn pawn = fighter.pawn;
            Verb verb = pawn.CurrentEffectiveVerb;
            if (verb == null)
            {
                return;
            }

            if (CastPositionFinder.TryFindCastPosition(new CastPositionRequest
            {
                caster = pawn,
                target = target,
                verb = verb,
                maxRangeFromTarget = verb.EffectiveRange,
                locus = center,
                maxRangeFromLocus = SpreadSearchRadius,
                wantCoverFromTarget = true,
                validator = c => !IsCrowded(pawn, c) && !AllyInLane(pawn, c, target.Position)
            }, out IntVec3 spread) && CoverUtility.CalculateOverallBlockChance(spread, target.Position, pawn.Map) > 0.01f)
            {
                dest = spread;
            }
            else if (TrySideStep(pawn, verb, target, center, out IntVec3 beside))
            {
                dest = beside;
            }
            else if (spread.IsValid && spread != IntVec3.Zero)
            {
                dest = spread;
            }
        }

        // 엄폐물이 없으면 적의 방향과 직각인 옆쪽에서, 아군이 적은 쪽부터 가까운 자리를 찾습니다.
        private bool TrySideStep(Pawn pawn, Verb verb, Thing target, IntVec3 center, out IntVec3 cell)
        {
            Vector2 forward = (Flat(target.Position) - Flat(center)).normalized;
            Vector2 side = new Vector2(forward.y, -forward.x);
            float balance = 0f;
            foreach (Pawn ally in pawn.Map.mapPawns.SpawnedPawnsInFaction(pawn.Faction))
            {
                if (ally != pawn && !ally.Downed && ally.Position.InHorDistOf(center, SideStepMax * 2f))
                {
                    balance += Mathf.Sign(Vector2.Dot(Flat(ally.Position) - Flat(center), side));
                }
            }

            if (balance > 0f)
            {
                side = -side;
            }

            for (int step = 2; step <= SideStepMax; step++)
            {
                for (int sign = 1; sign >= -1; sign -= 2)
                {
                    cell = Cell(Flat(center) + side * (step * sign), pawn.Map);
                    if (cell.Standable(pawn.Map) && !IsCrowded(pawn, cell) && !AllyInLane(pawn, cell, target.Position)
                        && pawn.Map.pawnDestinationReservationManager.CanReserve(cell, pawn, false)
                        && verb.CanHitTargetFrom(cell, target) && pawn.CanReach(cell, PathEndMode.OnCell, Danger.Deadly))
                    {
                        return true;
                    }
                }
            }

            cell = IntVec3.Invalid;
            return false;
        }


        // 같은 무리의 조들을 적의 방향과 직각으로 늘어놓습니다. 한 줄로 따라가면 뒷사람이 앞사람을 맞히기 때문입니다.
        private static void PlanLines(FactionPlan plan, List<Thing> targets)
        {
            plan.squads.ForEach(s => s.lineCell = IntVec3.Invalid);
            List<Thing> enemies = targets.Where(t => t.Spawned).ToList();
            if (enemies.Count == 0)
            {
                return;
            }

            foreach (IGrouping<Lord, FireSquad> group in plan.squads.GroupBy(s => s.Leader.pawn.GetLord()))
            {
                List<FireSquad> squads = group.ToList();
                if (squads.Count < 2)
                {
                    continue;
                }

                Map map = squads[0].Leader.pawn.Map;
                Vector2 center = Average(squads.Select(s => s.Leader.pawn.Position));
                Vector2 enemy = Average(enemies.Select(t => t.Position).OrderBy(c => (Flat(c) - center).sqrMagnitude).Take(LineEnemies));
                Vector2 forward = enemy - center;
                float distance = forward.magnitude;
                if (distance > LineStartDistance || distance < 1f)
                {
                    continue;
                }

                forward /= distance;
                Vector2 side = new Vector2(forward.y, -forward.x);
                float spacing = Mathf.Min((Columns(squads) + 0.5f) * LineSpacing, LineMaxWidth / (squads.Count - 1));
                float enemyRange = enemies.OrderBy(t => (Flat(t.Position) - center).sqrMagnitude).Take(LineEnemies).Min(RangeOf);

                // 지금 서 있는 순서대로 자리를 나눠 서로 엇갈리지 않게 합니다.
                squads = squads.OrderBy(s => Vector2.Dot(Flat(s.Leader.pawn.Position) - center, side)).ToList();
                for (int i = 0; i < squads.Count; i++)
                {
                    FireSquad squad = squads[i];
                    float range = squad.Leader.pawn.CurrentEffectiveVerb?.EffectiveRange ?? 0f;
                    if (squad.target == null && enemies.Min(t => squad.Leader.DistanceTo(t)) > range)
                    {
                        // 앞서 나간 조를 전열로 되돌려 보내지 않습니다. 사거리가 긴 적 앞에서는 기다릴수록 맞기만 하므로 계속 나아갑니다.
                        float advanced = Vector2.Dot(Flat(squad.Leader.pawn.Position) - center, forward)
                            + (squad.weaponClass == WeaponClass.Long ? LongRangeSetback : 0f)
                            + (enemyRange > range + OutrangedMargin ? OutrangedAdvance : 0f);
                        Vector2 front = center + forward * Mathf.Min(Mathf.Max(LineAdvance, advanced), distance);
                        squad.lineForward = forward;
                        squad.lineCell = Cell(front + side * ((i - (squads.Count - 1) / 2f) * spacing), map);

                        // 먼 적에게 걸어가는 작업은 가까워질 때까지 다시 판단하지 않으므로 자리를 받은 때 바로 바꾸게 합니다.
                        squad.members.Where(m => m.decision != "line").ToList().ForEach(RethinkSoon);
                    }
                }
            }
        }

        private static float RangeOf(Thing thing)
        {
            return (thing as IAttackTargetSearcher)?.CurrentEffectiveVerb?.EffectiveRange ?? 0f;
        }

        private static int Columns(List<FireSquad> squads)
        {
            return (squads.Max(s => s.members.Count) + 1) / 2;
        }

        private static Vector2 Flat(IntVec3 cell)
        {
            return new Vector2(cell.x, cell.z);
        }

        private static IntVec3 Cell(Vector2 point, Map map)
        {
            return new IntVec3(Mathf.RoundToInt(point.x), 0, Mathf.RoundToInt(point.y)).ClampInsideMap(map);
        }

        private static Vector2 Average(IEnumerable<IntVec3> cells)
        {
            Vector2 sum = Vector2.zero;
            int count = 0;
            foreach (IntVec3 cell in cells)
            {
                sum += Flat(cell);
                count++;
            }

            return sum / Mathf.Max(count, 1);
        }

        // 조원은 조의 자리에서 두 줄로 벌려 섭니다.
        private static Job LineJob(Fighter fighter)
        {
            FireSquad squad = fighter.squad;
            Pawn pawn = fighter.pawn;
            int index = squad.members.IndexOf(fighter);
            int columns = (squad.members.Count + 1) / 2;
            Vector2 side = new Vector2(squad.lineForward.y, -squad.lineForward.x);
            Vector2 spot = Flat(squad.lineCell) + side * ((index % columns - (columns - 1) / 2f) * LineSpacing)
                - squad.lineForward * (index / columns * LineSpacing + (squad.weaponClass == WeaponClass.Long ? LongRangeSetback : 0f));
            if (!TryFindCellNear(pawn, Cell(spot, pawn.Map), 2, out IntVec3 dest))
            {
                return null;
            }

            return dest == pawn.Position ? WaitJob() : MoveJob(dest, LocomotionUrgency.Jog);
        }

        // 이미 자리에 있을 때. 지금 선 칸으로 보내면 이동이 끝없이 되풀이됩니다.
        private static Job WaitJob()
        {
            return JobMaker.MakeJob(JobDefOf.Wait_Combat, LineWaitTicks, true);
        }

        // 쏠 수 있는 적이 없는 동안의 이동. 게임이 고른 작업(job) 대신 먼저 모이고, 그다음에는 조장을 따라갑니다.
        public static Job SquadMoveJob(Pawn pawn, Job job)
        {
            Fighter fighter = FighterOf(pawn);
            if (fighter == null)
            {
                return job;
            }

            // 이미 도착한 자리로 또 보내면 그 자리에서 이동이 끝없이 되풀이되어 오류가 납니다.
            if (fighter.encircleCell.IsValid && pawn.Position.InHorDistOf(fighter.encircleCell, EncircleArrived))
            {
                fighter.encircleCell = IntVec3.Invalid;
            }

            if (fighter.Melee)
            {
                bool guard = fighter.holding && fighter.guardCell.IsValid;
                if (!guard && fighter.encircleCell.IsValid)
                {
                    fighter.decision = "encircle";
                    return MoveJob(fighter.encircleCell, LocomotionUrgency.Sprint);
                }

                fighter.decision = guard ? "guard" : "melee";
                return guard ? GuardJob(fighter) : job;
            }

            if (Find.TickManager.TicksGame < fighter.kiteUntil)
            {
                if (!pawn.Position.InHorDistOf(fighter.kiteCell, 1.5f))
                {
                    fighter.decision = "kite";
                    return MoveJob(fighter.kiteCell, LocomotionUrgency.Sprint);
                }

                fighter.kiteUntil = 0;
            }

            FireSquad squad = fighter.squad;
            Thing enemy = pawn.mindState.enemyTarget;
            if (fighter.encircleCell.IsValid && squad?.target == null && (enemy == null || !CanHit(fighter, enemy)))
            {
                fighter.decision = "encircle";
                return MoveJob(fighter.encircleCell, LocomotionUrgency.Sprint);
            }

            if (squad == null || squad.target != null || (enemy != null && CanHit(fighter, enemy)))
            {
                fighter.decision = squad == null ? "solo" : enemy != null && CanHit(fighter, enemy) ? "fight" : "approach";
                return job;
            }

            UpdateMuster(squad);
            Job move = squad.mustering ? MusterJob(fighter) : squad.lineCell.IsValid ? LineJob(fighter) : null;
            fighter.decision = squad.mustering ? "muster" : "line";
            if (move == null)
            {
                move = FollowJob(pawn);
                fighter.decision = move == null ? "lead" : "follow";
            }

            return move ?? job;
        }

        // 걸어가는 중에 다시 판단한 목적지가 지금 목적지와 많이 다르면 바꿔야 합니다.
        // 게임은 같은 곳에서 나온 이동 작업을 이어지는 것으로 봐서, 이 확인이 없으면 처음 목적지까지 계속 걷습니다.
        public static bool ShouldRedirect(Pawn pawn, Job next)
        {
            Job current = pawn.CurJob;
            if (next == null || current == null || next == current || next.def != JobDefOf.Goto || current.def != JobDefOf.Goto)
            {
                return false;
            }

            Fighter fighter = FighterOf(pawn);
            if (fighter != null && !fighter.Melee && next.targetA.Cell == fighter.kiteCell && Find.TickManager.TicksGame < fighter.kiteUntil)
            {
                return current.targetA.Cell != fighter.kiteCell;
            }

            if (fighter != null && fighter.encircleCell.IsValid && next.targetA.Cell == fighter.encircleCell)
            {
                return !current.targetA.Cell.InHorDistOf(fighter.encircleCell, EncircleRefresh);
            }

            return fighter != null && !fighter.Melee
                && !current.targetA.Cell.InHorDistOf(pawn.Position, RedirectMinRemaining)
                && !current.targetA.Cell.InHorDistOf(next.targetA.Cell, RedirectDistance);
        }

        private static void StartMuster(FireSquad squad)
        {
            // 나머지 조원까지의 거리 합이 가장 짧은 사람의 자리
            squad.musterCell = squad.members.MinBy(m => squad.members.Sum(o => o.DistanceTo(m.pawn))).pawn.Position;
            squad.musterUntil = Find.TickManager.TicksGame + MusterTicks;
            squad.mustering = true;
            squad.members.ForEach(RethinkSoon);
        }

        private static void UpdateMuster(FireSquad squad)
        {
            int now = Find.TickManager.TicksGame;
            if (squad.mustering && (squad.target != null || now > squad.musterUntil || RecentlyHarmed(squad)
                || squad.members.All(m => m.pawn.Position.InHorDistOf(squad.musterCell, MusterRadius + 1f))))
            {
                squad.mustering = false;
            }
        }

        private static bool RecentlyHarmed(FireSquad squad)
        {
            int now = Find.TickManager.TicksGame;
            return squad.members.Any(m => now - m.pawn.mindState.lastHarmTick < HarmedTicks);
        }

        private static Job MusterJob(Fighter fighter)
        {
            Pawn pawn = fighter.pawn;
            IntVec3 cell = fighter.squad.musterCell;
            if (pawn.Position.InHorDistOf(cell, MusterRadius))
            {
                return JobMaker.MakeJob(JobDefOf.Wait_Combat, MusterWaitTicks, true); // 기다리는 중에도 쏠 수 있음
            }

            return TryFindCellNear(pawn, cell, Mathf.FloorToInt(MusterRadius) - 1, out IntVec3 dest) ? MoveJob(dest, LocomotionUrgency.Jog) : null;
        }

        private static bool TryFindCellNear(Pawn pawn, IntVec3 center, int radius, out IntVec3 cell)
        {
            return CellFinder.TryFindRandomCellNear(center, pawn.Map, radius,
                c => c.InHorDistOf(center, radius) && c.Standable(pawn.Map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly), out cell);
        }

        private static Job MoveJob(IntVec3 dest, LocomotionUrgency urgency)
        {
            Job job = JobMaker.MakeJob(JobDefOf.Goto, dest);
            job.locomotionUrgency = urgency;
            job.collideWithPawns = true;
            job.expiryInterval = FollowTicks + Rand.Range(0, 60);
            job.checkOverrideOnExpire = true;
            return job;
        }

        // 싸울 상대가 아직 없는 조원은 조장과 같은 곳으로 가거나, 조장이 부수는 건물을 함께 부숩니다.
        private static Job FollowJob(Pawn pawn)
        {
            FireSquad squad = SquadOf(pawn);
            Pawn leader = squad?.Leader.pawn;
            if (leader == null || leader == pawn || !IsEnemyFighter(leader) || leader.Map != pawn.Map || leader.CurJob == null
                || leader.mindState.duty?.def != pawn.mindState.duty?.def)
            {
                return null;
            }

            bool moving = leader.pather.Moving && leader.pather.Destination.IsValid;
            IntVec3 goal = moving ? leader.pather.Destination.Cell : leader.Position;
            if (!goal.InHorDistOf(pawn.Position, FollowRadius))
            {
                if (!TryFindCellNear(pawn, goal, Mathf.RoundToInt(GatherRadius), out IntVec3 dest))
                {
                    return null;
                }

                Job follow = MoveJob(dest, leader.CurJob.locomotionUrgency);
                follow.canBashDoors = leader.CurJob.canBashDoors;
                return follow;
            }

            return leader.CurJob.targetA.Thing is Building building && building.Spawned && TrashUtility.ShouldTrashBuilding(pawn, building, false)
                ? TrashUtility.TrashJob(pawn, building, false, false) : null;
        }

        // 한 칸을 걷는 시간에 곱하는 값. 이동 중에는 아무도 대상을 찾지 않으므로 여기서도 계산을 이어 갑니다.
        public static float PaceOf(Pawn pawn)
        {
            if (pawn.Faction == null || pawn.Faction == Faction.OfPlayer || !pawn.Spawned
                || !Planners.TryGetValue(pawn.Map, out CombatPlanner planner) || !planner.fighters.TryGetValue(pawn, out Fighter fighter)
                || !(fighter.Melee ? Settings.meleeEnabled : Settings.rangedEnabled))
            {
                return 1f;
            }

            planner.PlanIfDue(pawn.Faction);
            return (fighter.Melee || fighter.squad != null) && Find.TickManager.TicksGame < fighter.paceUntil ? fighter.pace : 1f;
        }

        public static FireSquad SquadOf(Pawn pawn)
        {
            return FighterOf(pawn)?.squad;
        }

        // 화면 표시용. 지금 싸우고 있지 않으면 null.
        public static Fighter FighterOf(Pawn pawn)
        {
            return pawn.Spawned && Planners.TryGetValue(pawn.Map, out CombatPlanner planner)
                && planner.fighters.TryGetValue(pawn, out Fighter fighter) && IsEnemyFighter(pawn)
                && (fighter.Melee ? Settings.meleeEnabled : Settings.rangedEnabled) ? fighter : null;
        }

        // 폭발형과 방화 무기는 false: 게임 기본 동작을 그대로 씁니다.
        private static bool TryClassify(Pawn pawn, out WeaponClass weaponClass)
        {
            weaponClass = WeaponClass.Melee;
            Verb verb = pawn.CurrentEffectiveVerb;
            if (verb == null)
            {
                return false;
            }

            if (verb.verbProps.IsMeleeAttack)
            {
                return Settings.meleeEnabled;
            }

            if (!Settings.rangedEnabled || verb.verbProps.CausesExplosion || VerbUtility.UsesExplosiveProjectiles(verb)
                || VerbUtility.IsIncendiary_Ranged(verb))
            {
                return false;
            }

            float range = verb.verbProps.range;
            weaponClass = range < ShortRange ? WeaponClass.Short : range < MediumRange ? WeaponClass.Medium : WeaponClass.Long;
            return true;
        }

        private Fighter Register(Pawn pawn, JobGiver_AIFightEnemy giver, WeaponClass weaponClass)
        {
            int now = Find.TickManager.TicksGame;
            if (!fighters.TryGetValue(pawn, out Fighter fighter))
            {
                fighter = new Fighter { pawn = pawn };
                fighters.Add(pawn, fighter);
            }

            if (fighter.weaponClass != weaponClass)
            {
                LeaveSquad(fighter);
                fighter.meleeTarget = null;
                fighter.weaponClass = weaponClass;
            }

            fighter.giver = giver;
            fighter.lastSeenTick = now;
            if (!plans.ContainsKey(pawn.Faction))
            {
                plans.Add(pawn.Faction, new FactionPlan { nextTick = now + FirstPlanDelay });
            }

            return fighter;
        }

        private void Remove(Pawn pawn)
        {
            if (fighters.TryGetValue(pawn, out Fighter fighter))
            {
                LeaveSquad(fighter);
                fighters.Remove(pawn);
            }
        }

        private static void LeaveSquad(Fighter fighter)
        {
            fighter.squad?.members.Remove(fighter);
            fighter.squad = null;
        }

        private void PlanIfDue(Faction faction)
        {
            int now = Find.TickManager.TicksGame;
            if (!plans.TryGetValue(faction, out FactionPlan plan))
            {
                return;
            }

            if (now < plan.nextTick)
            {
                if (now >= plan.nextQuickTick)
                {
                    // 달려오는 적에게는 늦지 않게 반응해야 하므로 이 둘만 더 자주 봅니다. 적 목록은 마지막 계산 것을 씁니다.
                    plan.nextQuickTick = now + Settings.intervalTicks / QuickPlanDivisor;
                    plan.fighters.RemoveAll(f => !IsEnemyFighter(f.pawn));
                    plan.targets.RemoveAll(t => !t.Spawned);
                    PlanHold(plan, plan.targets, now);
                    PlanKiting(plan, plan.targets, now);
                }

                return;
            }

            plan.nextTick = now + Settings.intervalTicks;
            plan.nextQuickTick = now + Settings.intervalTicks / QuickPlanDivisor;
            CollectFighters(plan, faction, now);
            if (plan.fighters.Count == 0)
            {
                plan.squads.Clear();
                return;
            }

            List<Thing> targets = CollectTargets(plan.fighters[0].pawn);
            plan.targets = targets;
            PlanSquads(plan, targets, now);
            PlanMelee(plan, targets, now);
            SetMeleePace(plan, targets, now);
            PlanHold(plan, targets, now);
            PlanEncircle(plan, targets, now);
            PlanKiting(plan, targets, now);
        }

        private void CollectFighters(FactionPlan plan, Faction faction, int now)
        {
            plan.fighters.Clear();
            foreach (Fighter fighter in fighters.Values.ToList())
            {
                Pawn pawn = fighter.pawn;
                if ((now - fighter.lastSeenTick > ForgetTicks && pawn.CurJobDef != JobDefOf.Goto) || !IsEnemyFighter(pawn)
                    || !Planners.TryGetValue(pawn.Map, out CombatPlanner planner) || planner != this)
                {
                    Remove(pawn);
                }
                else if (pawn.Faction == faction)
                {
                    plan.fighters.Add(fighter);
                }
            }
        }

        private static List<Thing> CollectTargets(Pawn searcher)
        {
            List<Thing> targets = new List<Thing>();
            foreach (IAttackTarget target in searcher.Map.attackTargetsCache.GetPotentialTargetsFor(searcher))
            {
                Thing thing = target.Thing;
                if (thing != null && thing.Spawned && AttackTargetFinder.IsAutoTargetable(target)
                    && GenHostility.IsActiveThreatTo(target, searcher.Faction, false, false))
                {
                    targets.Add(thing);
                }
            }

            return targets;
        }

        private static bool IsValidTarget(Fighter fighter, Thing target)
        {
            if (target.Destroyed || !target.Spawned || target.Map != fighter.pawn.Map || !target.HostileTo(fighter.pawn)
                || !(target is IAttackTarget attackTarget) || attackTarget.ThreatDisabled(fighter.pawn))
            {
                return false;
            }

            if (target is Pawn other && (other.IsPsychologicallyInvisible() || other.ThreatDisabledBecauseNonAggressiveRoamer(fighter.pawn)))
            {
                return false;
            }

            return fighter.DistanceTo(target) <= AcquireRadius(fighter.giver) && ExtraTargetValidator(fighter.giver, fighter.pawn, target);
        }

        private static bool CanHit(Fighter fighter, Thing target)
        {
            return fighter.pawn.CurrentEffectiveVerb?.CanHitTarget(target) == true;
        }

        private static bool CanShootClear(Fighter fighter, Thing target)
        {
            return CanHit(fighter, target) && !AllyInLane(fighter.pawn, fighter.pawn.Position, target.Position);
        }

        // from에서 to로 쏠 때 사이에 아군이 서 있거나, 노린 적이 아군과 맞붙어 있는지
        private static bool AllyInLane(Pawn pawn, IntVec3 from, IntVec3 to)
        {
            float dx = to.x - from.x;
            float dz = to.z - from.z;
            float length = Mathf.Sqrt(dx * dx + dz * dz);
            if (length <= ShotLaneStart)
            {
                return false;
            }

            List<Pawn> allies = pawn.Map.mapPawns.SpawnedPawnsInFaction(pawn.Faction);
            for (int i = 0; i < allies.Count; i++)
            {
                Pawn ally = allies[i];
                if (ally == pawn || ally.Downed)
                {
                    continue;
                }

                float ax = ally.Position.x - from.x;
                float az = ally.Position.z - from.z;
                float along = (ax * dx + az * dz) / length;
                if ((along > ShotLaneStart && along < length && Mathf.Abs(ax * dz - az * dx) / length <= ShotLaneWidth + along * ShotLaneSpread)
                    || ally.Position.InHorDistOf(to, TargetSplash))
                {
                    return true;
                }
            }

            return false;
        }

        // 다른 아군이 서 있거나 쏘러 가는 자리와 너무 가까운지
        private bool IsCrowded(Pawn pawn, IntVec3 cell)
        {
            List<Pawn> allies = pawn.Map.mapPawns.SpawnedPawnsInFaction(pawn.Faction);
            for (int i = 0; i < allies.Count; i++)
            {
                Pawn ally = allies[i];
                if (ally == pawn || ally.Downed)
                {
                    continue;
                }

                IntVec3 spot = ally.pather.Moving && fighters.TryGetValue(ally, out Fighter other) && other.shootCell.IsValid
                    ? other.shootCell : ally.Position;
                if (spot.InHorDistOf(cell, SpreadDistance))
                {
                    return true;
                }
            }

            return false;
        }


        private static bool CanReach(Fighter fighter, Thing target)
        {
            return fighter.pawn.CanReach(target, PathEndMode.Touch, Danger.Deadly);
        }

        // ---- 원거리 ----

        private void PlanSquads(FactionPlan plan, List<Thing> targets, int now)
        {
            int size = Settings.squadSize;
            foreach (FireSquad squad in plan.squads)
            {
                while (squad.members.Count > size)
                {
                    LeaveSquad(squad.members[squad.members.Count - 1]);
                }

                foreach (Fighter far in squad.members.Where(m => m.DistanceTo(squad.Leader.pawn) > SquadLeaveRadius).ToList())
                {
                    LeaveSquad(far);
                }

                if (squad.members.Count == 1)
                {
                    LeaveSquad(squad.members[0]); // 혼자 남으면 다른 조에 들어갑니다.
                }
            }

            plan.squads.RemoveAll(s => s.members.Count == 0);
            FormSquads(plan, size);

            Dictionary<Thing, int> squadsOn = new Dictionary<Thing, int>();
            foreach (FireSquad squad in plan.squads)
            {
                if (squad.target != null && !squad.members.Any(m => IsValidTarget(m, squad.target) && CanShootClear(m, squad.target)))
                {
                    squad.target = null;
                }

                // 원거리를 쏘던 중에도 쏠 수 있는 적 근거리가 있으면 그쪽부터 잡습니다.
                if (squad.target != null && Settings.holdEnabled && !IsMeleeThreat(squad.target)
                    && targets.Any(t => IsMeleeThreat(t) && squad.members.Any(m => IsValidTarget(m, t) && CanShootClear(m, t))))
                {
                    squad.target = null;
                }

                if (squad.target != null)
                {
                    squadsOn[squad.target] = squadsOn.TryGetValue(squad.target, 0) + 1;
                }
            }

            foreach (FireSquad squad in plan.squads)
            {
                if (squad.target == null && (squad.target = ChooseSquadTarget(squad, targets, squadsOn)) != null)
                {
                    squadsOn[squad.target] = squadsOn.TryGetValue(squad.target, 0) + 1;
                }

                UpdateMuster(squad);
                SetPace(squad, targets, now);
            }

            PlanLines(plan, targets);
            StopToShoot(plan, targets);
            StopWaiting(plan, targets);
        }

        // 접근하는 동안 조원끼리 걸음을 맞춥니다. 함께 쏠 대상이 생기거나 공격받으면 각자 속도로 움직입니다.
        private static void SetPace(FireSquad squad, List<Thing> targets, int now)
        {
            if (squad.target != null || squad.mustering || targets.Count == 0 || RecentlyHarmed(squad))
            {
                squad.members.ForEach(m => m.paceUntil = 0);
                return;
            }

            // 유난히 느린 조원(부상, 무거운 방어구 등)까지 기다리면 조 전체가 늦게 도착하므로 빼고 맞춥니다.
            List<float> ticks = squad.members.Select(m => m.pawn.TicksPerMoveCardinal).OrderBy(v => v).ToList();
            float limit = ticks[(ticks.Count - 1) / 2] * StragglerPace;
            List<Fighter> keeping = squad.members.Where(m => m.pawn.TicksPerMoveCardinal <= limit).ToList();
            if (!keeping.Contains(squad.Leader))
            {
                // 느린 사람이 조장이면 나머지가 조에서 떨어져 나가므로 조장을 바꿉니다.
                Fighter leader = keeping[0];
                squad.members.Remove(leader);
                squad.members.Insert(0, leader);
            }

            Thing goal = targets.MinBy(t => squad.Leader.DistanceTo(t));
            float slowest = keeping.Max(m => m.pawn.TicksPerMoveCardinal);
            float last = keeping.Max(m => m.DistanceTo(goal));
            foreach (Fighter member in squad.members)
            {
                float pace = slowest / member.pawn.TicksPerMoveCardinal;
                if (last - member.DistanceTo(goal) > AheadDistance)
                {
                    pace *= AheadPace;
                }

                member.pace = Mathf.Clamp(pace, 1f, MaxPace);
                member.paceUntil = now + Settings.intervalTicks * 2;
            }
        }

        private static bool IsMeleeThreat(Thing target)
        {
            return target is Pawn pawn && pawn.Spawned && !pawn.Downed && pawn.CurrentEffectiveVerb?.verbProps.IsMeleeAttack == true;
        }

        // 원거리가 쏘는 동안 적 근거리가 남아 있으면, 우리 근거리는 원거리 옆에서 기다렸다가 다가온 적을 받아칩니다.
        private void PlanHold(FactionPlan plan, List<Thing> targets, int now)
        {
            List<Thing> threats = targets.Where(IsMeleeThreat).ToList();
            foreach (IGrouping<Lord, Fighter> group in plan.fighters.GroupBy(f => f.pawn.GetLord()))
            {
                List<Fighter> melee = group.Where(f => f.Melee && f.giver.GetType() == typeof(JobGiver_AIFightEnemies)).ToList();
                List<Fighter> ranged = group.Where(f => !f.Melee).ToList();
                bool hold = Settings.holdEnabled && melee.Count > 0 && ranged.Any(f => f.squad?.target != null)
                    && threats.Any(t => ranged.Any(f => f.DistanceTo(t) <= HoldEnemyRadius)) && CanKeepHolding(group.Key?.loadID ?? -1, now);
                if (!hold)
                {
                    melee.ForEach(f => f.holding = false);
                    continue;
                }

                Vector2 center = Average(ranged.Select(f => f.pawn.Position));
                Vector2 enemy = Average(threats.Select(t => t.Position).OrderBy(c => (Flat(c) - center).sqrMagnitude).Take(LineEnemies));
                Vector2 back = (center - enemy).normalized * 2f;
                Dictionary<Fighter, int> guards = new Dictionary<Fighter, int>();
                foreach (Fighter fighter in melee)
                {
                    // 적 근거리가 가까이 왔으면 원거리에게 닿기 전에 마주 나갑니다.
                    fighter.holding = !threats.Any(t => fighter.DistanceTo(t) <= CounterDistance);
                    if (!fighter.holding)
                    {
                        continue;
                    }

                    fighter.chased = null; // 기다리는 동안은 끌려다니는 것으로 세지 않음
                    Fighter ward = ranged.MinBy(f => f.DistanceTo(fighter.pawn) + guards.TryGetValue(f, 0) * GuardCrowdPenalty);
                    guards[ward] = guards.TryGetValue(ward, 0) + 1;
                    IntVec3 spot = Cell(Flat(ward.pawn.Position) + back, fighter.pawn.Map);
                    if (!fighter.guardCell.IsValid || !fighter.guardCell.InHorDistOf(spot, RedirectDistance))
                    {
                        fighter.guardCell = TryFindCellNear(fighter.pawn, spot, Mathf.RoundToInt(GuardRadius), out IntVec3 cell) ? cell : IntVec3.Invalid;
                    }

                    Job job = fighter.pawn.CurJob;
                    if (fighter.guardCell.IsValid && job?.def == JobDefOf.AttackMelee)
                    {
                        StopChasing(fighter);
                    }
                }
            }
        }

        // 달려가던 근접 공격을 멈추고 곧 다시 판단하게 합니다.
        private static void StopChasing(Fighter fighter)
        {
            Job job = fighter.pawn.CurJob;
            job.checkOverrideOnExpire = true;
            job.expireRequiresEnemiesNearby = false;
            job.intervalScalingTarget = TargetIndex.None;
            job.expiryInterval = RethinkTicks;
            fighter.rethinking = true;
        }

        // 습격자보다 훨씬 빠른 정착민은 뒤따라가도 잡을 수 없으므로, 양옆으로 펼쳐 달아날 길을 좁힙니다.
        private void PlanEncircle(FactionPlan plan, List<Thing> targets, int now)
        {
            Dictionary<Fighter, IntVec3> cells = new Dictionary<Fighter, IntVec3>();
            if (Settings.encircleEnabled)
            {
                List<Pawn> colonists = targets.OfType<Pawn>().Where(p => p.Spawned && !p.Downed && p.Faction == Faction.OfPlayer
                    && p.RaceProps.Humanlike && !p.Position.Roofed(p.Map)).ToList();
                if (colonists.Count > 0)
                {
                    foreach (IGrouping<Lord, Fighter> group in plan.fighters.Where(f => f.giver.GetType() == typeof(JobGiver_AIFightEnemies))
                        .GroupBy(f => f.pawn.GetLord()))
                    {
                        EncircleWith(group.Key?.loadID ?? -1, group.ToList(), colonists, targets, now, cells);
                    }
                }
            }

            foreach (Fighter fighter in plan.fighters)
            {
                bool had = fighter.encircleCell.IsValid;
                fighter.encircleCell = cells.TryGetValue(fighter, out IntVec3 cell) && !fighter.pawn.Position.InHorDistOf(cell, EncircleArrived)
                    ? cell : IntVec3.Invalid;
                Job job = fighter.pawn.CurJob;
                if (job == null || (!had && !fighter.encircleCell.IsValid))
                {
                    continue;
                }

                if (!fighter.encircleCell.IsValid)
                {
                    if (fighter.decision == "encircle")
                    {
                        RethinkSoon(fighter);
                    }
                }
                else if (job.def == JobDefOf.AttackMelee)
                {
                    StopChasing(fighter);
                }
                else if (job.def != JobDefOf.Goto || !job.targetA.Cell.InHorDistOf(fighter.encircleCell, EncircleRefresh))
                {
                    RethinkSoon(fighter);
                }
            }
        }

        private void EncircleWith(int lord, List<Fighter> group, List<Pawn> colonists, List<Thing> targets, int now,
            Dictionary<Fighter, IntVec3> cells)
        {
            List<float> ticks = group.Select(f => f.pawn.TicksPerMoveCardinal).OrderBy(v => v).ToList();
            float fast = ticks[ticks.Count / 2] / FastRatio;
            foreach (Pawn prey in colonists.Where(p => p.TicksPerMoveCardinal <= fast))
            {
                // 그 정착민을 쫓고 있고 아직 쏘거나 때릴 수 없는 사람만. 조는 한 덩어리로 움직입니다.
                List<Fighter> chasers = group.Where(f => !cells.ContainsKey(f) && IsChasing(f, prey, targets)).ToList();
                List<List<Fighter>> units = chasers.GroupBy(f => (object)f.squad ?? f).Select(g => g.ToList()).ToList();
                if (units.Count < EncircleMinUnits)
                {
                    units = chasers.Select(f => new List<Fighter> { f }).ToList(); // 작은 습격은 한 명씩 펼침
                }

                if (units.Count < EncircleMinUnits || !CanKeepEncircling((lord, prey), now))
                {
                    continue;
                }

                Vector2 center = Flat(prey.Position);
                Vector2 axis = Average(units.SelectMany(g => g).Select(f => f.pawn.Position)) - center;
                if (axis.sqrMagnitude < 1f)
                {
                    continue;
                }

                // 지금 서 있는 각도 순서대로 나눠 서로 엇갈리지 않게 합니다.
                units = units.OrderBy(g => Vector2.SignedAngle(axis, Average(g.Select(f => f.pawn.Position)) - center)).ToList();
                for (int i = 0; i < units.Count; i++)
                {
                    float radians = Mathf.Lerp(-EncircleHalfAngle, EncircleHalfAngle, i / (units.Count - 1f)) * Mathf.Deg2Rad;
                    Vector2 direction = axis.normalized;
                    direction = new Vector2(direction.x * Mathf.Cos(radians) - direction.y * Mathf.Sin(radians),
                        direction.x * Mathf.Sin(radians) + direction.y * Mathf.Cos(radians));
                    float radius = Mathf.Max(EncircleMinRadius, units[i].Average(f => f.DistanceTo(prey)) * EncircleShrink);
                    IntVec3 spot = Cell(center + direction * radius, prey.Map);
                    foreach (Fighter fighter in units[i])
                    {
                        if (fighter.encircleCell.IsValid && fighter.encircleCell.InHorDistOf(spot, EncircleRefresh))
                        {
                            cells[fighter] = fighter.encircleCell;
                        }
                        else if (TryFindCellNear(fighter.pawn, spot, 3, out IntVec3 cell))
                        {
                            cells[fighter] = cell;
                        }
                    }
                }
            }
        }

        private static bool IsChasing(Fighter fighter, Pawn prey, List<Thing> targets)
        {
            float distance = fighter.DistanceTo(prey);
            if (distance > EncircleRadius || targets.Any(t => t != prey && t.Spawned && fighter.DistanceTo(t) < Mathf.Min(distance, EncircleAttackDistance)))
            {
                return false;
            }

            if (fighter.Melee)
            {
                return !fighter.holding && fighter.meleeTarget == prey && distance > EncircleAttackDistance;
            }

            return fighter.squad?.target == null && fighter.squad?.mustering != true && !CanHit(fighter, prey)
                && targets.Where(t => t.Spawned).MinBy(t => fighter.DistanceTo(t)) == prey;
        }

        private bool CanKeepEncircling((int, Thing) key, int now)
        {
            if (!encircleStarts.TryGetValue(key, out int start) || now - start > EncircleTicks + EncircleCooldownTicks)
            {
                encircleStarts[key] = now;
                return true;
            }

            return now - start <= EncircleTicks;
        }

        private bool CanKeepHolding(int lord, int now)
        {
            if (!holdStarts.TryGetValue(lord, out int start) || now - start > HoldTicks + HoldCooldownTicks)
            {
                holdStarts[lord] = now;
                return true;
            }

            return now - start <= HoldTicks;
        }

        private static Job GuardJob(Fighter fighter)
        {
            return fighter.pawn.Position.InHorDistOf(fighter.guardCell, GuardRadius)
                ? JobMaker.MakeJob(JobDefOf.Wait_Combat, GuardWaitTicks, true)
                : MoveJob(fighter.guardCell, LocomotionUrgency.Jog);
        }

        // 적 근거리가 달려오면 맞붙기 전에 물러납니다. 그동안 다른 조원이 쏘고, 자리를 잡으면 다시 쏩니다.
        private void PlanKiting(FactionPlan plan, List<Thing> targets, int now)
        {
            if (!Settings.kiteEnabled || !Settings.rangedEnabled)
            {
                return;
            }

            List<Pawn> threats = targets.Where(IsMeleeThreat).Cast<Pawn>().Where(p => p.pather.Moving).ToList();
            if (threats.Count == 0)
            {
                return;
            }

            List<Fighter> ranged = plan.fighters.Where(f => !f.Melee).ToList();
            List<Fighter> melee = plan.fighters.Where(f => f.Melee).ToList();
            foreach (Fighter fighter in ranged)
            {
                if (now < fighter.nextKiteTick || fighter.giver.GetType() != typeof(JobGiver_AIFightEnemies))
                {
                    continue;
                }

                Pawn threat = threats.MinBy(t => fighter.DistanceTo(t));
                float distance = fighter.DistanceTo(threat);
                float trigger = fighter.weaponClass == WeaponClass.Long ? KiteDistanceLong
                    : fighter.weaponClass == WeaponClass.Short ? KiteDistanceShort : KiteDistance;
                if (distance > trigger || distance < KiteMinDistance
                    || (distance > KiteAlwaysDistance && threat.mindState?.enemyTarget != fighter.pawn && threat.CurJob?.targetA.Thing != fighter.pawn)
                    || fighter.pawn.TicksPerMoveCardinal > threat.TicksPerMoveCardinal * 1.1f // 더 빠른 상대에게는 따라잡힘
                    || melee.Any(m => m.DistanceTo(threat) <= 4f)
                    || (fighter.squad != null && fighter.squad.members.Count(m => now < m.kiteUntil) >= Mathf.Max(1, fighter.squad.members.Count / 2))
                    || !ranged.Any(f => f != fighter && now >= f.kiteUntil && f.DistanceTo(fighter.pawn) <= KiteSupportRadius)
                    || !TryFindKiteCell(fighter.pawn, threat, threats, trigger * 0.8f, out IntVec3 cell))
                {
                    continue;
                }

                fighter.kiteCell = cell;
                fighter.kiteUntil = now + KiteTicks;
                fighter.nextKiteTick = now + KiteCooldownTicks;
                RethinkSoon(fighter);
            }
        }

        private static bool TryFindKiteCell(Pawn pawn, Pawn threat, List<Pawn> threats, float clearance, out IntVec3 cell)
        {
            Map map = pawn.Map;
            Vector2 from = Flat(pawn.Position);
            Vector2 away = (from - Flat(threat.Position)).normalized;
            foreach (int step in KiteSteps)
            {
                foreach (float angle in KiteAngles)
                {
                    float radians = angle * Mathf.Deg2Rad;
                    Vector2 direction = new Vector2(away.x * Mathf.Cos(radians) - away.y * Mathf.Sin(radians),
                        away.x * Mathf.Sin(radians) + away.y * Mathf.Cos(radians));
                    Vector2 point = from + direction * step;
                    cell = new IntVec3(Mathf.RoundToInt(point.x), 0, Mathf.RoundToInt(point.y));
                    IntVec3 spot = cell;
                    if (cell.InBounds(map) && !cell.CloseToEdge(map, 3) && cell.Standable(map)
                        && map.pawnDestinationReservationManager.CanReserve(cell, pawn, false)
                        && GenSight.LineOfSight(pawn.Position, cell, map)
                        && threats.All(t => t.Position.DistanceTo(spot) > clearance)
                        && pawn.CanReach(cell, PathEndMode.OnCell, Danger.Deadly))
                    {
                        return true;
                    }
                }
            }

            cell = IntVec3.Invalid;
            return false;
        }

        // 근거리가 사격 지원 없이 먼저 뛰어들지 않도록, 같은 무리의 원거리보다 앞서가면 걸음을 늦춥니다.
        // 원거리가 쏘기 시작하거나, 공격받거나, 적이 가까우면 바로 제 속도로 달려듭니다.
        private static void SetMeleePace(FactionPlan plan, List<Thing> targets, int now)
        {
            List<Thing> enemies = targets.Where(t => t.Spawned).ToList();
            foreach (IGrouping<Lord, Fighter> group in plan.fighters.GroupBy(f => f.pawn.GetLord()))
            {
                List<Fighter> melee = group.Where(f => f.Melee).ToList();
                List<Fighter> ranged = group.Where(f => !f.Melee).ToList();
                if (melee.Count == 0)
                {
                    continue;
                }

                melee.ForEach(f => f.paceUntil = 0);
                if (enemies.Count == 0 || ranged.Count == 0 || ranged.Any(f => f.squad?.target != null)
                    || group.Any(f => now - f.pawn.mindState.lastHarmTick < HarmedTicks))
                {
                    continue;
                }

                float rangedDistance = ranged.Average(f => enemies.Min(t => f.DistanceTo(t)));
                foreach (Fighter fighter in melee)
                {
                    float distance = enemies.Min(t => fighter.DistanceTo(t));
                    if (distance > MeleeChargeDistance && rangedDistance - distance > MeleeAheadDistance)
                    {
                        fighter.pace = MeleeAheadPace;
                        fighter.paceUntil = now + Settings.intervalTicks * 2;
                    }
                }
            }
        }

        // 걸어가던 중에 쏠 수 있는 대상이 생기면 도착할 때까지 기다리지 않고 바로 싸우게 합니다.
        private static void StopToShoot(FactionPlan plan, List<Thing> targets)
        {
            foreach (Fighter fighter in plan.fighters)
            {
                Job job = fighter.pawn.CurJob;
                if (fighter.Melee || job?.def != JobDefOf.Goto || Find.TickManager.TicksGame < fighter.kiteUntil)
                {
                    continue;
                }

                // 가까운 쏠 자리로 가는 마지막 구간은 그대로 둡니다.
                if (job.targetA.Cell == fighter.shootCell && fighter.shootCell.InHorDistOf(fighter.pawn.Position, MaxCoverRun))
                {
                    continue;
                }

                Thing squadTarget = fighter.squad?.target;
                if ((squadTarget != null && IsValidTarget(fighter, squadTarget) && CanHit(fighter, squadTarget))
                    || targets.Where(t => t.Spawned).OrderBy(t => fighter.DistanceTo(t)).Take(StopCandidates)
                        .Any(t => IsValidTarget(fighter, t) && CanHit(fighter, t)))
                {
                    RethinkSoon(fighter);
                }
            }
        }
        // 서서 쏘다가 쏠 수 있는 적이 없어지면, 대기가 끝날 때까지 기다리지 않고 바로 다음 자리를 찾게 합니다.
        private static void StopWaiting(FactionPlan plan, List<Thing> targets)
        {
            foreach (Fighter fighter in plan.fighters)
            {
                if (!fighter.Melee && fighter.pawn.CurJobDef == JobDefOf.Wait_Combat && !(fighter.pawn.stances.curStance is Stance_Busy)
                    && !targets.Any(t => t.Spawned && IsValidTarget(fighter, t) && CanHit(fighter, t)))
                {
                    RethinkSoon(fighter);
                }
            }
        }

        private int NextSquadNumber()
        {
            int number = 1;
            while (plans.Values.Any(p => p.squads.Any(s => s.number == number)))
            {
                number++;
            }

            return number;
        }

        // 이동·대기·파괴 작업은 오래 이어지므로 곧 다시 판단하게 합니다.
        // 게임은 지난 시간이 아니라 틱이 expiryInterval의 배수일 때만 재판단하므로, 값을 늘리지 않고 작게 둬야 합니다.
        private static void RethinkSoon(Fighter fighter)
        {
            Job job = fighter.pawn.CurJob;
            if (job == null || !job.checkOverrideOnExpire || (job.def != JobDefOf.Goto && job.def != JobDefOf.Wait_Combat && !(job.targetA.Thing is Building)))
            {
                return;
            }

            job.expiryInterval = RethinkTicks;
            fighter.rethinking = true;
            job.expireRequiresEnemiesNearby = false;
            job.intervalScalingTarget = TargetIndex.None;
        }

        private void FormSquads(FactionPlan plan, int size)
        {
            foreach (IGrouping<WeaponClass, Fighter> group in plan.fighters.Where(f => !f.Melee && f.squad == null).GroupBy(f => f.weaponClass))
            {
                List<Fighter> free = new List<Fighter>();
                foreach (Fighter fighter in group)
                {
                    FireSquad open = plan.squads.Where(s => s.weaponClass == group.Key && s.members.Count < size
                            && s.members[0].DistanceTo(fighter.pawn) <= SquadJoinRadius)
                        .OrderBy(s => s.members[0].DistanceTo(fighter.pawn)).FirstOrDefault();
                    if (open != null)
                    {
                        Join(open, fighter);
                    }
                    else
                    {
                        free.Add(fighter);
                    }
                }

                // 5명을 4+1이 아니라 3+2로 나누도록 남은 조 수에 맞춰 인원을 정합니다.
                while (free.Count > 1)
                {
                    int count = Mathf.CeilToInt(free.Count / (float)Mathf.CeilToInt(free.Count / (float)size));
                    Fighter first = free[0];
                    List<Fighter> picked = free.Where(f => f == first || f.DistanceTo(first.pawn) <= SquadJoinRadius)
                        .OrderBy(f => f == first ? -1f : f.DistanceTo(first.pawn)).Take(count).ToList();
                    free.RemoveAll(picked.Contains);
                    if (picked.Count < 2)
                    {
                        continue;
                    }

                    FireSquad squad = new FireSquad { number = NextSquadNumber(), weaponClass = group.Key };
                    picked.ForEach(f => Join(squad, f));
                    StartMuster(squad);
                    plan.squads.Add(squad);
                }
            }
        }

        private static void Join(FireSquad squad, Fighter fighter)
        {
            squad.members.Add(fighter);
            fighter.squad = squad;
            if (fighter != squad.Leader)
            {
                RethinkSoon(fighter); // 조장을 따라가게
            }
        }

        // 지금 쏠 수 있는 조원이 많은 대상을 먼저, 다음은 가까운 대상. 아무도 쏠 수 없으면 null(각자 기본 방식으로 접근).
        private static Thing ChooseSquadTarget(FireSquad squad, List<Thing> targets, Dictionary<Thing, int> squadsOn)
        {
            Fighter first = squad.members[0];
            Thing best = null;
            float bestScore = float.MinValue;
            foreach (Thing target in targets.Where(t => t.Spawned).OrderBy(t => first.DistanceTo(t)).Take(SquadCandidates))
            {
                int hits = squad.members.Count(m => IsValidTarget(m, target) && CanShootClear(m, target));
                if (hits == 0)
                {
                    continue;
                }

                float score = hits * 10f - first.DistanceTo(target) / 10f - squadsOn.TryGetValue(target, 0) * OtherSquadPenalty;
                if (Settings.holdEnabled && IsMeleeThreat(target))
                {
                    score += MeleeThreatBonus;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = target;
                }
            }

            return best;
        }

        // ---- 근거리 ----

        private static void PlanMelee(FactionPlan plan, List<Thing> targets, int now)
        {
            List<Fighter> melee = plan.fighters.Where(f => f.Melee).ToList();
            if (melee.Count == 0)
            {
                return;
            }

            foreach (Fighter fighter in melee)
            {
                CheckDragged(fighter, now);
            }

            // 이미 맡은 상대는 시야에서 잠깐 사라져도 유지합니다. 매번 새로 고르면 서로 상대를 바꾸며 왔다 갔다 합니다.
            Dictionary<Thing, int> load = new Dictionary<Thing, int>();
            List<Fighter> keeping = new List<Fighter>();
            foreach (Fighter fighter in melee)
            {
                Thing current = fighter.meleeTarget ?? fighter.pawn.mindState.enemyTarget;
                bool keep = current != null && !IsIgnored(fighter, current) && IsValidTarget(fighter, current) && CanReach(fighter, current);
                fighter.meleeTarget = keep ? current : null;
                if (keep)
                {
                    keeping.Add(fighter);
                    load[current] = load.TryGetValue(current, 0) + 1;
                }
            }

            foreach (Fighter fighter in keeping)
            {
                Thing better = FindBetterTarget(fighter, targets, load);
                if (better != null)
                {
                    load[fighter.meleeTarget]--;
                    load[better] = load.TryGetValue(better, 0) + 1;
                    fighter.meleeTarget = better;
                }
            }

            // 맡은 상대가 없는 사람은 상대와 가까운 순서로 고릅니다.
            List<Fighter> idle = new List<Fighter>();
            foreach (Fighter fighter in melee.Where(f => f.meleeTarget == null).OrderBy(f => NearestDistance(f, targets)))
            {
                fighter.meleeTarget = ChooseMeleeTarget(fighter, targets, load, true) ?? ChooseMeleeTarget(fighter, targets, load, false);
                if (fighter.meleeTarget == null)
                {
                    idle.Add(fighter);
                }
                else
                {
                    load[fighter.meleeTarget] = load.TryGetValue(fighter.meleeTarget, 0) + 1;
                }
            }

            // 보이는 상대가 없으면 가까이서 싸우는 동료를 돕습니다.
            List<Fighter> fighting = plan.fighters.Where(f => f.Target != null).ToList();
            foreach (Fighter fighter in idle)
            {
                fighter.meleeTarget = fighting.Where(f => f.DistanceTo(fighter.pawn) <= SupportRadius)
                    .OrderBy(f => f.DistanceTo(fighter.pawn)).Select(f => f.Target).Distinct().Take(MeleeTries)
                    .FirstOrDefault(t => !IsIgnored(fighter, t) && IsValidTarget(fighter, t) && CanReach(fighter, t));
            }
        }

        private static float NearestDistance(Fighter fighter, List<Thing> targets)
        {
            float nearest = float.MaxValue;
            foreach (Thing target in targets)
            {
                nearest = Mathf.Min(nearest, fighter.pawn.Position.DistanceToSquared(target.Position));
            }

            return nearest;
        }

        // 확실히 더 가까운 상대가 있거나, 지금 상대에게 정원보다 많이 몰려 있으면 빈자리가 있는 상대로 바꿉니다.
        private static Thing FindBetterTarget(Fighter fighter, List<Thing> targets, Dictionary<Thing, int> load)
        {
            Thing current = fighter.meleeTarget;
            float distance = fighter.DistanceTo(current);
            if (distance <= 2f)
            {
                return null; // 이미 맞붙어 있음
            }

            int limit = Settings.meleePerTarget;
            int extra = current is Pawn ? Mathf.Max(0, load[current] - limit) : 0;
            float maxDistance = distance - Mathf.Max(2f, distance * SwitchMargin) + extra * CrowdPenalty;
            return targets
                .Where(t => t != current && fighter.DistanceTo(t) < maxDistance && (!(t is Pawn) || load.TryGetValue(t, 0) < limit))
                .OrderBy(t => fighter.DistanceTo(t))
                .Take(MeleeTries)
                .FirstOrDefault(t => !IsIgnored(fighter, t) && IsValidTarget(fighter, t) && CanSense(fighter, t) && CanReach(fighter, t));
        }

        // 가까운 상대를 고르되 이미 맡은 사람이 있으면 그만큼 멀게 봅니다. respectLimit이면 정원이 찬 사람은 건너뜁니다.
        private static Thing ChooseMeleeTarget(Fighter fighter, List<Thing> targets, Dictionary<Thing, int> load, bool respectLimit)
        {
            int limit = Settings.meleePerTarget;
            return targets
                .Where(t => !respectLimit || !(t is Pawn) || load.TryGetValue(t, 0) < limit)
                .OrderBy(t => fighter.DistanceTo(t) + load.TryGetValue(t, 0) * CrowdPenalty)
                .Take(MeleeTries)
                .FirstOrDefault(t => !IsIgnored(fighter, t) && IsValidTarget(fighter, t) && CanSense(fighter, t) && CanReach(fighter, t));
        }

        private static bool CanSense(Fighter fighter, Thing target)
        {
            return fighter.DistanceTo(target) <= SenseRadius
                || GenSight.LineOfSight(fighter.pawn.Position, target.Position, fighter.pawn.Map);
        }

        // 상대가 계속 자리를 옮기는데 거리가 줄지 않으면 끌려다니는 것으로 보고 한동안 그 상대를 쫓지 않습니다.
        private static void CheckDragged(Fighter fighter, int now)
        {
            Thing target = fighter.meleeTarget;
            if (target == null || !target.Spawned || fighter.pawn.CurJobDef != JobDefOf.AttackMelee)
            {
                fighter.chased = null;
                return;
            }

            float distance = fighter.DistanceTo(target);
            if (fighter.chased != target || distance <= 2f || distance <= fighter.closest - 3f)
            {
                fighter.chased = target;
                fighter.chasedFrom = target.Position;
                fighter.closest = distance;
                fighter.progressTick = now;
            }
            else if (now - fighter.progressTick > DragTicks && !target.Position.InHorDistOf(fighter.chasedFrom, DragTargetMoved))
            {
                fighter.ignored = target;
                fighter.ignoredUntil = now + IgnoreTicks;
                fighter.chased = null;
            }
        }
    }
}
