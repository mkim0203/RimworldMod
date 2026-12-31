using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace FrontierRaids
{
    public enum PirateShipPhase
    {
        None,
        Landing,   // 착륙 연출 중
        Waiting,   // 착지 후 3시간
        Repairing, // 수리 중 ~ 이륙 대기
        TakingOff, // 이륙 연출 중
        Assault    // 1일 안에 수리 실패 또는 피해 10% 이상 → 정착지 공격
    }

    // 습격 21: 해적 부양선 1척의 진행 상태(저장됨).
    public class MapComponent_PirateGravship : MapComponent
    {
        public const string EngineDefName = "FrontierRaids_PirateGravEngine";
        public const int StartThrusterHitPoints = 10;
        public const int RepairTicksPerThruster = GenDate.TicksPerHour * 6;
        private const int RepairDelayTicks = GenDate.TicksPerHour * 3;
        private const int StayTicks = GenDate.TicksPerDay;
        private const int BoardBeforeTicks = GenDate.TicksPerHour;
        private const float RepairedHitPointsPct = 0.5f;
        private const float AssaultLossFraction = 0.1f;
        public const float ResponseRadius = 50f;                          // 부양선에서 이 거리 안에서만 반격
        public const float DutyRadius = ResponseRadius + 9f;              // 위 거리를 부양선 중심에서 잰 값(선체 반지름 약 9칸)
        private const float NearShipRadius = 5f;                          // 이만큼 다가온 적은 공격하지 않아도 상대
        private const int AggressorMemoryTicks = GenDate.TicksPerHour;    // 마지막 공격 뒤 이 시간이 지나면 잊음

        private PirateShipPhase phase;
        private Faction faction;
        private float points;
        private int landedTick;
        private IntVec3 center;
        private Building_PirateGravEngine engine;
        private List<Building> thrusters = new List<Building>();
        private List<Thing> structure = new List<Thing>(); // 선체·문·엔진·추진기(화물 제외)
        private List<Thing> cargo = new List<Thing>();
        private List<Pawn> pirates = new List<Pawn>();
        private HashSet<IntVec3> cells = new HashSet<IntVec3>();

        // 부양선이나 해적을 공격한 적과 마지막 공격 시각. 저장하지 않음(불러온 뒤 다시 공격받으면 채워짐).
        private readonly Dictionary<Thing, int> aggressors = new Dictionary<Thing, int>();
        private CellRect? shipRect;

        public MapComponent_PirateGravship(Map map) : base(map)
        {
        }

        public bool Active => phase != PirateShipPhase.None;
        public PirateShipPhase Phase => phase;
        public int TicksLeft => Mathf.Max(0, landedTick + StayTicks - Find.TickManager.TicksGame);
        public int TicksToRepairStart => Mathf.Max(0, landedTick + RepairDelayTicks - Find.TickManager.TicksGame);
        public int RepairedCount => thrusters.Count(IsRepaired);
        public int ThrusterCount => thrusters.Count(Exists);
        private bool AllRepaired => engine != null && engine.Spawned && thrusters.Any(Exists) && thrusters.Where(Exists).All(IsRepaired);

        // 완전히 부서진 추진기는 셈에서 뺍니다. 남은 추진기를 모두 고치면 이륙하고, 3기가 다 부서졌으면 이륙할 수 없습니다.
        private static bool Exists(Building thruster)
        {
            return thruster != null && thruster.Spawned;
        }

        // 다른 부양선(플레이어 것 포함)의 착륙·이륙·이동과 겹치면 안 됩니다.
        public static bool CutsceneFree => !WorldComponent_GravshipController.CutsceneInProgress && Find.CurrentGravship == null
            && !Find.GravshipController.LandingAreaConfirmationInProgress;

        public static bool IsShipThing(Thing thing)
        {
            if (thing == null || Current.ProgramState != ProgramState.Playing)
            {
                return false;
            }

            foreach (Map m in Find.Maps)
            {
                MapComponent_PirateGravship comp = m.GetComponent<MapComponent_PirateGravship>();
                if (comp != null && comp.Active && comp.structure.Contains(thing))
                {
                    return true;
                }
            }

            return false;
        }

        // 고장이 고쳐졌고 내구도가 절반 이상이면 수리된 것으로 봅니다 [해석]. 부서진 추진기는 수리할 수 없습니다.
        private static bool IsRepaired(Building thruster)
        {
            return Exists(thruster) && !thruster.IsBrokenDown()
                && thruster.HitPoints >= thruster.MaxHitPoints * RepairedHitPointsPct;
        }

        // ── 착륙 ─────────────────────────────────────────────

        // 부양선을 그 자리에 짓고 곧바로 게임의 Gravship으로 들어 올린 뒤(같은 순간이라 화면에는 안 보임) 원본 착륙 연출로 내려놓습니다.
        public bool BeginLanding(PirateShipLayout layout, IntVec3 landingCenter, Faction pirateFaction, float raidPoints)
        {
            ThingDef engineDef = DefDatabase<ThingDef>.GetNamedSilentFail(EngineDefName);
            if (engineDef == null)
            {
                return false;
            }

            Clear();
            phase = PirateShipPhase.Landing;
            faction = pirateFaction;
            points = raidPoints;
            center = landingCenter;
            cells = new HashSet<IntVec3>(layout.cells.Select(c => c + center));
            shipRect = null;

            CameraJumper.TryJump(center, map);
            ClearGround();
            Build(layout, engineDef);

            Gravship gravship = GravshipUtility.GenerateGravship(engine);
            GravshipLandingMarker marker = (GravshipLandingMarker)ThingMaker.MakeThing(ThingDefOf.GravshipLandingMarker);
            marker.gravship = gravship;
            marker.CacheCells();
            WorldComponent_GravshipController controller = Find.GravshipController;
            PirateShipCutscene.LandingMarker(controller) = marker;
            PirateShipCutscene.ZoomRange(controller) = PirateShipCutscene.LandingZoomRange();
            controller.InitiateLanding(gravship, map, gravship.originalPosition, Rot4.North);
            return true;
        }

        private void ClearGround()
        {
            foreach (IntVec3 c in cells)
            {
                foreach (Thing t in c.GetThingList(map).ToList())
                {
                    if (t is Pawn || (t.def.category == ThingCategory.Item && !t.def.IsNonResourceNaturalRock && !IsChunk(t)))
                    {
                        MoveOut(t);
                    }
                    else if (t.def.destroyable && !t.Destroyed)
                    {
                        t.Destroy(DestroyMode.Vanish);
                    }
                }
            }
        }

        private static bool IsChunk(Thing t)
        {
            return t.def.thingCategories != null
                && (t.def.thingCategories.Contains(ThingCategoryDefOf.StoneChunks) || t.def.thingCategories.Contains(ThingCategoryDefOf.Chunks));
        }

        private void MoveOut(Thing t)
        {
            IntVec3 dest = GenRadial.RadialCellsAround(t.Position, 25f, false)
                .FirstOrFallback(c => c.InBounds(map) && !cells.Contains(c) && c.Standable(map), IntVec3.Invalid);
            if (!dest.IsValid)
            {
                return;
            }

            if (t is Pawn pawn)
            {
                pawn.Position = dest;
                pawn.Notify_Teleported();
                return;
            }

            t.DeSpawn();
            GenPlace.TryPlaceThing(t, dest, map, ThingPlaceMode.Near, null, c => !cells.Contains(c));
        }

        private static readonly AccessTools.FieldRef<Flood, HashSet<IntVec3>[]> floodOpenCells =
            AccessTools.FieldRefAccess<Flood, HashSet<IntVec3>[]>("openCellWeights");

        // 바닥을 깔면 그 칸의 임시 물이 지워지는데, 홍수는 그 칸에서 계속 옆 칸으로 번지려고 해서
        // "Tried to set terrain ... to null" 오류가 납니다. 물에 잠긴 칸은 번지는 칸 목록에서 미리 뺍니다.
        private void DetachFloods()
        {
            List<IntVec3> wet = cells.Where(c => map.terrainGrid.TempTerrainAt(c) != null).ToList();
            if (wet.Count == 0)
            {
                return;
            }

            foreach (Flood flood in map.listerThings.AllThings.OfType<Flood>())
            {
                foreach (HashSet<IntVec3> open in floodOpenCells(flood))
                {
                    open?.ExceptWith(wet);
                }
            }
        }

        private void Build(PirateShipLayout layout, ThingDef engineDef)
        {
            DetachFloods();
            foreach (IntVec3 c in cells)
            {
                map.terrainGrid.SetFoundation(c, TerrainDefOf.Substructure);
            }

            foreach (IntVec3 c in layout.hull)
            {
                Place(ThingMaker.MakeThing(ThingDefOf.GravshipHull, ThingDefOf.Steel), c + center, Rot4.North);
            }

            foreach (IntVec3 c in layout.doors)
            {
                Place(ThingMaker.MakeThing(ThingDefOf.Door, ThingDefOf.Steel), c + center, Rot4.North);
            }

            engine = (Building_PirateGravEngine)Place(ThingMaker.MakeThing(engineDef), layout.engine + center, Rot4.North);
            engine.launchInfo = new LaunchInfo { doNegativeOutcome = false }; // 착륙 사고(랜덤 결과) 없음

            foreach (CellRect rect in layout.thrusters)
            {
                thrusters.Add((Building)PlaceIn(ThingDefOf.SmallThruster, rect, Rot4.East));
            }

            foreach (PirateShipFurniture item in layout.furniture)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(item.defName);
                if (def != null)
                {
                    PlaceIn(def, item.rect, item.rot);
                }
            }

            foreach (IntVec3 c in layout.body)
            {
                map.roofGrid.SetRoof(c + center, RoofDefOf.RoofConstructed);
            }
        }

        // 설계도의 칸(rect)을 정확히 차지하도록 놓습니다. 크기가 다르면(다른 모드가 바꾼 경우) 놓지 않습니다.
        private Thing PlaceIn(ThingDef def, CellRect rect, Rot4 rot)
        {
            CellRect wanted = rect.MovedBy(center);
            foreach (IntVec3 c in wanted)
            {
                if (GenAdj.OccupiedRect(c, rot, def.size) == wanted)
                {
                    return Place(ThingMaker.MakeThing(def, def.MadeFromStuff ? ThingDefOf.Steel : null), c, rot);
                }
            }

            return null;
        }

        private Thing Place(Thing thing, IntVec3 pos, Rot4 rot)
        {
            thing.SetFactionDirect(faction);
            structure.Add(thing);
            return GenSpawn.Spawn(thing, pos, map, rot);
        }

        // 원본 착륙 연출이 끝난 직후.
        public void Notify_Landed()
        {
            if (phase != PirateShipPhase.Landing)
            {
                return;
            }

            phase = PirateShipPhase.Waiting;
            landedTick = Find.TickManager.TicksGame;
            foreach (Building thruster in thrusters)
            {
                thruster.HitPoints = StartThrusterHitPoints;
                thruster.TryGetComp<CompBreakdownable>()?.DoBreakdown();
            }

            List<IntVec3> inside = cells.Where(c => c.Standable(map) && c.GetEdifice(map) == null && c.Roofed(map)).InRandomOrder().ToList();
            if (inside.Count == 0)
            {
                inside.Add(center);
            }

            SpawnCargo(inside);
            SpawnPirates(inside);
            HideInterior();
            Find.LetterStack.ReceiveLetter("FrontierRaids_GravshipLandedLabel".Translate(), "FrontierRaids_GravshipLandedText".Translate(faction.Name),
                LetterDefOf.ThreatBig, new LookTargets(engine), faction);
            Find.TickManager.slower.SignalForceNormalSpeedShort();
        }

        // 내부를 게임의 안개로 가립니다. 정착민이 문으로 들어가거나 선체·문·추진기가 부서지면 게임이 알아서 걷어 냅니다.
        // (해적이 문을 여닫는 것으로는 걷히지 않습니다.) 선체·문·추진기는 밖에서 보이므로 가리지 않습니다.
        private void HideInterior()
        {
            foreach (IntVec3 c in cells)
            {
                if (c.Roofed(map) && !(c.GetEdifice(map)?.def.MakeFog ?? false))
                {
                    map.fogGrid.Refog(CellRect.SingleCell(c));
                }
            }
        }

        private void RevealInterior()
        {
            foreach (IntVec3 c in cells)
            {
                if (c.InBounds(map) && c.Fogged(map))
                {
                    map.fogGrid.Unfog(c);
                }
            }
        }

        // 엔진이나 추진기를 선택했을 때 보이는 진행 상황(내부가 가려져 있어도 추진기는 밖에서 선택할 수 있음).
        public string StatusText()
        {
            switch (phase)
            {
                case PirateShipPhase.Waiting:
                    return "FrontierRaids_GravshipInspectWaiting".Translate(TicksToRepairStart.ToStringTicksToPeriod())
                        + "\n" + "FrontierRaids_GravshipInspectLeft".Translate(TicksLeft.ToStringTicksToPeriod());
                case PirateShipPhase.Repairing:
                    return "FrontierRaids_GravshipInspectRepairing".Translate(RepairedCount, ThrusterCount)
                        + "\n" + "FrontierRaids_GravshipInspectLeft".Translate(TicksLeft.ToStringTicksToPeriod());
                default:
                    return "";
            }
        }

        private void SpawnCargo(List<IntVec3> inside)
        {
            int i = 0;
            foreach (Thing thing in PirateShipCargo.Make(points))
            {
                if (GenPlace.TryPlaceThing(thing, inside[i++ % inside.Count], map, ThingPlaceMode.Near, out Thing placed, null, c => cells.Contains(c)))
                {
                    placed.SetForbidden(true, false);
                    if (!cargo.Contains(placed))
                    {
                        cargo.Add(placed);
                    }
                }
            }
        }

        private void SpawnPirates(List<IntVec3> inside)
        {
            IncidentParms parms = new IncidentParms
            {
                target = map,
                faction = faction,
                points = Mathf.Max(points, faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat) * 1.05f),
                raidStrategy = RaidStrategyDefOf.ImmediateAttack
            };
            PawnGroupMakerParms groupParms = IncidentParmsUtility.GetDefaultPawnGroupMakerParms(PawnGroupKindDefOf.Combat, parms);
            groupParms.generateFightersOnly = true;
            pirates = PawnGroupMakerUtility.GeneratePawns(groupParms).ToList();
            for (int i = 0; i < pirates.Count; i++)
            {
                GenSpawn.Spawn(pirates[i], inside[i % inside.Count], map);
            }

            if (pirates.Count > 0)
            {
                LordMaker.MakeNewLord(faction, new LordJob_PirateGravship(center), map, pirates);
            }
        }

        // ── 진행 ─────────────────────────────────────────────

        public override void MapComponentTick()
        {
            if (phase == PirateShipPhase.None || Find.TickManager.TicksGame % 60 != 0)
            {
                return;
            }

            if (phase == PirateShipPhase.Landing || phase == PirateShipPhase.TakingOff)
            {
                // 연출이 정상으로 끝났으면 여기 오지 않습니다. 연출이 중간에 끊긴 경우의 안전장치.
                if (!WorldComponent_GravshipController.CutsceneInProgress)
                {
                    if (phase == PirateShipPhase.Landing && engine != null && engine.Spawned)
                    {
                        Notify_Landed();
                    }
                    else
                    {
                        Clear();
                    }
                }

                return;
            }

            if (!pirates.Any(CanStillFight))
            {
                Defeated();
                return;
            }

            // 2026-12-31 사용자 요청: 사거리 긴 무기로 견제만 당하다 죽지 않도록, 피해가 크면 수리를 그만두고 모두 공격합니다.
            if (phase != PirateShipPhase.Assault && HeavyLosses)
            {
                StartAssault("FrontierRaids_GravshipAssaultLossesText");
                return;
            }

            if (phase != PirateShipPhase.Assault)
            {
                UpdateResponse();
            }

            int elapsed = Find.TickManager.TicksGame - landedTick;
            if (phase == PirateShipPhase.Waiting && elapsed >= RepairDelayTicks)
            {
                phase = PirateShipPhase.Repairing;
                Messages.Message("FrontierRaids_GravshipRepairStarted".Translate(), new TargetInfo(center, map), MessageTypeDefOf.NeutralEvent);
            }

            if (phase == PirateShipPhase.Repairing && elapsed >= StayTicks)
            {
                if (!AllRepaired)
                {
                    StartAssault("FrontierRaids_GravshipAssaultText");
                }
                else if (CutsceneFree)
                {
                    BeginTakeoff();
                }
            }
        }

        // 부양선 건물의 10% 이상이 파괴됐거나, 타고 온 사람의 10% 이상이 죽었으면 참(둘 중 하나, 동물은 세지 않음) [해석].
        // 부서진 건물과 시신까지 사라진 해적은 저장 후 불러오면 null이 되므로 null도 손실로 셉니다.
        private bool HeavyLosses =>
            LostEnough(structure.Count(t => t == null || t.Destroyed), structure.Count)
            || LostEnough(pirates.Count(p => p == null || (p.RaceProps.Humanlike && p.Dead)), pirates.Count(p => p == null || p.RaceProps.Humanlike));

        private static bool LostEnough(int lost, int total)
        {
            return lost > 0 && lost >= total * AssaultLossFraction;
        }

        // ── 반격 (2026-12-31 사용자 요청) ────────────────────
        // 목적은 수리하고 떠나는 것이라 먼저 공격하지 않습니다. 공격받으면 부양선에서 50칸 안에서만 반격하고,
        // 공격한 적이 더 멀리 있으면 쫓지 않고 부양선으로 돌아갑니다. 총공격으로 바뀐 뒤에는 쓰지 않습니다.

        private CellRect ShipRect => (shipRect ?? (shipRect = CellRect.FromCellList(cells))).Value;

        public bool CanRespondTo(Thing target)
        {
            if (target == null || !target.Spawned || target.Map != map || cells.Count == 0)
            {
                return false;
            }

            float distSquared = ShipRect.ClosestDistSquaredTo(target.Position);
            if (distSquared <= NearShipRadius * NearShipRadius)
            {
                return true;
            }

            return distSquared <= ResponseRadius * ResponseRadius && aggressors.TryGetValue(target, out int tick)
                && Find.TickManager.TicksGame - tick <= AggressorMemoryTicks;
        }

        // 새로 공격해 온 적이면 참.
        public bool RememberAggressor(Thing attacker)
        {
            if (attacker == null || faction == null || !attacker.HostileTo(faction))
            {
                return false;
            }

            bool isNew = !aggressors.ContainsKey(attacker);
            aggressors[attacker] = Find.TickManager.TicksGame;
            return isNew;
        }

        private void UpdateResponse()
        {
            int now = Find.TickManager.TicksGame;
            aggressors.RemoveAll(pair => !pair.Key.Spawned || now - pair.Value > AggressorMemoryTicks);

            // 맞기 전이라도 부양선이나 해적을 겨누고 있으면 공격으로 봅니다(건물을 쏘는 것도 여기서 알아챔).
            bool newAttack = false;
            foreach (IAttackTarget enemy in map.attackTargetsCache.TargetsHostileToFaction(faction))
            {
                LocalTargetInfo aim = enemy.TargetCurrentlyAimingAt;
                if (aim.IsValid && (ShipRect.Contains(aim.Cell) || (aim.Thing is Pawn pawn && pirates.Contains(pawn)) || structure.Contains(aim.Thing)))
                {
                    newAttack |= RememberAggressor(enemy.Thing);
                }
            }

            foreach (Pawn p in pirates.Where(CanStillFight).ToList())
            {
                if (p.InMentalState || p.jobs == null)
                {
                    continue;
                }

                if (p.mindState.duty != null)
                {
                    p.mindState.duty.radius = DutyRadius; // 이 변경 전 저장 파일은 22칸으로 저장돼 있음
                }

                if (p.mindState.enemyTarget != null && !CanRespondTo(p.mindState.enemyTarget))
                {
                    // 상대가 멀어졌으니 쫓기를 그만두고 돌아갑니다.
                    p.mindState.enemyTarget = null;
                    JobDef current = p.CurJobDef;
                    if (current == JobDefOf.AttackMelee || current == JobDefOf.Goto || current == JobDefOf.Wait_Combat)
                    {
                        p.jobs.EndCurrentJob(JobCondition.InterruptForced);
                    }
                }
                else if (newAttack && p.mindState.enemyTarget == null)
                {
                    p.jobs.CheckForJobOverride();
                }
            }
        }

        private bool CanStillFight(Pawn p)
        {
            return p != null && !p.Dead && p.Spawned && p.Map == map && !p.Downed && p.Faction == faction && !p.IsPrisoner;
        }

        // 이륙 1시간 전에 수리가 끝나 있으면 배 안으로 모입니다.
        public bool ShouldBoard => phase == PirateShipPhase.Repairing && AllRepaired && TicksLeft <= BoardBeforeTicks;

        public bool OnShip(IntVec3 c)
        {
            return cells.Contains(c);
        }

        public IntVec3 RandomDeckCell(Pawn pawn)
        {
            return cells.Where(c => c.Standable(map) && c.GetEdifice(map) == null && !c.IsForbidden(pawn)
                    && pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly))
                .RandomElementWithFallback(IntVec3.Invalid);
        }

        public Building ThrusterToRepair(Pawn pawn)
        {
            if (phase != PirateShipPhase.Repairing)
            {
                return null;
            }

            return thrusters
                .Where(t => NeedsRepair(t) && pawn.CanReserveAndReach(t, PathEndMode.Touch, Danger.Deadly))
                .OrderBy(t => t.IsBrokenDown() ? 0 : 1)
                .ThenBy(t => t.Position.DistanceToSquared(pawn.Position))
                .FirstOrDefault();
        }

        public static bool NeedsRepair(Building t)
        {
            return t != null && t.Spawned && (t.IsBrokenDown() || t.HitPoints < t.MaxHitPoints);
        }

        private void StartAssault(string letterTextKey)
        {
            phase = PirateShipPhase.Assault;
            List<Pawn> attackers = pirates.Where(CanStillFight).ToList();
            LeaveLord(attackers);
            LordMaker.MakeNewLord(faction, new LordJob_AssaultColony(faction), map, attackers);
            foreach (Pawn p in attackers)
            {
                p.jobs?.EndCurrentJob(JobCondition.InterruptForced);
            }

            Find.LetterStack.ReceiveLetter("FrontierRaids_GravshipAssaultLabel".Translate(), letterTextKey.Translate(faction.Name),
                LetterDefOf.ThreatBig, new LookTargets(attackers), faction);
            Find.TickManager.slower.SignalForceNormalSpeedShort();
        }

        private static void LeaveLord(List<Pawn> pawns)
        {
            foreach (Pawn p in pawns)
            {
                p.GetLord()?.Notify_PawnLost(p, PawnLostCondition.ForcedToJoinOtherLord, null);
            }
        }

        // 싸울 수 있는 해적이 더 없음: 선체는 무너져 사라지고 화물만 남습니다(사용자 결정: 화물만 획득).
        private void Defeated()
        {
            RevealInterior();
            foreach (IntVec3 c in cells)
            {
                if (map.terrainGrid.FoundationAt(c) == TerrainDefOf.Substructure)
                {
                    map.roofGrid.SetRoof(c, null);
                }
            }

            foreach (Thing t in structure)
            {
                if (t != null && !t.Destroyed)
                {
                    if (t.Spawned)
                    {
                        FleckMaker.ThrowDustPuffThick(t.DrawPos, map, 1.5f, Color.gray);
                    }

                    t.Destroy(DestroyMode.Vanish);
                }
            }

            foreach (IntVec3 c in cells)
            {
                if (map.terrainGrid.FoundationAt(c) == TerrainDefOf.Substructure)
                {
                    map.terrainGrid.RemoveFoundation(c, false);
                }
            }

            List<Thing> left = cargo.Where(t => t != null && !t.Destroyed && t.Spawned && t.Map == map).ToList();
            foreach (Thing t in left)
            {
                t.SetForbidden(false, false);
            }

            Find.LetterStack.ReceiveLetter("FrontierRaids_GravshipDefeatedLabel".Translate(), "FrontierRaids_GravshipDefeatedText".Translate(),
                LetterDefOf.PositiveEvent, left.Count > 0 ? new LookTargets(left) : new LookTargets(center, map));
            Clear();
        }

        // ── 이륙 ─────────────────────────────────────────────

        private void BeginTakeoff()
        {
            phase = PirateShipPhase.TakingOff;
            RevealInterior(); // 안개가 남으면 이륙 연출에서 배가 가려집니다.
            cells.UnionWith(engine.ValidSubstructure);
            CameraJumper.TryJump(center, map);

            // 배에 탄 해적은 맵을 떠나고, 배 밖의 해적은 걸어서 떠납니다. 정착민·동물 등은 배 밖으로 옮깁니다.
            List<Pawn> outside = new List<Pawn>();
            foreach (Pawn p in pirates.Where(p => p != null && !p.Dead && p.Spawned && p.Map == map && p.Faction == faction && !p.IsPrisoner).ToList())
            {
                if (cells.Contains(p.Position))
                {
                    p.ExitMap(false, Rot4.Random);
                }
                else if (!p.Downed)
                {
                    outside.Add(p);
                }
            }

            if (outside.Count > 0)
            {
                LeaveLord(outside);
                LordMaker.MakeNewLord(faction, new LordJob_ExitMapBest(LocomotionUrgency.Jog, true, true), map, outside);
            }

            foreach (IntVec3 c in cells)
            {
                foreach (Thing t in c.GetThingList(map).ToList())
                {
                    if (t is Pawn || (t is Corpse corpse && corpse.InnerPawn?.Faction == Faction.OfPlayer))
                    {
                        MoveOut(t);
                    }
                }
            }

            engine.launchInfo = new LaunchInfo { doNegativeOutcome = false };
            Find.GravshipController.InitiateTakeoff(engine, map.Tile);
        }

        // 원본 이륙 연출이 끝난 직후. 배와 화물은 사라지고 있던 자리가 불탑니다.
        public void Notify_TookOff(Gravship gravship)
        {
            foreach (Thing t in gravship.Things.ToList())
            {
                if (!t.Destroyed)
                {
                    t.Destroy(DestroyMode.Vanish);
                }
            }

            map.substructureGrid.MarkDirty();
            foreach (IntVec3 c in cells)
            {
                if (!c.InBounds(map))
                {
                    continue;
                }

                // 맨땅에는 불이 붙지 않으므로 연료를 먼저 뿌립니다.
                FilthMaker.TryMakeFilth(c, map, ThingDefOf.Filth_Fuel);
                FireUtility.TryStartFireIn(c, map, Rand.Range(0.4f, 0.9f), null);
            }

            Find.LetterStack.ReceiveLetter("FrontierRaids_GravshipLeftLabel".Translate(), "FrontierRaids_GravshipLeftText".Translate(),
                LetterDefOf.NeutralEvent, new LookTargets(center, map));
            Clear();
        }

        private void Clear()
        {
            phase = PirateShipPhase.None;
            engine = null;
            faction = null;
            thrusters.Clear();
            structure.Clear();
            cargo.Clear();
            pirates.Clear();
            cells.Clear();
            aggressors.Clear();
            shipRect = null;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref phase, "pirateShipPhase", PirateShipPhase.None);
            if (Scribe.mode == LoadSaveMode.Saving && phase == PirateShipPhase.None)
            {
                return;
            }

            Scribe_References.Look(ref faction, "pirateShipFaction");
            Scribe_Values.Look(ref points, "pirateShipPoints");
            Scribe_Values.Look(ref landedTick, "pirateShipLandedTick");
            Scribe_Values.Look(ref center, "pirateShipCenter");
            Scribe_References.Look(ref engine, "pirateShipEngine");
            Scribe_Collections.Look(ref thrusters, "pirateShipThrusters", LookMode.Reference);
            Scribe_Collections.Look(ref structure, "pirateShipStructure", LookMode.Reference);
            Scribe_Collections.Look(ref cargo, "pirateShipCargo", LookMode.Reference);
            Scribe_Collections.Look(ref pirates, "pirateShipPirates", LookMode.Reference);
            Scribe_Collections.Look(ref cells, "pirateShipCells", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                thrusters = thrusters ?? new List<Building>();
                structure = structure ?? new List<Thing>();
                cargo = cargo ?? new List<Thing>();
                pirates = pirates ?? new List<Pawn>();
                cells = cells ?? new HashSet<IntVec3>();
                if (phase != PirateShipPhase.None && !ModsConfig.OdysseyActive)
                {
                    Clear();
                }
            }
        }
    }

    // 해적 부양선 엔진. 별도 Def라 게임이 플레이어의 중력 엔진으로 착각하지 않습니다(퀘스트·건설 범위 등). 점유·조사할 수 없습니다.
    public class Building_PirateGravEngine : Building_GravEngine
    {
        public override AcceptanceReport ClaimableBy(Faction by)
        {
            return false;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            yield break;
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            yield break;
        }

        public override string GetInspectString()
        {
            MapComponent_PirateGravship comp = Spawned ? Map.GetComponent<MapComponent_PirateGravship>() : null;
            return comp == null ? "" : comp.StatusText();
        }
    }

    // 해적 행동: 부양선 방어 + 수리. 도망가지 않습니다. 이륙·총공격 전환은 MapComponent_PirateGravship이 합니다.
    public class LordJob_PirateGravship : LordJob
    {
        private IntVec3 center;

        public LordJob_PirateGravship()
        {
        }

        public LordJob_PirateGravship(IntVec3 center)
        {
            this.center = center;
        }

        public override bool AddFleeToil => false;

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            graph.StartingToil = new LordToil_PirateGravship(center);
            return graph;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref center, "center");
        }
    }

    public class LordToil_PirateGravship : LordToil
    {
        private readonly IntVec3 center;

        public LordToil_PirateGravship(IntVec3 center)
        {
            this.center = center;
        }

        public override IntVec3 FlagLoc => center;
        public override bool AllowSatisfyLongNeeds => false;

        public override void UpdateAllDuties()
        {
            DutyDef duty = DefDatabase<DutyDef>.GetNamed("FrontierRaids_RepairPirateGravship");
            foreach (Pawn p in lord.ownedPawns)
            {
                p.mindState.duty = new PawnDuty(duty, center, MapComponent_PirateGravship.DutyRadius);
            }
        }

        public override void Notify_PawnDamaged(Pawn victim, DamageInfo dinfo)
        {
            base.Notify_PawnDamaged(victim, dinfo);
            lord.Map?.GetComponent<MapComponent_PirateGravship>()?.RememberAggressor(dinfo.Instigator);
        }
    }

    // 반격: 부양선이나 해적을 공격한 적(또는 부양선 바로 옆까지 온 적)만, 부양선에서 50칸 안에서 상대합니다.
    public class JobGiver_DefendPirateGravship : JobGiver_AIFightEnemy
    {
        // 도망가는 적을 오래 쫓지 않도록 짧은 간격으로 다시 판단합니다(원본 360~480).
        protected override IntRange ExpiryInterval_Melee => new IntRange(120, 180);

        private static MapComponent_PirateGravship Comp(Pawn pawn)
        {
            return pawn.Map?.GetComponent<MapComponent_PirateGravship>();
        }

        // 원본은 눈에 보이는 폰만 노려서, 선체 안에 있는 해적은 밖에서 쏘는 적을 알아채지 못합니다. 그래서 시야 조건을 뺍니다.
        protected override Thing FindAttackTarget(Pawn pawn)
        {
            MapComponent_PirateGravship comp = Comp(pawn);
            if (comp == null)
            {
                return null;
            }

            return AttackTargetFinder.BestAttackTarget(pawn,
                TargetScanFlags.NeedReachableIfCantHitFromMyPos | TargetScanFlags.NeedThreat | TargetScanFlags.NeedActiveThreat,
                t => comp.CanRespondTo(t) && ExtraTargetValidator(pawn, t))?.Thing;
        }

        protected override bool ShouldLoseTarget(Pawn pawn)
        {
            return base.ShouldLoseTarget(pawn) || Comp(pawn)?.CanRespondTo(pawn.mindState.enemyTarget) != true;
        }

        protected override bool TryFindShootingPosition(Pawn pawn, out IntVec3 dest, Verb verbToUse = null)
        {
            Thing target = pawn.mindState.enemyTarget;
            Verb verb = verbToUse ?? pawn.TryGetAttackVerb(target, true, false);
            if (verb == null)
            {
                dest = IntVec3.Invalid;
                return false;
            }

            return CastPositionFinder.TryFindCastPosition(new CastPositionRequest
            {
                caster = pawn,
                target = target,
                verb = verb,
                maxRangeFromTarget = verb.EffectiveRange,
                locus = pawn.mindState.duty.focus.Cell,
                maxRangeFromLocus = MapComponent_PirateGravship.DutyRadius,
                wantCoverFromTarget = verb.EffectiveRange > 7f
            }, out dest);
        }
    }

    // 적이 없을 때: 수리할 추진기가 있으면 수리, 이륙 직전이면 배 안에서 대기.
    public class JobGiver_RepairPirateThruster : ThinkNode_JobGiver
    {
        private const int RecheckTicks = 250; // 이 간격으로 싸울 적이 있는지 다시 봅니다(피해를 받으면 바로).

        protected override Job TryGiveJob(Pawn pawn)
        {
            MapComponent_PirateGravship comp = pawn.Map?.GetComponent<MapComponent_PirateGravship>();
            if (comp == null || !comp.Active)
            {
                return null;
            }

            if (comp.ShouldBoard)
            {
                IntVec3 cell = comp.OnShip(pawn.Position) ? pawn.Position : comp.RandomDeckCell(pawn);
                if (!cell.IsValid)
                {
                    return null;
                }

                Job board = JobMaker.MakeJob(cell == pawn.Position ? JobDefOf.Wait_Combat : JobDefOf.Goto, cell);
                board.expiryInterval = RecheckTicks;
                board.checkOverrideOnExpire = true;
                return board;
            }

            // 해적이 데려온 동물은 방어와 탑승만 하고 수리는 하지 않습니다.
            if (!pawn.RaceProps.Humanlike || !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
            {
                return null;
            }

            Building thruster = comp.ThrusterToRepair(pawn);
            if (thruster == null)
            {
                return null;
            }

            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("FrontierRaids_RepairPirateThruster"), thruster);
            job.expiryInterval = RecheckTicks;
            job.checkOverrideOnExpire = true;
            return job;
        }
    }

    // 추진기 하나를 해적 1명이 6시간에 고칩니다. 내구도로 진행되므로 방해받아 멈춰도 이어서 수리합니다. 다 차면 고장이 풀립니다.
    public class JobDriver_RepairPirateThruster : JobDriver
    {
        private float progress;

        private Building Thruster => (Building)job.targetA.Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => !pawn.RaceProps.Humanlike); // 수정 전 저장에서 이미 수리 중이던 동물도 멈춥니다.
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

            Toil repair = ToilMaker.MakeToil("RepairPirateThruster");
            repair.defaultCompleteMode = ToilCompleteMode.Never;
            repair.tickIntervalAction = delta =>
            {
                Building thruster = Thruster;
                pawn.rotationTracker.FaceTarget(thruster);
                progress += delta * (float)(thruster.MaxHitPoints - MapComponent_PirateGravship.StartThrusterHitPoints)
                    / MapComponent_PirateGravship.RepairTicksPerThruster;
                int whole = Mathf.FloorToInt(progress);
                if (whole > 0)
                {
                    progress -= whole;
                    thruster.HitPoints = Mathf.Min(thruster.HitPoints + whole, thruster.MaxHitPoints);
                }

                if (thruster.HitPoints >= thruster.MaxHitPoints)
                {
                    CompBreakdownable breakdown = thruster.TryGetComp<CompBreakdownable>();
                    if (breakdown != null && breakdown.BrokenDown)
                    {
                        breakdown.Notify_Repaired();
                    }

                    ReadyForNextToil();
                }
            };
            repair.WithEffect(EffecterDefOf.ConstructMetal, TargetIndex.A);
            yield return repair;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref progress, "progress");
        }
    }

    // 게임 원본 착륙·이륙 연출을 해적 부양선에도 쓰기 위한 접근과 패치.
    public static class PirateShipCutscene
    {
        public static readonly AccessTools.FieldRef<WorldComponent_GravshipController, GravshipLandingMarker> LandingMarker =
            AccessTools.FieldRefAccess<WorldComponent_GravshipController, GravshipLandingMarker>("landingMarker");

        public static readonly AccessTools.FieldRef<WorldComponent_GravshipController, FloatRange> ZoomRange =
            AccessTools.FieldRefAccess<WorldComponent_GravshipController, FloatRange>("zoomRange");

        // 원본은 카메라 크기 범위(zoomRange)를 이륙할 때만 정하고 착륙은 그 값을 이어서 씁니다. 해적 부양선은 이륙 없이 착륙하므로
        // 값이 0으로 남아 카메라가 끝까지 확대되고 화면이 검어집니다. 원본(GetCutsceneZoomRange)과 같은 계산으로 미리 채웁니다.
        public static FloatRange LandingZoomRange()
        {
            CameraMapConfig config = Find.CameraDriver.config;
            return config.gravshipEnableOverrideSizeRange
                ? config.gravshipOverrideSizeRange
                : new FloatRange(Mathf.Max(config.sizeRange.min, config.sizeRange.max / 2f), config.sizeRange.max);
        }

        private static readonly System.Reflection.MethodInfo resetCutscene =
            AccessTools.Method(typeof(WorldComponent_GravshipController), "ResetCutscene");

        public static bool landingPirateShip;

        public static bool IsPirate(Gravship gravship)
        {
            return gravship?.Engine is Building_PirateGravEngine;
        }

        public static void Reset(WorldComponent_GravshipController controller)
        {
            resetCutscene.Invoke(controller, null);
        }
    }

    // 착륙이 끝나면 해적·화물 배치. 플레이어 부양선용 처리(시나리오 알림)는 막습니다.
    [HarmonyPatch(typeof(WorldComponent_GravshipController), "LandingEnded")]
    public static class Patch_GravshipController_LandingEnded
    {
        public static void Prefix(Gravship ___gravship, Map ___map, out Map __state)
        {
            __state = PirateShipCutscene.IsPirate(___gravship) ? ___map : null;
            PirateShipCutscene.landingPirateShip = __state != null;
        }

        public static void Postfix(WorldComponent_GravshipController __instance, Map __state)
        {
            PirateShipCutscene.landingPirateShip = false;
            if (__state != null)
            {
                PirateShipCutscene.LandingMarker(__instance) = null;
                __state.GetComponent<MapComponent_PirateGravship>()?.Notify_Landed();
            }
        }
    }

    [HarmonyPatch(typeof(Scenario), nameof(Scenario.PostGravshipLanded))]
    public static class Patch_Scenario_PostGravshipLanded
    {
        public static bool Prefix()
        {
            return !PirateShipCutscene.landingPirateShip;
        }
    }

    // 원본은 이륙이 끝나면 출발한 맵을 버리고(AbandonMap) 부양선을 세계 지도로 보냅니다.
    // 해적 부양선이면 그 처리를 절대 실행하지 않고, 연출 정리만 똑같이 합니다.
    [HarmonyPatch(typeof(WorldComponent_GravshipController), "TakeoffEnded")]
    public static class Patch_GravshipController_TakeoffEnded
    {
        public static bool Prefix(WorldComponent_GravshipController __instance, ref Gravship ___gravship, ref Map ___map, GravshipAudio ___gravshipAudio)
        {
            if (!PirateShipCutscene.IsPirate(___gravship))
            {
                return true;
            }

            Gravship gravship = ___gravship;
            Map map = ___map;
            ___gravship = null;
            ___map = null;
            Current.Game.Gravship = null;
            Find.CameraDriver.shaker.StopAllShaking();
            Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
            ___gravshipAudio.EndTakeoff();
            PirateShipCutscene.Reset(__instance);
            map?.GetComponent<MapComponent_PirateGravship>()?.Notify_TookOff(gravship);
            return false;
        }
    }

    // 원본은 추진기·조종석이 하나도 인식되지 않으면 출발 방향을 구하다 오류가 납니다. 해적 부양선은 오른쪽(추진기 반대쪽)으로 정합니다.
    [HarmonyPatch(typeof(Gravship), "DetermineLaunchDirection")]
    public static class Patch_Gravship_DetermineLaunchDirection
    {
        public static void Prefix(Gravship __instance)
        {
            if (PirateShipCutscene.IsPirate(__instance) && __instance.launchDirection == IntVec3.Zero)
            {
                __instance.launchDirection = IntVec3.East;
            }
        }
    }

    // 원본은 플레이어 건물 중에서만 중력 엔진을 찾아서 해적 추진기는 꺼진 것으로 봅니다(분사 불꽃이 안 나옴).
    [HarmonyPatch(typeof(CompGravshipFacility), nameof(CompGravshipFacility.CanBeActive), MethodType.Getter)]
    public static class Patch_CompGravshipFacility_CanBeActive
    {
        public static void Postfix(CompGravshipFacility __instance, ref bool __result)
        {
            if (!__result && __instance.parent.Faction != Faction.OfPlayer && MapComponent_PirateGravship.IsShipThing(__instance.parent))
            {
                __result = true;
            }
        }
    }

    [HarmonyPatch(typeof(CompGravshipThruster), nameof(CompGravshipThruster.CompInspectStringExtra))]
    public static class Patch_CompGravshipThruster_Inspect
    {
        public static void Postfix(CompGravshipThruster __instance, ref string __result)
        {
            Thing thruster = __instance.parent;
            if (!thruster.Spawned || thruster.Faction == Faction.OfPlayer || !MapComponent_PirateGravship.IsShipThing(thruster))
            {
                return;
            }

            string status = thruster.Map.GetComponent<MapComponent_PirateGravship>().StatusText();
            if (!status.NullOrEmpty())
            {
                __result = __result.NullOrEmpty() ? status : __result + "\n" + status;
            }
        }
    }

    // 사용자 결정: 화물만 획득. 선체·문·추진기는 점유·해체할 수 없고 부서져도 자원이 나오지 않습니다.
    [HarmonyPatch(typeof(Building), nameof(Building.ClaimableBy))]
    public static class Patch_Building_ClaimableBy_PirateShip
    {
        public static void Postfix(Building __instance, ref AcceptanceReport __result)
        {
            if (__result.Accepted && MapComponent_PirateGravship.IsShipThing(__instance))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch(typeof(GenLeaving), nameof(GenLeaving.CanBuildingLeaveResources))]
    public static class Patch_GenLeaving_PirateShip
    {
        public static void Postfix(Thing destroyedThing, ref bool __result)
        {
            if (__result && MapComponent_PirateGravship.IsShipThing(destroyedThing))
            {
                __result = false;
            }
        }
    }
}
