using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace NomadVillage
{
    public enum LotKind : byte
    {
        Plaza, // 예전 마을의 바깥 모닥불과 식탁(저장파일용)
        Store, // 창고
        House, // 예전 마을의 4인 집(저장파일용)
        Pen,   // 가축 울타리
        Ger    // 가운데의 큰 게르: 화로, 식탁, 침낭. 저장파일 때문에 맨 뒤에 둡니다.
    }

    // 마을 안의 자리 하나. 문은 모두 남쪽 벽에 있습니다.
    public class Lot : IExposable
    {
        public LotKind kind;
        public CellRect rect;

        private const int GerRadiusSquared = 30; // 지름 13칸. 가운데까지 지붕이 버티는 가장 큰 크기입니다.

        // 예전 마을의 7x7 둥근 집과 창고(저장파일용).
        private bool OldRound => (kind == LotKind.House || kind == LotKind.Store) && rect.Width == 7;
        public IntVec3 Door => new IntVec3(rect.minX + (kind == LotKind.Pen || kind == LotKind.Ger || OldRound ? rect.Width / 2 : 2), 0, rect.minZ);
        public IntVec3 Entrance => Door + IntVec3.South;
        public bool Roofed => kind == LotKind.Ger || kind == LotKind.House || kind == LotKind.Store;

        // 벽 안쪽 바닥.
        public IEnumerable<IntVec3> Inside => kind == LotKind.Ger ? rect.Cells.Where(InGer)
            : rect.ContractedBy(1).Cells.Where(c => !OldRound || !IsCorner(c, 2));

        // 게르의 벽은 비스듬한 곳도 끊기지 않게 이어서 두릅니다.
        public IEnumerable<IntVec3> Walls => kind == LotKind.Ger ? rect.Cells.Where(c => !InGer(c) && GenAdj.AdjacentCells.Any(a => InGer(c + a)))
            : OldRound ? rect.Cells.Where(c => IsCorner(c, 2) || (rect.IsOnEdge(c) && (Offset(c).x <= 1 || Offset(c).z <= 1)))
            : rect.EdgeCells.Distinct();

        private bool InGer(IntVec3 c)
        {
            return c.DistanceToSquared(rect.CenterCell) <= GerRadiusSquared;
        }

        private IntVec3 Offset(IntVec3 c)
        {
            IntVec3 center = rect.CenterCell;
            return new IntVec3(Mathf.Abs(c.x - center.x), 0, Mathf.Abs(c.z - center.z));
        }

        private bool IsCorner(IntVec3 c, int distance)
        {
            IntVec3 offset = Offset(c);
            return offset.x == distance && offset.z == distance;
        }

        public static IntVec2 SizeOf(LotKind kind)
        {
            switch (kind)
            {
                case LotKind.Ger: return new IntVec2(13, 13);
                case LotKind.Pen: return new IntVec2(9, 9);
                default: return new IntVec2(6, 6);
            }
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref kind, "kind");
            Scribe_Values.Look(ref rect, "rect");
        }
    }

    // 지을 것 하나. winter면 추울 때만 짓는 집 안 모닥불입니다.
    public class PlanItem : IExposable
    {
        public ThingDef def;
        public ThingDef stuff;
        public IntVec3 cell;
        public bool done;
        public bool winter;

        public bool IsShelf => def == NomadDefOf.ShelfSmall;

        public int WoodCost => def.CostListAdjusted(stuff).Where(c => c.thingDef == ThingDefOf.WoodLog).Sum(c => c.count);

        public void ExposeData()
        {
            Scribe_Defs.Look(ref def, "def");
            Scribe_Defs.Look(ref stuff, "stuff");
            Scribe_Values.Look(ref cell, "cell");
            Scribe_Values.Look(ref done, "done");
            Scribe_Values.Look(ref winter, "winter");
        }
    }

    public class MapComponent_NomadVillage : MapComponent
    {
        public Village village; // 지금 쓰거나 마지막으로 머문 마을. 온 적이 없으면 null

        public MapComponent_NomadVillage(Map map) : base(map)
        {
        }

        public override void ExposeData()
        {
            Scribe_Deep.Look(ref village, "village");
        }

        // 예전 저장에 있는 게르 벽을 보통 나무 벽으로 바꿉니다.
        public override void FinalizeInit()
        {
            base.FinalizeInit();
            village?.AddMissingShelves(); // 선반이 없던 예전 저장

            foreach (PlanItem item in village?.plan.Where(p => p.def == NomadDefOf.NomadVillage_GerWall) ?? Enumerable.Empty<PlanItem>())
            {
                item.def = ThingDefOf.Wall;
                item.stuff = ThingDefOf.WoodLog;
            }

            foreach (Thing old in map.listerThings.ThingsOfDef(NomadDefOf.NomadVillage_GerWall).ToList())
            {
                IntVec3 cell = old.Position;
                Faction owner = old.Faction;
                old.Destroy();
                Thing wall = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.WoodLog);
                wall.SetFactionDirect(owner);
                GenSpawn.Spawn(wall, cell, map);
            }
        }
    }

    // 맵에 남는 마을. 유목민이 떠나 있는 동안에도 저장되어 다음에 같은 자리를 다시 씁니다.
    public class Village : IExposable
    {
        public List<Lot> lots = new List<Lot>();
        public List<PlanItem> plan = new List<PlanItem>();
        public List<IntVec3> beds = new List<IntVec3>();
        private List<Thing> kept = new List<Thing>(); // 정착민이 가져가지 않게 금지해 둔 물건. 떠날 때 풉니다.
        private List<Thing> sold = new List<Thing>(); // 플레이어가 사서 아직 마을 근처에 있는 물건. 다시 가져가지 않습니다.
        public bool occupied; // 유목민이 살고 있거나 습격을 피해 잠시 나가 있음

        // 마을의 중심: 큰 게르(예전 마을은 바깥 모닥불 자리).
        public Lot Plaza => lots.First(l => l.kind == LotKind.Ger || l.kind == LotKind.Plaza);
        public IEnumerable<IntVec3> StoreCells => lots.Where(l => l.kind == LotKind.Store).SelectMany(l => l.Inside);
        public Lot Pen => lots.First(l => l.kind == LotKind.Pen);
        public IEnumerable<IntVec3> Cells => lots.SelectMany(l => l.rect.Cells);

        public Village()
        {
        }

        public Village(List<Lot> lots)
        {
            this.lots = lots;
            occupied = true;
            foreach (Lot lot in lots)
            {
                MakePlan(lot);
            }
        }

        public bool Contains(IntVec3 cell)
        {
            return lots.Any(l => l.rect.Contains(cell));
        }

        public Lot LotAt(IntVec3 cell)
        {
            return lots.FirstOrDefault(l => l.rect.Contains(cell));
        }

        // ---- 설계 ----

        public void AddLot(Lot lot)
        {
            lots.Add(lot);
            MakePlan(lot);
        }

        private void MakePlan(Lot lot)
        {
            CellRect r = lot.rect;
            switch (lot.kind)
            {
                case LotKind.Ger:
                    // 가운데에 화로, 양옆에 식탁, 벽을 따라 침낭 자리 15곳.
                    IntVec3 center = r.CenterCell;
                    Add(ThingDefOf.Campfire, center);
                    AddEdge(lot, ThingDefOf.Wall, ThingDefOf.Door);
                    AddTable(center.x - 3, center.z - 1);
                    AddTable(center.x + 2, center.z - 1);
                    beds.AddRange(GerBeds.Select(b => center + new IntVec3(b.x, 0, b.z)));
                    break;
                case LotKind.Pen:
                    AddEdge(lot, NomadDefOf.Fence, NomadDefOf.FenceGate);
                    break;
                default:
                    AddEdge(lot, ThingDefOf.Wall, ThingDefOf.Door);
                    AddShelves(lot);
                    break;
            }
        }

        // 창고의 양옆과 안쪽 벽을 따라 선반을 놓고, 문에서 이어지는 가운데는 통로로 비웁니다.
        private void AddShelves(Lot lot)
        {
            if (lot.kind != LotKind.Store || lot.rect.Width != Lot.SizeOf(LotKind.Store).x)
            {
                return; // 예전의 둥근 창고에는 놓지 않습니다.
            }

            CellRect inside = lot.rect.ContractedBy(1);
            foreach (IntVec3 c in inside.Cells.Where(c => c.x == inside.minX || c.x == inside.maxX || c.z == inside.maxZ))
            {
                Add(NomadDefOf.ShelfSmall, c);
            }
        }

        public void AddMissingShelves()
        {
            foreach (Lot lot in lots.Where(l => l.kind == LotKind.Store && !plan.Any(p => p.IsShelf && l.rect.Contains(p.cell))).ToList())
            {
                AddShelves(lot);
            }
        }

        // 게르 가운데에서 본 침낭 자리(북쪽으로 두 칸). 안쪽부터 채웁니다.
        private static readonly IntVec2[] GerBeds =
        {
            new IntVec2(0, 4), new IntVec2(-1, 4), new IntVec2(1, 4), new IntVec2(-2, 4), new IntVec2(2, 4),
            new IntVec2(-3, 3), new IntVec2(3, 3), new IntVec2(-4, 2), new IntVec2(4, 2), new IntVec2(-5, 1), new IntVec2(5, 1),
            new IntVec2(-5, -2), new IntVec2(5, -2), new IntVec2(-4, -3), new IntVec2(4, -3)
        };

        private void AddEdge(Lot lot, ThingDef wall, ThingDef door)
        {
            foreach (IntVec3 c in lot.Walls)
            {
                Add(c == lot.Door ? door : wall, c);
            }
        }

        private void AddTable(int x, int z)
        {
            Add(ThingDefOf.Table2x2c, new IntVec3(x, 0, z));
            for (int i = 0; i < 2; i++)
            {
                Add(ThingDefOf.Stool, new IntVec3(x + i, 0, z - 1));
                Add(ThingDefOf.Stool, new IntVec3(x + i, 0, z + 2));
            }
        }

        private void Add(ThingDef def, IntVec3 cell)
        {
            plan.Add(new PlanItem { def = def, stuff = def.MadeFromStuff ? ThingDefOf.WoodLog : null, cell = cell });
        }

        // 지금 서 있는 것을 기준으로 지은 것과 부서진 것을 다시 표시합니다.
        public void Check(Map map)
        {
            foreach (PlanItem item in plan)
            {
                item.done = item.cell.GetThingList(map).Any(t => t.def == item.def && t.Position == item.cell);
            }
        }

        // 벽과 문이 다 선 집에 지붕을 덮습니다. 부서졌다가 다시 지은 뒤에도 같습니다.
        public void RoofFinished(Map map)
        {
            foreach (Lot lot in lots.Where(l => l.Roofed))
            {
                List<IntVec3> covered = lot.Inside.Concat(lot.Walls).ToList();
                if (covered.All(c => c.Roofed(map)) || plan.Any(p => !p.done && lot.rect.Contains(p.cell)
                    && (p.def == ThingDefOf.Wall || p.def == ThingDefOf.Door)))
                {
                    continue;
                }

                MoveChunksOut(map, lot);
                foreach (IntVec3 c in covered)
                {
                    Plant plant = c.GetPlant(map);
                    if (plant != null && plant.def.plant.IsTree)
                    {
                        plant.Destroy();
                    }

                    if (!c.Roofed(map))
                    {
                        map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
                    }
                }
            }
        }

        // 터에 있던 돌덩이를 마을 밖으로 내놓습니다.
        private void MoveChunksOut(Map map, Lot lot)
        {
            foreach (Thing chunk in lot.Inside.SelectMany(c => c.GetThingList(map)).Where(VillageLayout.IsChunk).ToList())
            {
                chunk.DeSpawn();
                if (!GenPlace.TryPlaceThing(chunk, lot.Entrance + IntVec3.South, map, ThingPlaceMode.Near, null, c => !Contains(c) && c != lot.Entrance))
                {
                    chunk.Destroy();
                }
            }
        }

        // ---- 차지하기와 두고 떠나기 ----

        // 주인 없는 마을 건물을 유목민 것으로 바꿉니다.
        public void Claim(Map map, Faction faction)
        {
            occupied = true;
            foreach (Building part in Parts(map).Where(b => b.Faction == null))
            {
                part.SetFaction(faction);
            }

            Check(map);
            map.reachability.ClearCache(); // 창고 문이 잠깁니다.
        }

        // 건물과 남은 물건을 주인 없는 것으로 두어 플레이어가 쓰거나 철거할 수 있게 합니다.
        public void Abandon(Map map, Faction faction)
        {
            occupied = false;
            foreach (Building part in Parts(map).Where(b => b.Faction == faction))
            {
                part.SetFaction(null);
            }

            foreach (Thing thing in kept.Where(t => t != null && t.Spawned))
            {
                thing.SetForbidden(false, false);
            }

            kept.Clear();
            map.reachability.ClearCache(); // 창고 문이 열립니다.
        }

        private List<Building> Parts(Map map)
        {
            return Cells.SelectMany(c => c.GetThingList(map)).OfType<Building>().Distinct().ToList();
        }

        public void Keep(Thing thing)
        {
            if (!occupied)
            {
                return;
            }

            thing.SetForbidden(true, false);
            if (!kept.Contains(thing))
            {
                kept.Add(thing);
            }
        }

        public void MarkSold(Thing thing)
        {
            kept.Remove(thing);
            sold.RemoveAll(t => t == null || t.Destroyed);
            thing.SetForbidden(false, false);
            if (!sold.Contains(thing))
            {
                sold.Add(thing);
            }
        }

        public bool IsSold(Thing thing)
        {
            return sold.Contains(thing);
        }

        public bool IsKept(Thing thing)
        {
            return kept.Contains(thing);
        }

        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                kept.RemoveAll(t => t == null || !t.Spawned);
                sold.RemoveAll(t => t == null || !t.Spawned);
            }

            Scribe_Collections.Look(ref lots, "lots", LookMode.Deep);
            Scribe_Collections.Look(ref plan, "plan", LookMode.Deep);
            Scribe_Collections.Look(ref beds, "beds", LookMode.Value);
            Scribe_Collections.Look(ref kept, "kept", LookMode.Reference);
            Scribe_Collections.Look(ref sold, "sold", LookMode.Reference);
            Scribe_Values.Look(ref occupied, "occupied");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                kept = kept ?? new List<Thing>();
                kept.RemoveAll(t => t == null);
                sold = sold ?? new List<Thing>();
                sold.RemoveAll(t => t == null);
            }
        }
    }

    // 마을 터 찾기. 구역·생활 구역·심은 작물·건물·물건을 피한 빈 땅에 자리를 하나씩 놓습니다.
    public static class VillageLayout
    {
        private const int Stores = 2;     // 처음 짓는 창고 수
        private const int MaxStores = 5;  // 머무는 동안 늘릴 수 있는 수
        private const int EdgeMargin = 10;
        private const int HomeMargin = 8;     // 정착지 생활 구역에서 띄우는 거리
        private const int SearchRange = 24;   // 게르 가운데에서 다른 자리까지
        private const int MaxCenters = 400;
        private const float IdealDistance = 45f; // 정착지에서 이 정도 떨어진 곳을 먼저 봅니다.

        // 이전 마을이 있으면 쓸 수 있는 자리는 그대로 쓰고 모자란 자리만 새로 놓습니다.
        public static bool TryFind(Map map, Village last, out Village village)
        {
            village = null;
            ClearGrid grid = new ClearGrid(map);
            if (last != null)
            {
                List<Lot> keep = last.lots.Where(l => Usable(map, l)).ToList();
                Lot ger = keep.FirstOrDefault(l => l.kind == LotKind.Ger);
                if (ger != null && TryPlace(map, grid, ger.rect.CenterCell, keep, out List<Lot> again))
                {
                    village = new Village(again);
                    return true;
                }
            }

            List<IntVec3> home = map.areaManager.Home.ActiveCells.ToList();
            IntVec3 colony = home.Count == 0 ? map.Center : new IntVec3((int)home.Average(c => c.x), 0, (int)home.Average(c => c.z));
            List<IntVec3> centers = new List<IntVec3>();
            for (int x = EdgeMargin; x < map.Size.x - EdgeMargin; x += 3)
            {
                for (int z = EdgeMargin; z < map.Size.z - EdgeMargin; z += 3)
                {
                    IntVec3 c = new IntVec3(x, 0, z);
                    if (grid.Clear(RectAt(LotKind.Ger, c).ExpandedBy(2)))
                    {
                        centers.Add(c);
                    }
                }
            }

            foreach (IntVec3 center in centers.Select(c => (cell: c, score: Mathf.Abs(c.DistanceTo(colony) - IdealDistance) + Rand.Range(0f, 25f)))
                .OrderBy(c => c.score).Take(MaxCenters).Select(c => c.cell))
            {
                if (TryPlace(map, grid, center, new List<Lot>(), out List<Lot> lots))
                {
                    village = new Village(lots);
                    return true;
                }
            }

            return false;
        }

        private static CellRect RectAt(LotKind kind, IntVec3 center)
        {
            IntVec2 size = Lot.SizeOf(kind);
            return new CellRect(center.x - size.x / 2, center.z - size.z / 2, size.x, size.z);
        }

        private static bool TryPlace(Map map, ClearGrid grid, IntVec3 center, List<Lot> keep, out List<Lot> lots)
        {
            lots = new List<Lot>(keep);
            TraverseParms walk = TraverseParms.For(TraverseMode.PassDoors);
            if (!lots.Any(l => l.kind == LotKind.Ger))
            {
                lots.Add(new Lot { kind = LotKind.Ger, rect = RectAt(LotKind.Ger, center) });
            }

            IntVec3 yard = YardOf(lots.First(l => l.kind == LotKind.Ger));
            if (!map.reachability.CanReachMapEdge(yard, walk))
            {
                return false;
            }

            List<LotKind> needed = new List<LotKind>();
            needed.AddRange(Enumerable.Repeat(LotKind.Store, Mathf.Max(0, Stores - lots.Count(l => l.kind == LotKind.Store))));
            if (!lots.Any(l => l.kind == LotKind.Pen))
            {
                needed.Add(LotKind.Pen);
            }

            foreach (LotKind kind in needed)
            {
                if (!TryPlaceLot(grid, center, kind, lots, out Lot lot))
                {
                    return false;
                }

                lots.Add(lot);
            }

            return lots.All(l => map.reachability.CanReach(yard, l.Entrance, PathEndMode.OnCell, walk));
        }

        // 창고가 가득 찼을 때 게르 둘레에 한 채 더 짓게 합니다.
        public static bool TryAddStore(Map map, Village village)
        {
            if (village.lots.Count(l => l.kind == LotKind.Store) >= MaxStores
                || !TryPlaceLot(new ClearGrid(map), village.Plaza.rect.CenterCell, LotKind.Store, village.lots, out Lot lot)
                || !map.reachability.CanReach(YardOf(village.Plaza), lot.Entrance, PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors)))
            {
                return false;
            }

            village.AddLot(lot);
            return true;
        }

        public static IntVec3 YardOf(Lot plaza)
        {
            // 게르는 문 앞이 막히지 않게 조금 비켜 둡니다.
            return plaza.kind == LotKind.Ger ? new IntVec3(plaza.rect.CenterCell.x + 3, 0, plaza.rect.minZ - 2)
                : new IntVec3(plaza.rect.CenterCell.x, 0, plaza.rect.minZ - 1);
        }

        // 게르에서 가장 가까운 빈자리. 다른 자리와는 두 칸 이상 띄워 길을 남깁니다.
        private static bool TryPlaceLot(ClearGrid grid, IntVec3 center, LotKind kind, List<Lot> lots, out Lot lot)
        {
            lot = null;
            int best = int.MaxValue;
            for (int x = -SearchRange; x <= SearchRange; x++)
            {
                for (int z = -SearchRange; z <= SearchRange; z++)
                {
                    int distance = x * x + z * z;
                    if (distance >= best)
                    {
                        continue;
                    }

                    CellRect rect = RectAt(kind, center + new IntVec3(x, 0, z));
                    if (grid.Clear(rect.ExpandedBy(1)) && !lots.Any(l => l.rect.ExpandedBy(2).Overlaps(rect)))
                    {
                        best = distance;
                        lot = new Lot { kind = kind, rect = rect };
                    }
                }
            }

            return lot != null;
        }

        // 플레이어가 차지하지 않았고, 마을 건물 말고 다른 것이 들어서지 않은 옛 자리.
        private static bool Usable(Map map, Lot lot)
        {
            IntVec2 size = Lot.SizeOf(lot.kind);
            if (lot.kind == LotKind.Plaza || lot.kind == LotKind.House || lot.rect.Width != size.x || lot.rect.Height != size.z)
            {
                return false; // 예전 모양의 집과 창고는 다시 쓰지 않습니다.
            }

            foreach (IntVec3 c in lot.rect)
            {
                if (!c.InBounds(map) || map.zoneManager.ZoneAt(c) != null || map.areaManager.Home[c])
                {
                    return false;
                }

                foreach (Thing t in c.GetThingList(map))
                {
                    if (t is Blueprint || t is Frame || (t is Building && ((t.Faction != null && t.Faction.def != NomadDefOf.NomadVillage_Faction) || !IsPart(t.def))))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool IsPart(ThingDef def)
        {
            return def == ThingDefOf.Wall || def == ThingDefOf.Door || def == ThingDefOf.Table2x2c || def == ThingDefOf.Stool || def == ThingDefOf.Campfire
                || def == ThingDefOf.Bedroll || def == NomadDefOf.Fence || def == NomadDefOf.FenceGate || def == NomadDefOf.ShelfSmall;
        }

        public static bool IsChunk(Thing t)
        {
            return t.def.IsWithinCategory(ThingCategoryDefOf.Chunks);
        }

        // 직사각형 하나가 비었는지 한 번에 알 수 있게 막힌 칸 수를 누적해 둔 표.
        private class ClearGrid
        {
            private readonly Map map;
            private readonly int[,] blocked;
            private readonly int[,] home;

            public ClearGrid(Map map)
            {
                this.map = map;
                blocked = Accumulate(c => !CellClear(map, c));
                home = Accumulate(c => map.areaManager.Home[c]);
            }

            public bool Clear(CellRect rect)
            {
                CellRect near = rect.ExpandedBy(HomeMargin).ClipInsideMap(map);
                return rect.minX >= EdgeMargin && rect.minZ >= EdgeMargin && rect.maxX < map.Size.x - EdgeMargin && rect.maxZ < map.Size.z - EdgeMargin
                    && Count(blocked, rect) == 0 && Count(home, near) == 0;
            }

            private int[,] Accumulate(System.Func<IntVec3, bool> counts)
            {
                int[,] sum = new int[map.Size.x + 1, map.Size.z + 1];
                for (int x = 0; x < map.Size.x; x++)
                {
                    for (int z = 0; z < map.Size.z; z++)
                    {
                        sum[x + 1, z + 1] = sum[x, z + 1] + sum[x + 1, z] - sum[x, z] + (counts(new IntVec3(x, 0, z)) ? 1 : 0);
                    }
                }

                return sum;
            }

            private static int Count(int[,] sum, CellRect r)
            {
                return sum[r.maxX + 1, r.maxZ + 1] - sum[r.minX, r.maxZ + 1] - sum[r.maxX + 1, r.minZ] + sum[r.minX, r.minZ];
            }

            private static bool CellClear(Map map, IntVec3 c)
            {
                if (c.Fogged(map) || c.Roofed(map) || map.zoneManager.ZoneAt(c) != null || c.GetTerrain(map).IsWater
                    || !c.SupportsStructureType(map, ThingDefOf.Wall.terrainAffordanceNeeded))
                {
                    return false;
                }

                foreach (Thing t in c.GetThingList(map))
                {
                    if (t is Pawn || t.def.category == ThingCategory.Filth || t.def.category == ThingCategory.Ethereal || t.def.category == ThingCategory.Mote
                        || IsChunk(t))
                    {
                        continue;
                    }

                    // 보통 풀·나무는 지으며 치웁니다. 심은 작물과 특별한 나무는 피합니다.
                    if (!(t is Plant plant) || plant.sown || plant.def.plant.treeCategory == TreeCategory.Super)
                    {
                        return false;
                    }
                }

                return true;
            }
        }
    }
}
