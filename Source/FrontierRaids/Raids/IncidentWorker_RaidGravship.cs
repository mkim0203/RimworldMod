using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace FrontierRaids
{
    // 습격 21 (2026-12-23 사용자 요청, docs/tasks/RAID21.md): 중력부양선 비상 착지. (Odyssey 필요)
    //   불법 상단(해적) 부양선이 맵 모서리에 비상 착지 → 3시간 뒤부터 엔진(추진기) 수리 → 1일 뒤 전부 수리됐으면 화물과 함께 이륙하고
    //   자리가 불탐. 하나라도 수리가 안 됐으면 정착지를 공격. 해적이 모두 쓰러지면 화물만 남음.
    //   착륙·이륙 연출은 게임의 WorldComponent_GravshipController를 그대로 씁니다. 진행은 MapComponent_PirateGravship.
    public class IncidentWorker_RaidGravship : IncidentWorker_FrontierRaid
    {
        private const float MinPoints = 300f;

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return base.CanFireNowSub(parms)
                && parms.target is Map map
                && CanStartOn(map)
                && FindFaction(parms) != null
                && PirateShipSite.TryFind(map, PirateShipLayout.Make(PirateShipShape.Square), out _);
        }

        private static bool CanStartOn(Map map)
        {
            MapComponent_PirateGravship comp = map.GetComponent<MapComponent_PirateGravship>();
            return comp != null && !comp.Active && MapComponent_PirateGravship.CutsceneFree;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            if (map == null || !ModsConfig.OdysseyActive || !CanStartOn(map))
            {
                return false;
            }

            Faction faction = FindFaction(parms);
            if (faction == null)
            {
                return false;
            }

            // 모양은 랜덤. 고른 모양이 들어갈 자리가 없으면 다른 모양을 시도합니다.
            foreach (PirateShipShape shape in new[] { PirateShipShape.Triangle, PirateShipShape.Circle, PirateShipShape.Square }.InRandomOrder())
            {
                PirateShipLayout layout = PirateShipLayout.Make(shape);
                if (PirateShipSite.TryFind(map, layout, out IntVec3 center))
                {
                    return map.GetComponent<MapComponent_PirateGravship>()
                        .BeginLanding(layout, center, faction, Mathf.Max(parms.points, MinPoints));
                }
            }

            return false;
        }

        // 해적 세력 우선. 적대 해적이 없으면 다른 적대 인간 세력 [해석].
        private Faction FindFaction(IncidentParms parms)
        {
            Faction chosen = parms.faction ?? FrontierRaidUtility.forcedFaction;
            if (chosen != null)
            {
                return !chosen.defeated && chosen.def.humanlikeFaction && chosen.HostileTo(Faction.OfPlayer) ? chosen : null;
            }

            return Find.FactionManager.AllFactions
                .Where(f => f.def.defName.StartsWith("Pirate") && f.def.humanlikeFaction && f.HostileTo(Faction.OfPlayer)
                    && FactionCanBeGroupSource(f, parms, false))
                .RandomElementWithFallback()
                ?? FrontierRaidUtility.RandomHostileHumanlikeFaction(this, parms);
        }

        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
        }
    }

    public enum PirateShipShape
    {
        Triangle, // ▷
        Circle,   // ○
        Square    // □
    }

    // 부양선 설계도. 좌표는 모두 중심(0,0) 기준. 추진기 3개는 왼쪽에 있고 왼쪽으로 분사합니다.
    public class PirateShipLayout
    {
        public const int ExhaustLength = 5; // SmallThruster의 exclusionAreaSize

        public readonly HashSet<IntVec3> body = new HashSet<IntVec3>();
        public readonly HashSet<IntVec3> hull = new HashSet<IntVec3>();
        public readonly HashSet<IntVec3> cells = new HashSet<IntVec3>(); // 바닥 전체(body + 추진기 자리)
        public readonly HashSet<IntVec3> exhaust = new HashSet<IntVec3>();
        public readonly List<IntVec3> doors = new List<IntVec3>();
        public readonly List<CellRect> thrusters = new List<CellRect>();
        public readonly List<PirateShipFurniture> furniture = new List<PirateShipFurniture>();
        public IntVec3 engine;

        public static PirateShipLayout Make(PirateShipShape shape)
        {
            PirateShipLayout layout = new PirateShipLayout();
            for (int x = -9; x <= 9; x++)
            {
                for (int z = -9; z <= 9; z++)
                {
                    if (Inside(shape, x, z))
                    {
                        layout.body.Add(new IntVec3(x, 0, z));
                    }
                }
            }

            foreach (IntVec3 c in layout.body)
            {
                if (GenAdj.AdjacentCells.Any(d => !layout.body.Contains(c + d)))
                {
                    layout.hull.Add(c);
                }
            }

            layout.cells.AddRange(layout.body);
            layout.engine = shape == PirateShipShape.Triangle ? new IntVec3(-2, 0, 0) : IntVec3.Zero;

            foreach (int z in shape == PirateShipShape.Circle ? new[] { -4, 0, 4 } : new[] { -5, 0, 5 })
            {
                int left = layout.body.Where(c => c.z == z).Min(c => c.x);
                layout.thrusters.Add(new CellRect(left - 1, z, 2, 1));
                layout.hull.Remove(new IntVec3(left, 0, z));
                layout.cells.Add(new IntVec3(left - 1, 0, z));
                for (int i = 1; i <= ExhaustLength; i++)
                {
                    layout.exhaust.Add(new IntVec3(left - 1 - i, 0, z));
                }
            }

            if (shape == PirateShipShape.Triangle)
            {
                layout.doors.Add(new IntVec3(-8, 0, -3));
                layout.doors.Add(new IntVec3(-8, 0, 3));
            }
            else
            {
                // 오른쪽 끝은 조종석 자리라 문은 위아래에만 둡니다.
                int edge = shape == PirateShipShape.Circle ? 8 : 7;
                layout.doors.Add(new IntVec3(0, 0, edge));
                layout.doors.Add(new IntVec3(0, 0, -edge));
            }

            foreach (IntVec3 door in layout.doors)
            {
                layout.hull.Remove(door);
            }

            layout.Furnish(shape);
            return layout;
        }

        // 내부 꾸미기: 오른쪽 끝 조종석, 위아래 벽 쪽 침실, 왼쪽 연료 탱크와 식탁. 나머지 빈칸은 화물 자리입니다.
        private void Furnish(PirateShipShape shape)
        {
            switch (shape)
            {
                case PirateShipShape.Triangle:
                    Cockpit(3);
                    hull.Add(new IntVec3(5, 0, 0)); // 조종 장치 뒤의 좁은 틈은 막습니다.
                    hull.Add(new IntVec3(6, 0, 0));
                    foreach (bool top in new[] { true, false })
                    {
                        AddMirrored(PirateShipFurniture.Bed, -4, 4, 1, 2, top);
                        AddMirrored(PirateShipFurniture.Bed, -3, 3, 1, 2, top);
                        AddMirrored(PirateShipFurniture.EndTable, -2, 4, 1, 1, top);
                        AddMirrored(PirateShipFurniture.FuelTank, -6, 4, 2, 2, top);
                        AddMirrored(PirateShipFurniture.Dresser, -1, 3, 2, 1, top);
                    }

                    break;
                case PirateShipShape.Circle:
                    Cockpit(6);
                    foreach (bool top in new[] { true, false })
                    {
                        AddMirrored(PirateShipFurniture.Bed, 3, 5, 1, 2, top);
                        AddMirrored(PirateShipFurniture.Bed, 5, 4, 1, 2, top);
                        AddMirrored(PirateShipFurniture.EndTable, 4, 6, 1, 1, top);
                        AddMirrored(PirateShipFurniture.FuelTank, -4, 5, 2, 2, top);
                    }

                    Dining();
                    break;
                default:
                    Cockpit(5);
                    foreach (bool top in new[] { true, false })
                    {
                        AddMirrored(PirateShipFurniture.Bed, 3, 5, 1, 2, top);
                        AddMirrored(PirateShipFurniture.Bed, 5, 5, 1, 2, top);
                        AddMirrored(PirateShipFurniture.EndTable, 4, 6, 1, 1, top);
                        AddMirrored(PirateShipFurniture.FuelTank, -4, 5, 2, 2, top);
                    }

                    Dining();
                    break;
            }
        }

        // 조종 장치(오른쪽을 봄)와 조종석 의자.
        private void Cockpit(int x)
        {
            Add(PirateShipFurniture.Console, new CellRect(x, -1, 2, 3), Rot4.East);
            Add(PirateShipFurniture.Chair, new CellRect(x - 1, 0, 1, 1), Rot4.East);
        }

        private void Dining()
        {
            Add(PirateShipFurniture.Table, new CellRect(-4, 2, 1, 2), Rot4.North);
            for (int z = 2; z <= 3; z++)
            {
                Add(PirateShipFurniture.Chair, new CellRect(-5, z, 1, 1), Rot4.East);
                Add(PirateShipFurniture.Chair, new CellRect(-3, z, 1, 1), Rot4.West);
            }
        }

        // 위쪽 벽 기준 좌표. 아래쪽은 뒤집어서 놓습니다(침대 머리가 벽 쪽).
        private void AddMirrored(string defName, int x, int z, int width, int height, bool top)
        {
            Add(defName, new CellRect(x, top ? z : -z - height + 1, width, height), top ? Rot4.South : Rot4.North);
        }

        private void Add(string defName, CellRect rect, Rot4 rot)
        {
            furniture.Add(new PirateShipFurniture { defName = defName, rect = rect, rot = rot });
        }

        private static bool Inside(PirateShipShape shape, int x, int z)
        {
            switch (shape)
            {
                case PirateShipShape.Triangle:
                    return x >= -8 && x <= 9 && Mathf.Abs(z) <= (9 - x) / 2;
                case PirateShipShape.Circle:
                    return x * x + z * z <= 78;
                default:
                    return Mathf.Abs(x) <= 7 && Mathf.Abs(z) <= 7;
            }
        }
    }

    // 부양선 내부 가구 하나. 조종 장치와 연료 탱크는 모양만 같은 전용 Def(폭발·조종 기능 없음), 나머지는 게임 가구입니다.
    public class PirateShipFurniture
    {
        public const string Console = "FrontierRaids_PiratePilotConsole";
        public const string FuelTank = "FrontierRaids_PirateFuelTank";
        public const string Bed = "Bed";
        public const string EndTable = "EndTable";
        public const string Dresser = "Dresser";
        public const string Table = "Table1x2c";
        public const string Chair = "DiningChair";

        public string defName;
        public CellRect rect;
        public Rot4 rot;
    }

    // 착지 자리: 네 모서리 중 랜덤. 고른 모서리가 막혀 있으면 다른 모서리, 넷 다 막혀 있으면 발생하지 않습니다 [해석].
    public static class PirateShipSite
    {
        private const int EdgeMargin = 21;
        private const int MaxSearch = 40;
        private const int Step = 2;

        public static bool TryFind(Map map, PirateShipLayout layout, out IntVec3 center)
        {
            foreach (int corner in Enumerable.Range(0, 4).InRandomOrder())
            {
                bool right = corner % 2 == 1;
                bool top = corner >= 2;
                int maxX = Mathf.Min(MaxSearch, map.Size.x / 2 - EdgeMargin);
                int maxZ = Mathf.Min(MaxSearch, map.Size.z / 2 - EdgeMargin);
                for (int sum = 0; sum <= maxX + maxZ; sum += Step)
                {
                    for (int dx = 0; dx <= sum; dx += Step)
                    {
                        int dz = sum - dx;
                        if (dx > maxX || dz > maxZ)
                        {
                            continue;
                        }

                        IntVec3 c = new IntVec3(
                            right ? map.Size.x - 1 - EdgeMargin - dx : EdgeMargin + dx, 0,
                            top ? map.Size.z - 1 - EdgeMargin - dz : EdgeMargin + dz);
                        if (Fits(map, layout, c))
                        {
                            center = c;
                            return true;
                        }
                    }
                }
            }

            center = IntVec3.Invalid;
            return false;
        }

        private static bool Fits(Map map, PirateShipLayout layout, IntVec3 center)
        {
            foreach (IntVec3 offset in layout.cells)
            {
                if (!GroundOk(map, center + offset))
                {
                    return false;
                }
            }

            foreach (IntVec3 offset in layout.exhaust)
            {
                IntVec3 c = center + offset;
                if (!c.InBounds(map) || c.Roofed(map) || c.GetEdifice(map) != null)
                {
                    return false;
                }
            }

            // 문 앞에서 정착지까지 갈 수 있어야 합니다(마지막 총공격).
            return layout.doors.Any(d =>
            {
                IntVec3 outside = center + d + (d.x == 0 ? new IntVec3(0, 0, d.z > 0 ? 1 : -1) : new IntVec3(d.x > 0 ? 1 : -1, 0, 0));
                return outside.InBounds(map) && outside.Standable(map) && map.reachability.CanReachColony(outside);
            });
        }

        private static bool GroundOk(Map map, IntVec3 c)
        {
            if (!c.InBounds(map) || c.Fogged(map) || c.Roofed(map)
                || map.terrainGrid.FoundationAt(c) != null
                || !c.SupportsStructureType(map, TerrainDefOf.Substructure.terrainAffordanceNeeded)
                || map.zoneManager.ZoneAt(c) != null || map.areaManager.Home[c])
            {
                return false;
            }

            foreach (Thing t in map.thingGrid.ThingsListAtFast(c))
            {
                if (t is Building || t is Blueprint || t is Frame || t is Skyfaller || t is IActiveTransporter)
                {
                    return false;
                }
            }

            return true;
        }
    }

    // 화물: 은·금 / 초월공학·신체공학 신체 / 약물 중 하나. 가치는 습격 포인트 × 5, 3,000~15,000(최대는 사용자 결정).
    public static class PirateShipCargo
    {
        private const float ValuePerPoint = 5f;
        private const float MinValue = 3000f;
        private const float MaxValue = 15000f;

        public static List<Thing> Make(float points)
        {
            float value = Mathf.Clamp(points * ValuePerPoint, MinValue, MaxValue);
            List<Thing> cargo;
            switch (Rand.Range(0, 3))
            {
                case 0:
                    cargo = Metals(value);
                    break;
                case 1:
                    cargo = BodyParts(value);
                    break;
                default:
                    cargo = Drugs(value);
                    break;
            }

            return cargo.Count > 0 ? cargo : Metals(value);
        }

        internal static List<Thing> Metals(float value)
        {
            List<Thing> result = new List<Thing>();
            AddStacks(result, ThingDefOf.Silver, Mathf.FloorToInt(value * 0.5f / ThingDefOf.Silver.BaseMarketValue));
            AddStacks(result, ThingDefOf.Gold, Mathf.FloorToInt(value * 0.5f / ThingDefOf.Gold.BaseMarketValue));
            return result;
        }

        internal static List<Thing> BodyParts(float value)
        {
            List<ThingDef> archotech = PartsIn("BodyPartsArchotech");
            List<ThingDef> all = archotech.Concat(PartsIn("BodyPartsBionic")).Distinct().ToList();
            List<Thing> result = new List<Thing>();
            float left = value;

            // 초월공학을 먼저 하나 넣고, 나머지는 섞어서 채웁니다.
            if (archotech.Where(d => d.BaseMarketValue <= left).TryRandomElement(out ThingDef first))
            {
                result.Add(ThingMaker.MakeThing(first));
                left -= first.BaseMarketValue;
            }

            while (result.Count < 40 && all.Where(d => d.BaseMarketValue <= left).TryRandomElement(out ThingDef def))
            {
                result.Add(ThingMaker.MakeThing(def));
                left -= def.BaseMarketValue;
            }

            return result;
        }

        private static List<ThingDef> PartsIn(string categoryName)
        {
            ThingCategoryDef category = DefDatabase<ThingCategoryDef>.GetNamedSilentFail(categoryName);
            return category == null
                ? new List<ThingDef>()
                : category.DescendantThingDefs.Where(d => d.isTechHediff && d.BaseMarketValue > 0f).ToList();
        }

        private static List<Thing> Drugs(float value)
        {
            List<ThingDef> kinds = DefDatabase<ThingDef>.AllDefs
                .Where(d => d.IsDrug && d.category == ThingCategory.Item && d.BaseMarketValue >= 5f
                    && d.tradeability != Tradeability.None && !d.MadeFromStuff && d.stackLimit > 1)
                .InRandomOrder().Take(4).ToList();
            List<Thing> result = new List<Thing>();
            foreach (ThingDef def in kinds)
            {
                AddStacks(result, def, Mathf.FloorToInt(value / kinds.Count / def.BaseMarketValue));
            }

            return result;
        }

        internal static void AddStacks(List<Thing> result, ThingDef def, int count)
        {
            while (count > 0)
            {
                Thing thing = ThingMaker.MakeThing(def);
                thing.stackCount = Mathf.Min(count, def.stackLimit);
                count -= thing.stackCount;
                result.Add(thing);
            }
        }
    }
}
